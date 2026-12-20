using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.8: glue between the pure draw in <see cref="RBUPlanetFactions"/> and
    /// RimWorld's Def/Faction types. Everything that needs "the faction list of
    /// planet X" must come through here, so the star-map preview, the creation
    /// page and the actual world generation can never disagree.
    /// </summary>
    public static class RBUPlanetFactionRoster
    {
        /// <summary>Configured instances of a universe, in Def-list order.</summary>
        public static List<RBUPlanetFactions.Slot> SlotsFor(UniverseDocument doc, IList<string> fallbackDefNames)
        {
            List<RBUPlanetFactions.Slot> result = new List<RBUPlanetFactions.Slot>();
            if (doc != null && doc.FactionRecords.Count > 0)
            {
                // Records are the truth: they carry the slot each instance owns,
                // which is what the guid scheme binds to.
                for (int i = 0; i < doc.FactionRecords.Count; i++)
                {
                    UniverseFactionRecord record = doc.FactionRecords[i];
                    if (record == null || string.IsNullOrEmpty(record.DefName)) continue;
                    result.Add(new RBUPlanetFactions.Slot
                    {
                        DefName = record.DefName,
                        SlotIndex = record.SlotIndex
                    });
                }
                return result;
            }

            IList<string> names = doc != null && doc.FactionDefNames.Count > 0
                ? (IList<string>)doc.FactionDefNames
                : fallbackDefNames;
            return RBUPlanetFactions.BuildSlots(names, null);
        }

        /// <summary>Resolve which of those instances settled on a planet.</summary>
        public static RBUPlanetFactions.Selection Resolve(string planetId, List<RBUPlanetFactions.Slot> slots)
        {
            float steepness = RBUPlanetFactions.DefaultSteepness;
            if (LoadedModManager.GetMod<RBUMod>() != null)
                steepness = LoadedModManager.GetMod<RBUMod>().GetSettings<RBUSettings>().FactionAbsenceSteepness;
            return RBUPlanetFactions.Resolve(planetId, slots, MayBeAbsent, steepness);
        }

        /// <summary>
        /// Present FactionDefs in roster order.
        ///
        /// v7.9: the player faction is excluded. "Factions on this planet" means
        /// the native factions the crew may meet; the player's own faction is
        /// created by the scenario's ScenPart_PlayerFaction and belongs to every
        /// planet at once, so listing it here would be both redundant and
        /// misleading (and it must never reach GenerateWorld's faction list,
        /// where it would spawn an empty player faction on each new world).
        /// </summary>
        public static List<FactionDef> PresentDefs(RBUPlanetFactions.Selection selection, bool showHidden)
        {
            List<FactionDef> result = new List<FactionDef>();
            if (selection == null) return result;
            List<RBUPlanetFactions.Slot> present = selection.Present;
            for (int i = 0; i < present.Count; i++)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(present[i].DefName);
                if (def == null) continue;
                if (def.isPlayer) continue;
                if (def.hidden && !showHidden) continue;
                if (result.Contains(def)) continue;
                // v7.41: apply the world-type faction rules HERE, in the one
                // function every consumer goes through.
                //
                // This list is handed to WorldGenerator.GenerateWorld as its
                // `factions` argument, and vanilla's InitializeFactions takes a
                // SHORTCUT when that argument is non-null:
                //     foreach (FactionDef faction in factions)
                //         if (CanExistOnLayer(layer, faction)) AddFactionToManager(...)
                // It never reaches the Validator local function, so
                // disabledFactions / allowedTechLevels / RBU's own
                // Patch_FactionLimit.CanExistOnLayer postfix are all skipped.
                // CanExistOnLayer only knows about PlanetLayer, not about which
                // world type is being generated - so a Neolithic tribe landed on
                // a Spacer-only vacuum moon (minTechLevelHabitat=Spacer) and
                // nothing rejected it.
                //
                // Filtering here also fixes the two derived views for free: the
                // star-map preview and the creation page read the same result, so
                // what they show is what actually gets generated.
                if (!RimBoundUniverse.RBUHarmony.RBUFactionRules.Allows(def)) continue;
                result.Add(def);
            }
            // v7.49 diagnostic: "Failed to find faction base tile" from
            // InitializeFactions means a def reached world gen that cannot settle
            // here. Log which defs survived with the fields that decide it.
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("Faction filter for ").Append(RBUWorldGenContext.WorldTypeDefName)
              .Append(" -> ").Append(result.Count).Append(" def(s): ");
            for (int i = 0; i < result.Count; i++)
            {
                FactionDef d = result[i];
                if (i > 0) sb.Append(" | ");
                sb.Append(d.defName).Append("[tl=").Append(d.techLevel)
                  .Append(" req=").Append(d.requiredCountAtGameStart)
                  .Append(d.hidden ? " hidden" : string.Empty)
                  .Append(d.humanlikeFaction ? string.Empty : " nonhuman")
                  .Append(d.settlementGenerationWeight > 0f ? string.Empty : " wGT0")
                  .Append(']');
            }
            RBULog.Dev(sb.ToString());
            // v7.42: honour requiredCountAtGameStart when the player asked for it.
            // Append-only: a required faction that is already in the roster keeps
            // its position, so the draw order (and therefore the absence pattern
            // stored per planet) is unchanged for every other def.
            List<FactionDef> required = RimBoundUniverse.RBUHarmony.RBUFactionRules.RequiredDefs();
            for (int i = 0; i < required.Count; i++)
                if (!result.Contains(required[i])) result.Add(required[i]);
            return result;
        }

        /// <summary>
        /// v7.49: the list handed to WorldGenerator.GenerateWorld.
        ///
        /// Differs from <see cref="PresentDefs"/> in ONE way: hidden defs are
        /// dropped. PresentDefs is also the UI/preview path, where showing hidden
        /// ("story plumbing") factions is useful because it explains why a slot
        /// exists. World generation must not receive them.
        ///
        /// Why this matters - the "Failed to find faction base tile" spam:
        ///   Vanilla's InitializeFactions, when given an explicit list, does:
        ///       foreach (def in factions) if (CanExistOnLayer(layer, def)) AddFactionToManager(...)
        ///   and AddFactionToManager immediately calls RandomSettlementTileFor.
        ///   CanExistOnLayer only consults layerWhitelist, never `hidden` and
        ///   never "can this def actually settle at all". A hidden def with
        ///   requiredCountAtGameStart=1 therefore gets a faction created and is
        ///   asked to found a settlement - on a desert world whose usable tiles
        ///   are already taken, that fails and vanilla logs an error PER LAYER
        ///   PER DEF (119 of them in one observed run: two hidden mod factions
        ///   across the surface plus each extra layer).
        ///
        ///   Hidden defs are by definition not meant to own settlements - vanilla
        ///   only ever creates them through quests and generators. Excluding them
        ///   here is what vanilla's own `factions == null` path effectively does
        ///   for the visible world, since its Validator rejects `x.Hidden`.
        /// </summary>
        public static List<FactionDef> WorldGenDefs(RBUPlanetFactions.Selection selection)
        {
            List<FactionDef> source = PresentDefs(selection, true);
            List<FactionDef> result = new List<FactionDef>(source.Count);
            int dropped = 0;
            for (int i = 0; i < source.Count; i++)
            {
                if (source[i].hidden)
                {
                    // Excluding hidden defs stops the "Failed to find faction base tile" spam,
                    // but it must not apply to defs that vanilla REQUIRES at game start.
                    // Mechanoid, Ancients and AncientsHostile are all hidden=true AND
                    // requiredCountAtGameStart=1: PresentDefs just re-added them via
                    // RequiredDefs() only for this filter to throw them away again, so every
                    // RBU-generated planet ended up with no mechanoid hive at all - no
                    // mech clusters, no mech raids, and hostile/neutral ancients gone too.
                    //
                    // A required def is not "story plumbing that owns no settlement": vanilla
                    // creates these factions precisely so they can act as hidden, settlement-less
                    // hostile forces. Keep them; the spam this filter guards against comes from
                    // the extra hidden mod factions (WNA's two, etc.) that have
                    // requiredCountAtGameStart <= 0 and do try to settle.
                    if (source[i].requiredCountAtGameStart <= 0)
                    {
                        dropped++;
                        continue;
                    }
                }
                result.Add(source[i]);
            }
            if (dropped > 0)
                RBULog.Dev("WorldGenDefs: dropped " + dropped +
                           " hidden def(s) that would have failed to settle.");
            return result;
        }

        /// <summary>
        /// v7.9: player faction activity across the universe - one row per
        /// planet that currently has an RBU save. "Active" is defined as
        /// "a save exists", which is exactly what the travel path loads.
        /// </summary>
        public static List<PlayerFactionActivity> PlayerActivity(UniverseDocument doc)
        {
            List<PlayerFactionActivity> result = new List<PlayerFactionActivity>();
            if (doc == null) return result;

            FactionDef playerDef = null;
            if (!string.IsNullOrEmpty(doc.PlayerFactionGuid))
            {
                for (int i = 0; i < doc.FactionRecords.Count; i++)
                {
                    UniverseFactionRecord record = doc.FactionRecords[i];
                    if (record == null || !record.PlayerFaction) continue;
                    playerDef = DefDatabase<FactionDef>.GetNamedSilentFail(record.DefName);
                    break;
                }
            }
            if (playerDef == null)
                foreach (FactionDef def in DefDatabase<FactionDef>.AllDefsListForReading)
                    if (def.isPlayer) { playerDef = def; break; }

            List<string> planetIds = new List<string>(doc.VisitedPlanets);
            planetIds.Sort(StringComparer.Ordinal);
            for (int i = 0; i < planetIds.Count; i++)
            {
                string planetId = planetIds[i];
                if (string.IsNullOrEmpty(planetId)) continue;
                try
                {
                    // v7.9: "active" means the player actually STAYS here, not
                    // merely that an old save exists. A planet qualifies when the
                    // live game is on it, or when its save holds a player
                    // settlement (i.e. a real colony, not a parked ship).
                    bool current = GameComponent_UniverseAnchor.Current != null &&
                                   string.Equals(GameComponent_UniverseAnchor.Current.ActivePlanetId, planetId, StringComparison.Ordinal);
                    if (!current && !SaveHasPlayerColony(doc.Id, planetId)) continue;
                    PlanetDocument planet = planetId.StartsWith("M-", StringComparison.Ordinal)
                        ? (PlanetDocument)UniverseStore.LoadMoonIfExists(doc.Id, planetId)
                        : UniverseStore.LoadPlanetIfExists(doc.Id, planetId);
                    string name = planet != null && !string.IsNullOrEmpty(planet.DisplayName)
                        ? planet.DisplayName : planetId;
                    result.Add(new PlayerFactionActivity
                    {
                        PlanetId = planetId,
                        DisplayName = name,
                        FactionDef = playerDef,
                        LastVisitTick = planet != null ? planet.LastVisitTick : 0L,
                        IsCurrent = current
                    });
                }
                catch (Exception)
                {
                    // A half-written save must not break the pane.
                }
            }
            return result;
        }

        /// <summary>
        /// v7.9: does this planet's save contain a player settlement (a colony
        /// the crew actually lives in)? A save that only has the landed hull,
        /// cargo and a parked gravship does not mean the player stays here.
        /// Header-only scan keeps this cheap; the file is only opened once per
        /// cache refresh.
        /// </summary>
        public static bool SaveHasPlayerColony(string universeId, string planetId)
        {
            if (string.IsNullOrEmpty(planetId)) return false;
            try
            {
                string path = GenFilePaths.FilePathForSavedGame(
                    RimBoundUniverse.RBUTravel.UniverseTravelController.SaveNameForPlanet(planetId));
                if (!System.IO.File.Exists(path)) return false;

                System.Xml.Linq.XDocument save = System.Xml.Linq.XDocument.Load(path);
                System.Xml.Linq.XElement world = save.Descendants("worldObjects").FirstOrDefault();
                if (world == null) return false;
                foreach (System.Xml.Linq.XElement li in world.Elements("li"))
                {
                    if ((string)li.Element("def") == null) continue;
                    string defName = (string)li.Element("def");
                    if (!string.Equals(defName, "Settlement", StringComparison.Ordinal)) continue;
                    string faction = (string)li.Element("faction");
                    if (faction == null) continue;
                    if (IsPlayerFactionRef(save, faction)) return true;
                }
                return false;
            }
            catch (Exception)
            {
                // A mid-write save simply does not count as an active colony.
                return false;
            }
        }

        /// <summary>Map "Faction_8" back to a def and test whether it is the player's.</summary>
        private static bool IsPlayerFactionRef(System.Xml.Linq.XDocument save, string factionRef)
        {
            if (string.IsNullOrEmpty(factionRef)) return false;
            if (string.Equals(factionRef, "Player", StringComparison.Ordinal)) return true;
            if (!factionRef.StartsWith("Faction_", StringComparison.Ordinal)) return false;

            System.Xml.Linq.XElement manager = save.Descendants("factionManager").FirstOrDefault();
            if (manager == null) return false;
            System.Xml.Linq.XElement all = manager.Element("allFactions");
            if (all == null) return false;
            foreach (System.Xml.Linq.XElement li in all.Elements("li"))
            {
                string name = (string)li.Attribute("ID");
                if (string.Equals(name, factionRef, StringComparison.Ordinal))
                    return string.Equals((string)li.Element("def"), "PlayerColony", StringComparison.Ordinal) ||
                           string.Equals((string)li.Element("def"), "PlayerTribe", StringComparison.Ordinal) ||
                           string.Equals((string)li.Element("def"), "GravshipCrew", StringComparison.Ordinal);
            }
            return false;
        }

        /// <summary>One planet where the player faction is currently resident.</summary>
        public sealed class PlayerFactionActivity
        {
            public string PlanetId;
            public string DisplayName;
            public FactionDef FactionDef;
            public long LastVisitTick;
            public bool IsCurrent;
        }

        private static bool MayBeAbsent(RBUPlanetFactions.Slot slot)
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(slot.DefName);
            if (def == null) return false;
            return RBUPlanetFactions.MayBeAbsent(
                def.defName,
                def.isPlayer,
                RimBoundUniverse.RBUFaction.FactionUniverseRegistry.IsGlobalFaction(def.defName),
                def.hidden,
                def.requiredCountAtGameStart,
                def.permanentEnemyToEveryoneExceptPlayer);
        }

        /// <summary>defName -> highest slot + 1, for rebuilding the world-gen list.</summary>
        public static List<FactionDef> AllDefs(UniverseDocument doc)
        {
            List<FactionDef> result = new List<FactionDef>();
            List<RBUPlanetFactions.Slot> slots = SlotsFor(doc, null);
            for (int i = 0; i < slots.Count; i++)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(slots[i].DefName);
                if (def != null && !result.Contains(def)) result.Add(def);
            }
            return result;
        }
    }
}
