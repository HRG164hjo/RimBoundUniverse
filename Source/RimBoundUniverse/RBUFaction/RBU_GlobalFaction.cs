using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
    /// <summary>
    /// v7.50: marks a FactionDef as GLOBAL - one faction instance shared by every
    /// planet in the universe, instead of a per-planet copy.
    ///
    /// What "global" actually does today (FactionUniverseRegistry):
    ///   - a hidden faction carrying this mark is still captured into the universe
    ///     record set, where unmarked hidden factions are skipped
    ///     (`if (faction.Hidden && !global && !faction.IsPlayer) continue;`)
    ///   - its leader is captured and re-applied on every planet
    ///   - the record persists with scope="global"
    ///
    /// Usage, three equivalent ways:
    ///   1. <![CDATA[<modExtensions><li Class="RimBoundUniverse.RBUFaction.RBU_GlobalFaction"/></modExtensions>]]>
    ///      - the zero-configuration form, for defs owned by other mods or by
    ///      the player's own patch.
    ///   2. <![CDATA[<modExtensions><li Class="...RBU_GlobalFaction"><reason>...</reason></li></modExtensions>]]>
    ///      - same thing plus a note that shows up in diagnostics.
    ///   3. A built-in fallback list (RBUGlobalFactions), for the handful of defs
    ///      RBU cannot patch because they belong to vanilla or to a mod that may
    ///      not be installed at all.
    /// </summary>
    public class RBU_GlobalFaction : DefModExtension
    {
        /// <summary>
        /// Optional human-readable note. Never read by logic - only surfaced by
        /// diagnostics so a maintainer can see WHY a def was marked.
        /// </summary>
        public string reason;
    }

    /// <summary>
    /// Single place that answers "is this faction global?".
    ///
    /// Design note - why a merged check instead of one mechanism:
    ///
    ///   ModExtension alone cannot cover the vanilla defs. Mechanoid, Insect and
    ///   Entities are owned by Ludeon, so marking them would require a
    ///   PatchOperation that WRITES into another mod's Def. That is a side effect
    ///   on data RBU does not own: it shows up in other mods' Def comparisons, it
    ///   can collide with a patch adding the same element, and it is silently
    ///   lost whenever that Def is reloaded from a fresh source.
    ///
    ///   Hard-coding alone cannot scale. It is one string today; the moment a
    ///   third-party mod wants the same treatment, RBU needs a new build. And the
    ///   set keeps growing: this install has 36 hidden FactionDefs.
    ///
    ///   So: read the extension first (extensible, zero-risk, no patching), then
    ///   fall back to a small built-in list for the defs RBU deliberately does
    ///   not touch. Both paths are pure reads.
    ///
    /// The built-in list stays even if every entry also gets a MayRequire-patched
    /// extension, so a player who removes that patch - or an older save - keeps
    /// working.
    /// </summary>
    public static class RBUGlobalFactions
    {
        /// <summary>
        /// Faction defs treated as global without needing an XML edit.
        ///
        /// WNA_FactionWNA / WNA_FactionPCC: kept hard-coded on purpose (see the
        /// user requirement) AND because WNA may be absent - a MissingDef-style
        /// patch cannot add an extension to a def that does not exist, so relying
        /// on XML alone would silently stop working whenever WNA is uninstalled.
        ///
        /// Mechanoid / Insect / Entities: vanilla (and Anomaly) defs. RBU does not
        /// patch foreign Defs, so they are listed here instead of being written to
        /// from a PatchOperation.
        /// </summary>
        private static readonly HashSet<string> BuiltIn = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "WNA_FactionWNA",
            "WNA_FactionPCC",
            "Mechanoid",
            "Insect",
            "Entities",
        };

        // v7.50: cached per-call lookup. DefDatabase is stable after load, so the
        // only cost is one dictionary hit plus an extension scan.
        public static bool IsGlobal(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return false;
            if (BuiltIn.Contains(defName)) return true;

            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
            return IsGlobal(def);
        }

        public static bool IsGlobal(FactionDef def)
        {
            if (def == null) return false;
            if (BuiltIn.Contains(def.defName)) return true;
            RBU_GlobalFaction ext = def.GetModExtension<RBU_GlobalFaction>();
            return ext != null;
        }

        /// <summary>True when the mark came from XML rather than the built-in list.
        /// Diagnostics only.</summary>
        public static bool IsMarkedByExtension(FactionDef def)
        {
            if (def == null) return false;
            return def.GetModExtension<RBU_GlobalFaction>() != null;
        }

        /// <summary>Def names from the built-in list, for diagnostics/reporting.</summary>
        public static IEnumerable<string> BuiltInNames()
        {
            return BuiltIn;
        }
    }
}
