using System;
using System.Collections.Generic;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.8: which factions settled on a given planet.
    ///
    /// Vanilla always spawns every configured faction on every world. RBU
    /// instead decides, per planet and from the planet id alone, that some
    /// ordinary factions did not settle here - "nobody from that faction lives
    /// on this planet" rather than "that faction was deleted".
    ///
    /// Rules:
    ///   * only instances that may be absent are eligible: not the player, not
    ///     a global faction (WNA), and not `requiredCountAtGameStart > 0`
    ///     (mechs, insects, pirates, empire, traders, anomalies - those defs
    ///     other game systems look up by definition);
    ///   * the absent count k is drawn from w(k) = 1/(k+1)^E over 0..pool, so
    ///     "nobody is missing" is the most likely outcome and "almost everybody
    ///     is missing" is possible but vanishingly rare. There is no hard cap;
    ///     the steepness is the only knob;
    ///   * selection uses a partial Fisher-Yates shuffle over the pool, so the
    ///     absent set is uniform and never contains duplicates;
    ///   * everything is a pure function of (planetId, roster), so a planet
    ///     regenerated after a crash ends up with the same factions, and the
    ///     star map can preview the result before generation.
    /// </summary>
    public static class RBUPlanetFactions
    {
        /// <summary>Weight exponent: 3 makes k=0 ~72% and all-absent ~1/3400 for a six-faction pool.</summary>
        public const float DefaultSteepness = 3f;
        public const float MinSteepness = 1f;
        public const float MaxSteepness = 6f;

        /// <summary>One configured faction instance: a def plus its def-local slot.</summary>
        public struct Slot
        {
            public string DefName;
            public int SlotIndex;

            public string Key { get { return (DefName ?? string.Empty) + "#" + SlotIndex; } }
        }

        /// <summary>Result of the per-planet decision.</summary>
        public sealed class Selection
        {
            public readonly List<Slot> Present = new List<Slot>();
            public readonly List<Slot> Absent = new List<Slot>();
            /// <summary>Eligible pool size before absence was applied.</summary>
            public int PoolSize;
            /// <summary>Number of instances this planet lost.</summary>
            public int AbsentCount { get { return Absent.Count; } }
        }

        /// <summary>
        /// Enumerate the configured instances. An empty <paramref name="slotCounts"/>
        /// entry means "one instance". Duplicate entries are merged into extra
        /// slots so ids stay unique.
        /// </summary>
        public static List<Slot> BuildSlots(IList<string> defNames, IDictionary<string, int> slotCounts)
        {
            List<Slot> result = new List<Slot>();
            if (defNames == null) return result;
            Dictionary<string, int> next = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < defNames.Count; i++)
            {
                string defName = defNames[i];
                if (string.IsNullOrEmpty(defName)) continue;
                int count;
                if (slotCounts == null || !slotCounts.TryGetValue(defName, out count) || count <= 0) count = 1;
                for (int n = 0; n < count; n++)
                {
                    int slot;
                    next.TryGetValue(defName, out slot);
                    result.Add(new Slot { DefName = defName, SlotIndex = slot });
                    next[defName] = slot + 1;
                }
            }
            return result;
        }

        /// <summary>Extra instances beyond the first, per def. Used to rebuild the roster.</summary>
        public static Dictionary<string, int> SlotCounts(IEnumerable<Slot> slots)
        {
            Dictionary<string, int> result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (slots == null) return result;
            foreach (Slot slot in slots)
            {
                if (string.IsNullOrEmpty(slot.DefName)) continue;
                int current;
                result.TryGetValue(slot.DefName, out current);
                if (slot.SlotIndex + 1 > current) result[slot.DefName] = slot.SlotIndex + 1;
            }
            return result;
        }

        /// <summary>
        /// Decide which instances are present on <paramref name="planetId"/>.
        /// <paramref name="mayBeAbsent"/> is asked per slot and must be pure.
        /// </summary>
        public static Selection Resolve(string planetId, IList<Slot> slots,
            Func<Slot, bool> mayBeAbsent, float steepness)
        {
            Selection result = new Selection();
            if (slots == null) return result;

            List<int> pool = new List<int>();
            for (int i = 0; i < slots.Count; i++)
            {
                if (mayBeAbsent == null || !mayBeAbsent(slots[i]))
                {
                    result.Present.Add(slots[i]);
                    continue;
                }
                pool.Add(i);
            }
            result.PoolSize = pool.Count;
            if (pool.Count == 0) return result;

            float e = Clamp(steepness <= 0f ? DefaultSteepness : steepness, MinSteepness, MaxSteepness);
            int k = DrawAbsentCount(planetId, pool.Count, e);

            // Partial Fisher-Yates: uniform, no duplicates, deterministic.
            List<int> order = new List<int>(pool);
            ulong state = UniverseIds.Hash64("RBU:FACTION_ABSENT_PICK:" + (planetId ?? string.Empty));
            for (int i = 0; i < k && i < order.Count; i++)
            {
                state = NextState(state);
                int j = i + (int)(state % (ulong)(order.Count - i));
                int tmp = order[i];
                order[i] = order[j];
                order[j] = tmp;
            }

            HashSet<int> absentIndices = new HashSet<int>();
            for (int i = 0; i < k && i < order.Count; i++) absentIndices.Add(order[i]);
            for (int i = 0; i < pool.Count; i++)
            {
                int index = pool[i];
                if (absentIndices.Contains(index)) result.Absent.Add(slots[index]);
                else result.Present.Add(slots[index]);
            }
            return result;
        }

        /// <summary>
        /// Draw k from w(k) = 1/(k+1)^E over 0..poolSize. Returns 0 when the
        /// draw lands on "nobody missing", which is the common case.
        /// </summary>
        public static int DrawAbsentCount(string planetId, int poolSize, float steepness)
        {
            if (poolSize <= 0) return 0;
            float e = Clamp(steepness <= 0f ? DefaultSteepness : steepness, MinSteepness, MaxSteepness);

            double total = 0.0;
            for (int k = 0; k <= poolSize; k++) total += Weight(k, e);
            if (total <= 0.0) return 0;

            ulong state = UniverseIds.Hash64("RBU:FACTION_ABSENT_COUNT:" + (planetId ?? string.Empty));
            double target = (double)(state % 1000000UL) / 1000000.0 * total;
            double running = 0.0;
            for (int k = 0; k <= poolSize; k++)
            {
                running += Weight(k, e);
                if (target < running) return k;
            }
            return poolSize;
        }

        private static double Weight(int k, float steepness)
        {
            return 1.0 / Math.Pow(k + 1.0, steepness);
        }

        /// <summary>splitmix64 step; keeps the shuffle deterministic across runs.</summary>
        private static ulong NextState(ulong state)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        /// <summary>
        /// v7.8: which defs may be absent. Kept here (not in the Verse layer) so
        /// the headless harness can assert the rule set without RimWorld types.
        /// </summary>
        public static bool MayBeAbsent(string defName, bool isPlayer, bool isGlobal,
            bool isHidden, int requiredCountAtGameStart, bool permanentEnemyToEveryone)
        {
            if (string.IsNullOrEmpty(defName)) return false;
            if (isPlayer || isGlobal) return false;
            if (requiredCountAtGameStart > 0) return false;
            if (permanentEnemyToEveryone) return false;
            // Hidden defs are story plumbing (beggars, refugees, cults); their
            // absence would silently rewrite quest tables elsewhere.
            if (isHidden) return false;
            return true;
        }
    }
}
