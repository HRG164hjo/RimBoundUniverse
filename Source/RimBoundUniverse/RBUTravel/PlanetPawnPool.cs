using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// One pawn parked in an old planet's pool. The Pawn is deep-saved with
    /// cross-save references stripped (see PlanetPawnPool.StripForPoolSave).
    /// </summary>
    public sealed class PlanetPawnPoolEntry : IExposable
    {
        public Pawn Pawn;
        public string SourcePlanetId = string.Empty;
        public string SourcePlanetName = string.Empty;
        public int SiteTile;
        public string SiteDefName = string.Empty;
        public string SiteLabel = string.Empty;
        public string Category = string.Empty;
        public string FactionGuid = string.Empty;
        public string FactionDefName = string.Empty;
        public bool FactionWasPlayer;
        public string GuestHostGuid = string.Empty;
        public string GuestHostDefName = string.Empty;
        public bool GuestHostWasPlayer;
        public string GuestSlaveGuid = string.Empty;
        public string GuestSlaveDefName = string.Empty;
        public bool GuestSlaveWasPlayer;

        public void ExposeData()
        {
            Scribe_Deep.Look(ref Pawn, "pawn");
            Scribe_Values.Look(ref SourcePlanetId, "sourcePlanetId", string.Empty);
            Scribe_Values.Look(ref SourcePlanetName, "sourcePlanetName", string.Empty);
            Scribe_Values.Look(ref SiteTile, "siteTile", 0);
            Scribe_Values.Look(ref SiteDefName, "siteDefName", string.Empty);
            Scribe_Values.Look(ref SiteLabel, "siteLabel", string.Empty);
            Scribe_Values.Look(ref Category, "category", string.Empty);
            Scribe_Values.Look(ref FactionGuid, "factionGuid", string.Empty);
            Scribe_Values.Look(ref FactionDefName, "factionDefName", string.Empty);
            Scribe_Values.Look(ref FactionWasPlayer, "factionWasPlayer", false);
            Scribe_Values.Look(ref GuestHostGuid, "guestHostGuid", string.Empty);
            Scribe_Values.Look(ref GuestHostDefName, "guestHostDefName", string.Empty);
            Scribe_Values.Look(ref GuestHostWasPlayer, "guestHostWasPlayer", false);
            Scribe_Values.Look(ref GuestSlaveGuid, "guestSlaveGuid", string.Empty);
            Scribe_Values.Look(ref GuestSlaveDefName, "guestSlaveDefName", string.Empty);
            Scribe_Values.Look(ref GuestSlaveWasPlayer, "guestSlaveWasPlayer", false);
        }
    }

    public sealed class PlanetGoodsPoolEntry : IExposable
    {
        public Thing Thing;
        public string SourcePlanetId = string.Empty;
        public string SourcePlanetName = string.Empty;
        public int SiteTile;
        public string SiteDefName = string.Empty;
        public string SiteLabel = string.Empty;

        public void ExposeData()
        {
            Scribe_Deep.Look(ref Thing, "thing");
            Scribe_Values.Look(ref SourcePlanetId, "sourcePlanetId", string.Empty);
            Scribe_Values.Look(ref SourcePlanetName, "sourcePlanetName", string.Empty);
            Scribe_Values.Look(ref SiteTile, "siteTile", 0);
            Scribe_Values.Look(ref SiteDefName, "siteDefName", string.Empty);
            Scribe_Values.Look(ref SiteLabel, "siteLabel", string.Empty);
        }
    }

    public sealed class PlanetPawnPoolDocument : IExposable
    {
        public string UniverseId = string.Empty;
        public string SourcePlanetId = string.Empty;
        public string SourcePlanetName = string.Empty;
        public List<PlanetPawnPoolEntry> Entries = new List<PlanetPawnPoolEntry>();
        public List<PlanetGoodsPoolEntry> Goods = new List<PlanetGoodsPoolEntry>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref UniverseId, "universeId", string.Empty);
            Scribe_Values.Look(ref SourcePlanetId, "sourcePlanetId", string.Empty);
            Scribe_Values.Look(ref SourcePlanetName, "sourcePlanetName", string.Empty);
            Scribe_Collections.Look(ref Entries, "entries", LookMode.Deep);
            Scribe_Collections.Look(ref Goods, "goods", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (Entries == null) Entries = new List<PlanetPawnPoolEntry>();
                for (int i = Entries.Count - 1; i >= 0; i--)
                {
                    PlanetPawnPoolEntry entry = Entries[i];
                    if (entry == null || entry.Pawn == null || entry.Pawn.Destroyed || entry.Pawn.Dead)
                        Entries.RemoveAt(i);
                }
                if (Goods == null) Goods = new List<PlanetGoodsPoolEntry>();
                for (int i = Goods.Count - 1; i >= 0; i--)
                {
                    PlanetGoodsPoolEntry entry = Goods[i];
                    if (entry == null || entry.Thing == null || entry.Thing.Destroyed || entry.Thing is Pawn)
                        Goods.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>
    /// CapturedSettlement lease pawn pool. Full world-map state (including WNA,
    /// VOE and Hegemony world objects) stays in the per-planet .rws; this pool
    /// carries the three lease pawn categories across planet switches so they
    /// can be extracted later without auto-restoring them into old sites.
    /// </summary>
    public static class PlanetPawnPool
    {
        public const string CategoryCamp = "camp";
        public const string CategoryWorker = "worker";
        public const string CategoryPrisoner = "prisoner";

        private const string PoolRoot = "rbuPlanetPawnPool";
        private const string PoolTag = "pool";

        private static readonly FieldInfo FactionField = AccessTools.Field(typeof(Thing), "factionInt");
        private static readonly FieldInfo GuestHostField = AccessTools.Field(typeof(Pawn_GuestTracker), "hostFactionInt");
        private static readonly FieldInfo GuestSlaveField = AccessTools.Field(typeof(Pawn_GuestTracker), "slaveFactionInt");
        private static readonly FieldInfo GuestConversionIdeoField = AccessTools.Field(typeof(Pawn_GuestTracker), "ideoForConversion");
        private static readonly FieldInfo PlayerAllowedAreasField = AccessTools.Field(typeof(Pawn_PlayerSettings), "allowedAreas");
        private static readonly FieldInfo PlayerMasterField = AccessTools.Field(typeof(Pawn_PlayerSettings), "master");

        private sealed class PoolTarget
        {
            public Pawn Pawn;
            public ThingOwner<Pawn> Owner;
            public string Category;
            public string SiteLabel;
            public string SiteDefName;
            public int SiteTile;
        }

        private sealed class GoodsTarget
        {
            public Thing Thing;
            public ThingOwner<Thing> Owner;
            public string SiteLabel;
            public string SiteDefName;
            public int SiteTile;
        }

        private sealed class StrippedGoodsRefs
        {
            public Thing Thing;
            public Faction Faction;
        }

        private sealed class StrippedPoolRefs
        {
            public Pawn Pawn;
            public RBUGravshipTransfer.CrossSaveRefs CrossSave;
            public Faction Faction;
            public Faction GuestHost;
            public Faction GuestSlave;
            public Ideo ConversionIdeo;
            public List<KeyValuePair<FieldInfo, object>> OwnershipBuildings;
            public Pawn_PlayerSettings PlayerSettings;
            public object AllowedAreas;
            public Pawn Master;
        }

        public static bool HasAnyPoolEntries()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null || string.IsNullOrEmpty(anchor.UniverseId)) return false;
            string directory = UniversePaths.PlanetStateDirectory(anchor.UniverseId);
            if (!Directory.Exists(directory)) return false;
            try
            {
                foreach (string file in Directory.GetFiles(directory, "*" + UniversePaths.PawnPoolExtension))
                {
                    if (new FileInfo(file).Length > 0) return true;
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not scan planet pawn pools: " + ex.Message);
            }
            return false;
        }

        public static void OpenExtractionDialogForMap(Pawn negotiator)
        {
            if (negotiator == null || negotiator.Map == null) return;
            if (!HasAnyPoolEntries())
            {
                Messages.Message(RBUText.T("Extract_None"), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Find.WindowStack.Add(new Dialog_ExtractPlanetPawns(
                negotiator.Map, null, negotiator.Position, negotiator));
        }

        public static void OpenExtractionDialogForCaravan(Caravan caravan)
        {
            if (caravan == null || !caravan.Spawned || caravan.Faction != Faction.OfPlayer) return;
            if (!HasAnyPoolEntries())
            {
                Messages.Message(RBUText.T("Extract_None"), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Find.WindowStack.Add(new Dialog_ExtractPlanetPawns(
                null, caravan, IntVec3.Invalid, null));
        }

        public static List<string> ListPoolPlanetIds(string universeId)
        {
            List<string> ids = new List<string>();
            if (string.IsNullOrEmpty(universeId)) return ids;
            string directory = UniversePaths.PlanetStateDirectory(universeId);
            if (!Directory.Exists(directory)) return ids;
            try
            {
                foreach (string file in Directory.GetFiles(directory, "*" + UniversePaths.PawnPoolExtension))
                {
                    string id = Path.GetFileNameWithoutExtension(file);
                    if (!string.IsNullOrEmpty(id) && !ids.Contains(id) &&
                        new FileInfo(file).Length > 0)
                        ids.Add(id);
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not list planet pawn pools: " + ex.Message);
            }
            return ids;
        }

        public static PlanetPawnPoolDocument LoadDocument(string universeId, string planetId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return null;
            string path = UniversePaths.PawnPoolFile(universeId, planetId);
            if (!File.Exists(path)) return null;
            try
            {
                Scribe.loader.InitLoading(path);
                PlanetPawnPoolDocument document = null;
                Scribe_Deep.Look(ref document, PoolTag);
                Scribe.loader.FinalizeLoading();
                if (document != null)
                {
                    if (document.Entries == null) document.Entries = new List<PlanetPawnPoolEntry>();
                    if (document.Goods == null) document.Goods = new List<PlanetGoodsPoolEntry>();
                    if (string.IsNullOrEmpty(document.SourcePlanetId))
                        document.SourcePlanetId = planetId;
                    if (string.IsNullOrEmpty(document.UniverseId))
                        document.UniverseId = universeId;
                }
                return document;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not load planet pawn pool " + path + ": " + ex);
                Scribe.ForceStop();
                return null;
            }
        }

        private static bool HasPoolContent(PlanetPawnPoolDocument document)
        {
            return document != null &&
                   ((document.Entries != null && document.Entries.Count > 0) ||
                    (document.Goods != null && document.Goods.Count > 0));
        }

        private static bool WriteDocument(string universeId, string sourcePlanetId, PlanetPawnPoolDocument document)
        {
            if (!HasPoolContent(document))
                return DeletePoolFile(universeId, sourcePlanetId);
            if (!UniversePaths.EnsurePlanetStateDirectory(universeId)) return false;
            string path = UniversePaths.PawnPoolFile(universeId, sourcePlanetId);
            string tempPath = path + ".tmp";
            string backupPath = path + ".bak";
            bool hadPrevious = File.Exists(path);
            try
            {
                string directory = Path.GetDirectoryName(tempPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);
                Scribe.saver.InitSaving(tempPath, PoolRoot);
                PlanetPawnPoolDocument toSave = document;
                Scribe_Deep.Look(ref toSave, PoolTag);
                Scribe.saver.FinalizeSaving();
                if (hadPrevious)
                {
                    try { File.Copy(path, backupPath, overwrite: true); } catch { }
                    try { File.Replace(tempPath, path, null, ignoreMetadataErrors: true); }
                    catch (IOException) { File.Copy(tempPath, path, overwrite: true); }
                }
                else
                {
                    File.Move(tempPath, path);
                }
                if (File.Exists(tempPath)) TryDelete(tempPath);
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not write planet pawn pool " + path + ": " + ex);
                Scribe.ForceStop();
                TryDelete(tempPath);
                return false;
            }
        }

        private static bool DeletePoolFile(string universeId, string sourcePlanetId)
        {
            try
            {
                string path = UniversePaths.PawnPoolFile(universeId, sourcePlanetId);
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not delete empty planet pawn pool: " + ex.Message);
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not delete temporary pool file: " + ex.Message);
            }
        }

        /// <summary>Capture WNA CapturedSettlement workers, prisoners and stored goods on
        /// departure, merge them into this planet's existing pool, and remove them
        /// from the source site before the source .rws is written.</summary>
        public static int CaptureForDeparture(string universeId, string sourcePlanetId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(sourcePlanetId)) return 0;
            List<PoolTarget> targets = new List<PoolTarget>();
            List<GoodsTarget> goodsTargets = new List<GoodsTarget>();
            CollectWNATargets(out string sourcePlanetName, targets, goodsTargets);
            if (targets.Count == 0 && goodsTargets.Count == 0) return 0;

            PlanetPawnPoolDocument existing = null;
            string poolPath = UniversePaths.PawnPoolFile(universeId, sourcePlanetId);
            if (File.Exists(poolPath))
            {
                existing = LoadDocument(universeId, sourcePlanetId);
                if (existing == null)
                {
                    RBULog.Warning("[RBU] Existing pool for " + sourcePlanetId +
                                   " could not be read; skipping capture to avoid overwriting it.");
                    return 0;
                }
            }
            if (existing == null)
            {
                existing = new PlanetPawnPoolDocument
                {
                    UniverseId = universeId,
                    SourcePlanetId = sourcePlanetId,
                    SourcePlanetName = sourcePlanetName
                };
            }
            if (string.IsNullOrEmpty(existing.SourcePlanetName))
                existing.SourcePlanetName = sourcePlanetName;
            if (existing.Entries == null) existing.Entries = new List<PlanetPawnPoolEntry>();
            if (existing.Goods == null) existing.Goods = new List<PlanetGoodsPoolEntry>();

            HashSet<Pawn> poolSet = new HashSet<Pawn>();
            for (int i = 0; i < existing.Entries.Count; i++)
            {
                Pawn p = existing.Entries[i]?.Pawn;
                if (p != null && !p.Destroyed && !p.Dead) poolSet.Add(p);
            }
            List<PoolTarget> accepted = new List<PoolTarget>();
            for (int i = 0; i < targets.Count; i++)
            {
                PoolTarget target = targets[i];
                if (target?.Pawn == null || target.Pawn.Destroyed || target.Pawn.Dead) continue;
                if (poolSet.Contains(target.Pawn)) continue;
                accepted.Add(target);
                poolSet.Add(target.Pawn);
            }

            HashSet<Thing> goodsSet = new HashSet<Thing>();
            for (int i = 0; i < existing.Goods.Count; i++)
            {
                Thing thing = existing.Goods[i]?.Thing;
                if (thing != null && !thing.Destroyed) goodsSet.Add(thing);
            }
            List<GoodsTarget> acceptedGoods = new List<GoodsTarget>();
            for (int i = 0; i < goodsTargets.Count; i++)
            {
                GoodsTarget target = goodsTargets[i];
                if (target?.Thing == null || target.Thing.Destroyed || target.Thing is Pawn) continue;
                if (goodsSet.Contains(target.Thing)) continue;
                acceptedGoods.Add(target);
                goodsSet.Add(target.Thing);
            }
            if (accepted.Count == 0 && acceptedGoods.Count == 0) return 0;

            List<StrippedPoolRefs> strippedRefs = new List<StrippedPoolRefs>();
            List<StrippedGoodsRefs> strippedGoods = new List<StrippedGoodsRefs>();
            try
            {
                for (int i = 0; i < accepted.Count; i++)
                {
                    PoolTarget target = accepted[i];
                    try
                    {
                        if (target.Pawn.jobs != null)
                            target.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    }
                    catch (Exception ex)
                    {
                        RBULog.Warning("[RBU] Could not end job for pooled pawn " + target.Pawn + ": " + ex.Message);
                    }
                    RBUTravellingPawns.DropForeignRelations(target.Pawn, poolSet);
                }

                for (int i = 0; i < accepted.Count; i++)
                {
                    PoolTarget target = accepted[i];
                    Pawn pawn = target.Pawn;
                    Faction faction = pawn.Faction;
                    Faction guestHost = pawn.guest?.HostFaction;
                    Faction guestSlave = pawn.guest?.SlaveFaction;
                    existing.Entries.Add(new PlanetPawnPoolEntry
                    {
                        Pawn = pawn,
                        SourcePlanetId = sourcePlanetId,
                        SourcePlanetName = sourcePlanetName,
                        SiteTile = target.SiteTile,
                        SiteDefName = target.SiteDefName,
                        SiteLabel = target.SiteLabel,
                        Category = target.Category,
                        FactionGuid = faction != null && FactionGuidRegistry.TryGetGuid(faction, out string fg) ? fg : string.Empty,
                        FactionDefName = faction?.def?.defName ?? string.Empty,
                        FactionWasPlayer = faction == Faction.OfPlayer,
                        GuestHostGuid = guestHost != null && FactionGuidRegistry.TryGetGuid(guestHost, out string hg) ? hg : string.Empty,
                        GuestHostDefName = guestHost?.def?.defName ?? string.Empty,
                        GuestHostWasPlayer = guestHost == Faction.OfPlayer,
                        GuestSlaveGuid = guestSlave != null && FactionGuidRegistry.TryGetGuid(guestSlave, out string sg) ? sg : string.Empty,
                        GuestSlaveDefName = guestSlave?.def?.defName ?? string.Empty,
                        GuestSlaveWasPlayer = guestSlave == Faction.OfPlayer
                    });
                }

                for (int i = 0; i < acceptedGoods.Count; i++)
                {
                    GoodsTarget target = acceptedGoods[i];
                    existing.Goods.Add(new PlanetGoodsPoolEntry
                    {
                        Thing = target.Thing,
                        SourcePlanetId = sourcePlanetId,
                        SourcePlanetName = sourcePlanetName,
                        SiteTile = target.SiteTile,
                        SiteDefName = target.SiteDefName,
                        SiteLabel = target.SiteLabel
                    });
                }

                for (int i = 0; i < existing.Entries.Count; i++)
                {
                    PlanetPawnPoolEntry entry = existing.Entries[i];
                    if (entry?.Pawn != null)
                        strippedRefs.Add(StripForPoolSave(entry.Pawn));
                }
                for (int i = 0; i < existing.Goods.Count; i++)
                {
                    PlanetGoodsPoolEntry entry = existing.Goods[i];
                    if (entry?.Thing != null)
                        strippedGoods.Add(StripGoodsForPoolSave(entry.Thing));
                }

                if (!WriteDocument(universeId, sourcePlanetId, existing))
                {
                    RBULog.Warning("[RBU] Pool write failed; source lease pawns and goods were left in place.");
                    return 0;
                }
            }
            finally
            {
                for (int i = 0; i < strippedRefs.Count; i++)
                    RestoreAfterPoolSave(strippedRefs[i]);
                for (int i = 0; i < strippedGoods.Count; i++)
                    RestoreGoodsAfterPoolSave(strippedGoods[i]);
            }

            int removed = 0;
            for (int i = 0; i < accepted.Count; i++)
            {
                PoolTarget target = accepted[i];
                try
                {
                    if (target.Owner != null && target.Owner.Contains(target.Pawn))
                    {
                        if (target.Owner.Remove(target.Pawn)) removed++;
                    }
                    target.Pawn.holdingOwner?.Remove(target.Pawn);
                    if (target.Pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(target.Pawn);
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not remove pooled pawn " + target.Pawn + " from its site: " + ex.Message);
                }
            }
            if (removed != accepted.Count)
            {
                RBULog.Warning("[RBU] Pool captured " + accepted.Count +
                               " pawn(s) but removed " + removed + " from source WNA sites.");
            }

            int removedGoods = 0;
            for (int i = 0; i < acceptedGoods.Count; i++)
            {
                GoodsTarget target = acceptedGoods[i];
                try
                {
                    if (target.Owner != null && target.Owner.Contains(target.Thing) &&
                        target.Owner.Remove(target.Thing))
                        removedGoods++;
                    else if (target.Thing.holdingOwner != null)
                    {
                        target.Thing.holdingOwner.Remove(target.Thing);
                        removedGoods++;
                    }
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not remove pooled good " + target.Thing + " from its site: " + ex.Message);
                }
            }
            if (removedGoods != acceptedGoods.Count)
            {
                RBULog.Warning("[RBU] Pool captured " + acceptedGoods.Count +
                               " good stack(s) but removed " + removedGoods + " from source WNA sites.");
            }

            UpdatePlanetSummary(universeId, sourcePlanetId, existing.Entries.Count, existing.Goods.Count);
            NotifyWNAAfterLeaseChange();
            RBULog.Message("[RBU] Captured " + accepted.Count + " WNA lease pawn(s) and " +
                           acceptedGoods.Count + " good stack(s) from " + sourcePlanetId +
                           " into planet pool (" + existing.Entries.Count + " pawn, " +
                           existing.Goods.Count + " goods total).");
            return accepted.Count + acceptedGoods.Count;
        }

        private static void CollectWNATargets(out string sourcePlanetName, List<PoolTarget> pawnTargets,
            List<GoodsTarget> goodsTargets)
        {
            sourcePlanetName = string.Empty;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            string planetId = anchor?.ActivePlanetId;
            if (anchor?.Planet != null &&
                !string.IsNullOrEmpty(anchor.Planet.DisplayName))
                sourcePlanetName = anchor.Planet.DisplayName;
            else if (anchor?.Planet != null &&
                     !string.IsNullOrEmpty(anchor.Planet.SystemName))
                sourcePlanetName = anchor.Planet.SystemName;
            else if (!string.IsNullOrEmpty(planetId))
                sourcePlanetName = planetId;

            Type siteType = AccessTools.TypeByName("WNA.WNAWorldObject.WorldObject_WNACapturedSettlement");
            if (siteType == null || Find.WorldObjects == null) return;
            MethodInfo getLease = siteType.GetMethod("GetLeaseComp", BindingFlags.Public | BindingFlags.Instance);
            if (getLease == null) return;

            foreach (WorldObject obj in Find.WorldObjects.AllWorldObjects)
            {
                if (obj == null || obj.Destroyed || !siteType.IsInstanceOfType(obj)) continue;
                object leaseComp = null;
                try { leaseComp = getLease.Invoke(obj, null); }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not read WNA lease comp on " + obj + ": " + ex.Message);
                    continue;
                }
                if (leaseComp == null) continue;
                AddOwnerTargets(pawnTargets, leaseComp, obj, "workers", CategoryWorker);
                AddOwnerTargets(pawnTargets, leaseComp, obj, "prisoners", CategoryPrisoner);
                AddGoodsTargets(goodsTargets, leaseComp, obj, "goods");
            }
        }

        private static void AddGoodsTargets(List<GoodsTarget> targets, object leaseComp, WorldObject site,
            string fieldName)
        {
            FieldInfo field = leaseComp.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            ThingOwner<Thing> owner = field?.GetValue(leaseComp) as ThingOwner<Thing>;
            if (owner == null || owner.Count == 0) return;
            string label = site.Label;
            string defName = site.def?.defName ?? string.Empty;
            int tile = site.Tile.Valid ? site.Tile.tileId : 0;
            for (int i = 0; i < owner.Count; i++)
            {
                Thing thing = owner[i];
                if (thing == null || thing.Destroyed || thing is Pawn) continue;
                if (targets.Exists(t => t.Thing == thing)) continue;
                targets.Add(new GoodsTarget
                {
                    Thing = thing,
                    Owner = owner,
                    SiteLabel = label,
                    SiteDefName = defName,
                    SiteTile = tile
                });
            }
        }

        private static void AddOwnerTargets(List<PoolTarget> targets, object leaseComp, WorldObject site,
            string fieldName, string category)
        {
            FieldInfo field = leaseComp.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            ThingOwner<Pawn> owner = field?.GetValue(leaseComp) as ThingOwner<Pawn>;
            if (owner == null || owner.Count == 0) return;
            string label = site.Label;
            string defName = site.def?.defName ?? string.Empty;
            int tile = site.Tile.Valid ? site.Tile.tileId : 0;
            for (int i = 0; i < owner.Count; i++)
            {
                Pawn pawn = owner[i];
                if (pawn == null || pawn.Destroyed || pawn.Dead) continue;
                if (targets.Exists(t => t.Pawn == pawn)) continue;
                targets.Add(new PoolTarget
                {
                    Pawn = pawn,
                    Owner = owner,
                    Category = category,
                    SiteLabel = label,
                    SiteDefName = defName,
                    SiteTile = tile
                });
            }
        }

        private static StrippedPoolRefs StripForPoolSave(Pawn pawn)
        {
            StrippedPoolRefs stripped = new StrippedPoolRefs { Pawn = pawn };
            if (pawn == null) return stripped;
            try
            {
                stripped.CrossSave = RBUGravshipTransfer.StripCrossSaveReferences(pawn);
                stripped.Faction = pawn.Faction;
                if (FactionField != null) FactionField.SetValue(pawn, null);

                if (pawn.guest != null)
                {
                    stripped.GuestHost = pawn.guest.HostFaction;
                    stripped.GuestSlave = pawn.guest.SlaveFaction;
                    stripped.ConversionIdeo = pawn.guest.ideoForConversion;
                    GuestHostField?.SetValue(pawn.guest, null);
                    GuestSlaveField?.SetValue(pawn.guest, null);
                    GuestConversionIdeoField?.SetValue(pawn.guest, null);
                }

                if (pawn.ownership != null)
                {
                    stripped.OwnershipBuildings = new List<KeyValuePair<FieldInfo, object>>();
                    FieldInfo[] fields = typeof(Pawn_Ownership).GetFields(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    for (int i = 0; i < fields.Length; i++)
                    {
                        if (!typeof(Building).IsAssignableFrom(fields[i].FieldType)) continue;
                        object value = fields[i].GetValue(pawn.ownership);
                        stripped.OwnershipBuildings.Add(new KeyValuePair<FieldInfo, object>(fields[i], value));
                        fields[i].SetValue(pawn.ownership, null);
                    }
                }

                if (pawn.playerSettings != null)
                {
                    stripped.PlayerSettings = pawn.playerSettings;
                    if (PlayerAllowedAreasField != null)
                    {
                        stripped.AllowedAreas = PlayerAllowedAreasField.GetValue(pawn.playerSettings);
                        PlayerAllowedAreasField.SetValue(pawn.playerSettings, new Dictionary<Map, Area>());
                    }
                    if (PlayerMasterField != null)
                    {
                        stripped.Master = PlayerMasterField.GetValue(pawn.playerSettings) as Pawn;
                        PlayerMasterField.SetValue(pawn.playerSettings, null);
                    }
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not strip pool-only references from " + pawn + ": " + ex.Message);
            }
            return stripped;
        }

        private static void RestoreAfterPoolSave(StrippedPoolRefs stripped)
        {
            if (stripped == null || stripped.Pawn == null) return;
            try
            {
                RBUGravshipTransfer.RestoreCrossSaveReferences(stripped.CrossSave);
                if (FactionField != null) FactionField.SetValue(stripped.Pawn, stripped.Faction);
                if (stripped.Pawn.guest != null)
                {
                    GuestHostField?.SetValue(stripped.Pawn.guest, stripped.GuestHost);
                    GuestSlaveField?.SetValue(stripped.Pawn.guest, stripped.GuestSlave);
                    GuestConversionIdeoField?.SetValue(stripped.Pawn.guest, stripped.ConversionIdeo);
                }
                if (stripped.OwnershipBuildings != null && stripped.Pawn.ownership != null)
                {
                    for (int i = 0; i < stripped.OwnershipBuildings.Count; i++)
                        stripped.OwnershipBuildings[i].Key.SetValue(
                            stripped.Pawn.ownership, stripped.OwnershipBuildings[i].Value);
                }
                if (stripped.PlayerSettings != null)
                {
                    if (PlayerAllowedAreasField != null)
                        PlayerAllowedAreasField.SetValue(stripped.PlayerSettings, stripped.AllowedAreas);
                    if (PlayerMasterField != null)
                        PlayerMasterField.SetValue(stripped.PlayerSettings, stripped.Master);
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not restore references on pooled pawn " + stripped.Pawn + ": " + ex.Message);
            }
        }

        private static StrippedGoodsRefs StripGoodsForPoolSave(Thing thing)
        {
            StrippedGoodsRefs stripped = new StrippedGoodsRefs { Thing = thing };
            if (thing == null) return stripped;
            try
            {
                stripped.Faction = thing.Faction;
                if (FactionField != null) FactionField.SetValue(thing, null);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not strip pool-only references from " + thing + ": " + ex.Message);
            }
            return stripped;
        }

        private static void RestoreGoodsAfterPoolSave(StrippedGoodsRefs stripped)
        {
            if (stripped == null || stripped.Thing == null) return;
            try
            {
                if (FactionField != null) FactionField.SetValue(stripped.Thing, stripped.Faction);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not restore references on pooled good " + stripped.Thing + ": " + ex.Message);
            }
        }

        /// <summary>Record which .rws carries the current planet's world state and
        /// persist the pool summary into <planetId>.world.</summary>
        public static void RecordWorldProgress(string universeId, string planetId, string worldSaveName)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return;
            PlanetDocument planetDoc = ActivePlanetDocument(universeId, planetId);
            bool persistSeparately = planetDoc == null;
            if (planetDoc == null)
                planetDoc = LoadPlanetDocument(universeId, planetId);
            if (planetDoc == null) return;

            planetDoc.WorldSaveName = worldSaveName ?? string.Empty;
            planetDoc.WorldProgressTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0L;
            string poolPath = UniversePaths.PawnPoolFile(universeId, planetId);
            bool hasPool = File.Exists(poolPath) && new FileInfo(poolPath).Length > 0;
            if (!hasPool)
            {
                planetDoc.PawnPoolCount = 0;
                planetDoc.PawnPoolFile = string.Empty;
            }
            else if (planetDoc.PawnPoolCount <= 0 && string.IsNullOrEmpty(planetDoc.PawnPoolFile))
            {
                PlanetPawnPoolDocument pool = LoadDocument(universeId, planetId);
                if (pool != null && HasPoolContent(pool))
                {
                    planetDoc.PawnPoolCount = pool.Entries.Count;
                    planetDoc.PawnPoolFile = UniversePaths.PawnPoolRelativePath(planetId);
                }
            }
            else if (!string.IsNullOrEmpty(planetDoc.PawnPoolFile) || planetDoc.PawnPoolCount > 0)
            {
                planetDoc.PawnPoolFile = UniversePaths.PawnPoolRelativePath(planetId);
            }

            if (persistSeparately)
                SavePlanetDocument(universeId, planetDoc);
            else
                GameComponent_UniverseAnchor.Current?.SaveExternal();
        }

        public static void RefreshOptionalWorldModsAfterLoad()
        {
            NotifyWNAAfterLeaseChange();
        }

        private static void NotifyWNAAfterLeaseChange()
        {
            try
            {
                Type type = AccessTools.TypeByName("WNA.WNAWorldComp.WorldComp_WNASiteRental");
                if (type == null) return;
                PropertyInfo instanceProp = type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                object instance = instanceProp?.GetValue(null);
                if (instance == null) return;
                MethodInfo notify = type.GetMethod("NotifyLeaseStateChanged", BindingFlags.Public | BindingFlags.Instance);
                notify?.Invoke(instance, null);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not refresh WNA lease state: " + ex.Message);
            }
        }

        internal static void UpdatePlanetSummary(string universeId, string planetId, int pawnCount, int goodsCount)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return;
            PlanetDocument doc = ActivePlanetDocument(universeId, planetId);
            bool persistSeparately = doc == null;
            if (doc == null) doc = LoadPlanetDocument(universeId, planetId);
            if (doc == null) return;
            doc.PawnPoolCount = Math.Max(0, pawnCount);
            doc.PawnPoolFile = (pawnCount > 0 || goodsCount > 0)
                ? UniversePaths.PawnPoolRelativePath(planetId)
                : string.Empty;
            if (persistSeparately) SavePlanetDocument(universeId, doc);
            else GameComponent_UniverseAnchor.Current?.SaveExternal();
        }

        private static PlanetDocument ActivePlanetDocument(string universeId, string planetId)
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null || anchor.Planet == null) return null;
            if (!string.Equals(anchor.UniverseId, universeId, StringComparison.Ordinal)) return null;
            if (!string.Equals(anchor.ActivePlanetId, planetId, StringComparison.Ordinal)) return null;
            return anchor.Planet;
        }

        private static PlanetDocument LoadPlanetDocument(string universeId, string planetId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return null;
            if (planetId.StartsWith("M-", StringComparison.Ordinal) ||
                File.Exists(UniversePaths.MoonFile(universeId, planetId)))
                return UniverseStore.LoadMoonIfExists(universeId, planetId);
            return UniverseStore.LoadPlanetIfExists(universeId, planetId);
        }

        private static void SavePlanetDocument(string universeId, PlanetDocument document)
        {
            if (document is MoonDocument moon) UniverseStore.SaveMoon(universeId, moon);
            else UniverseStore.SavePlanet(universeId, document);
        }

        internal static int ExtractFromDocument(PlanetPawnPoolDocument document,
            HashSet<PlanetPawnPoolEntry> selectedPawns, HashSet<PlanetGoodsPoolEntry> selectedGoods,
            Map map, Caravan caravan, IntVec3 anchorCell,
            out int extractedPawns, out int extractedGoods, out int failedPawns, out int failedGoods)
        {
            extractedPawns = 0;
            extractedGoods = 0;
            failedPawns = 0;
            failedGoods = 0;
            if (document == null) return 0;
            Faction player = Faction.OfPlayer;
            Map targetMap = map != null && Find.Maps.Contains(map) ? map : null;
            Caravan targetCaravan = caravan != null && caravan.Spawned && caravan.Faction == player ? caravan : null;
            if (player == null || (targetMap == null && targetCaravan == null)) return 0;

            List<PlanetPawnPoolEntry> removedPawns = new List<PlanetPawnPoolEntry>();
            if (selectedPawns != null && selectedPawns.Count > 0 && document.Entries != null)
            {
                List<PlanetPawnPoolEntry> taking = new List<PlanetPawnPoolEntry>();
                for (int i = 0; i < document.Entries.Count; i++)
                {
                    PlanetPawnPoolEntry entry = document.Entries[i];
                    if (entry != null && selectedPawns.Contains(entry)) taking.Add(entry);
                }

                HashSet<Pawn> takingPawns = new HashSet<Pawn>();
                for (int i = 0; i < taking.Count; i++)
                {
                    Pawn p = taking[i].Pawn;
                    if (p != null && !p.Destroyed && !p.Dead) takingPawns.Add(p);
                }

                Ideo playerIdeo = player.ideos != null ? player.ideos.PrimaryIdeo : null;
                for (int i = 0; i < taking.Count; i++)
                {
                    PlanetPawnPoolEntry entry = taking[i];
                    Pawn pawn = entry.Pawn;
                    if (pawn == null || pawn.Destroyed || pawn.Dead)
                    {
                        removedPawns.Add(entry);
                        continue;
                    }
                    try
                    {
                        PrepareExtractedPawn(pawn, entry, player, playerIdeo, takingPawns,
                            targetMap, targetCaravan, anchorCell);
                        removedPawns.Add(entry);
                        extractedPawns++;
                    }
                    catch (Exception ex)
                    {
                        failedPawns++;
                        RBULog.Warning("[RBU] Could not extract pooled pawn " + pawn + ": " + ex);
                    }
                }
            }
            for (int i = 0; i < removedPawns.Count; i++)
                document.Entries.Remove(removedPawns[i]);

            List<PlanetGoodsPoolEntry> removedGoods = new List<PlanetGoodsPoolEntry>();
            if (selectedGoods != null && selectedGoods.Count > 0 && document.Goods != null)
            {
                List<PlanetGoodsPoolEntry> taking = new List<PlanetGoodsPoolEntry>();
                for (int i = 0; i < document.Goods.Count; i++)
                {
                    PlanetGoodsPoolEntry entry = document.Goods[i];
                    if (entry != null && selectedGoods.Contains(entry)) taking.Add(entry);
                }
                for (int i = 0; i < taking.Count; i++)
                {
                    PlanetGoodsPoolEntry entry = taking[i];
                    Thing thing = entry.Thing;
                    if (thing == null || thing.Destroyed || thing is Pawn)
                    {
                        removedGoods.Add(entry);
                        continue;
                    }
                    try
                    {
                        PrepareExtractedGood(thing, targetMap, targetCaravan, anchorCell);
                        removedGoods.Add(entry);
                        extractedGoods++;
                    }
                    catch (Exception ex)
                    {
                        failedGoods++;
                        RBULog.Warning("[RBU] Could not extract pooled good " + thing + ": " + ex);
                    }
                }
            }
            for (int i = 0; i < removedGoods.Count; i++)
                document.Goods.Remove(removedGoods[i]);
            if (extractedGoods > 0 && targetCaravan != null)
                targetCaravan.RecacheInventory();

            if (removedPawns.Count > 0 || removedGoods.Count > 0)
            {
                HashSet<Pawn> remainingPawns = new HashSet<Pawn>();
                for (int i = 0; i < document.Entries.Count; i++)
                {
                    Pawn p = document.Entries[i]?.Pawn;
                    if (p != null && !p.Destroyed && !p.Dead) remainingPawns.Add(p);
                }
                for (int i = 0; i < document.Entries.Count; i++)
                {
                    Pawn p = document.Entries[i]?.Pawn;
                    if (p == null || p.Destroyed || p.Dead) continue;
                    RBUTravellingPawns.DropForeignRelations(p, remainingPawns);
                }
                string universeId = document.UniverseId;
                string sourcePlanetId = document.SourcePlanetId;
                if (!string.IsNullOrEmpty(universeId) && !string.IsNullOrEmpty(sourcePlanetId))
                {
                    List<StrippedPoolRefs> remainingRefs = new List<StrippedPoolRefs>();
                    List<StrippedGoodsRefs> remainingGoodsRefs = new List<StrippedGoodsRefs>();
                    try
                    {
                        for (int i = 0; i < document.Entries.Count; i++)
                        {
                            Pawn p = document.Entries[i]?.Pawn;
                            if (p != null && !p.Destroyed && !p.Dead)
                                remainingRefs.Add(StripForPoolSave(p));
                        }
                        for (int i = 0; i < document.Goods.Count; i++)
                        {
                            Thing thing = document.Goods[i]?.Thing;
                            if (thing != null && !thing.Destroyed && !(thing is Pawn))
                                remainingGoodsRefs.Add(StripGoodsForPoolSave(thing));
                        }
                        bool saved = WriteDocument(universeId, sourcePlanetId, document);
                        if (saved)
                            UpdatePlanetSummary(universeId, sourcePlanetId,
                                document.Entries.Count, document.Goods.Count);
                        else
                            RBULog.Warning("[RBU] Could not rewrite planet pool after extraction for " +
                                           sourcePlanetId + "; summary left unchanged.");
                    }
                    finally
                    {
                        for (int i = 0; i < remainingRefs.Count; i++)
                            RestoreAfterPoolSave(remainingRefs[i]);
                        for (int i = 0; i < remainingGoodsRefs.Count; i++)
                            RestoreGoodsAfterPoolSave(remainingGoodsRefs[i]);
                    }
                }
            }
            return extractedPawns + extractedGoods;
        }

        private static void PrepareExtractedGood(Thing thing, Map targetMap, Caravan targetCaravan, IntVec3 anchorCell)
        {
            if (thing == null || thing.Destroyed || thing is Pawn)
                throw new InvalidOperationException("Invalid pooled good.");
            if (thing.holdingOwner != null)
            {
                thing.holdingOwner.Remove(thing);
                if (thing.holdingOwner != null)
                    throw new InvalidOperationException("Could not detach pooled good from its old holder.");
            }
            RebaseThingLoadIds(thing);

            if (targetCaravan != null)
            {
                Pawn carrier = CaravanInventoryUtility.FindPawnToMoveInventoryTo(
                    thing, targetCaravan.PawnsListForReading, null);
                if (carrier == null || carrier.inventory == null ||
                    !carrier.inventory.innerContainer.TryAdd(thing))
                    throw new InvalidOperationException("No caravan member can carry the extracted good.");
                return;
            }

            IntVec3 cell = FindGoodsSpawnCell(targetMap, anchorCell);
            if (!GenPlace.TryPlaceThing(thing, cell, targetMap, ThingPlaceMode.Near))
                throw new InvalidOperationException("Could not place extracted good on the target map.");
        }

        private static void RebaseThingLoadIds(Thing thing)
        {
            if (thing == null || Current.Game == null || Current.Game.uniqueIDsManager == null) return;
            UniqueIDsManager ids = Current.Game.uniqueIDsManager;
            try
            {
                if (thing.def != null && thing.def.HasThingIDNumber)
                    thing.thingIDNumber = ids.GetNextThingID();
                if (thing is MinifiedThing minified && minified.InnerThing != null)
                    RebaseThingLoadIds(minified.InnerThing);
                if (thing is Corpse corpse && corpse.InnerPawn != null)
                    RBUTravellingPawns.RebaseLoadIds(corpse.InnerPawn);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not rebase load IDs for pooled good " + thing + ": " + ex.Message);
            }
        }

        private static IntVec3 FindGoodsSpawnCell(Map map, IntVec3 anchor)
        {
            if (anchor.IsValid && anchor.InBounds(map) &&
                CellFinder.TryFindRandomCellNear(anchor, map, 12,
                    c => c.Standable(map) && !c.Fogged(map), out IntVec3 cell))
                return cell;
            if (CellFinder.TryFindRandomSpawnCellForPawnNear(map.Center, map, out cell, 10))
                return cell;
            if (CellFinder.TryFindRandomCellNear(map.Center, map, 30,
                    c => c.Standable(map) && !c.Fogged(map), out cell))
                return cell;
            return DropCellFinder.TradeDropSpot(map);
        }

        private static void PrepareExtractedPawn(Pawn pawn, PlanetPawnPoolEntry entry, Faction player, Ideo playerIdeo,
            HashSet<Pawn> takingPawns, Map targetMap, Caravan targetCaravan, IntVec3 anchorCell)
        {
            if (pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(pawn);
            if (pawn.Spawned) pawn.DeSpawnOrDeselect();

            bool playerSide = entry.Category != CategoryPrisoner;
            Faction faction = ResolveFaction(entry.FactionGuid, entry.FactionDefName, entry.FactionWasPlayer);
            if (playerSide && faction == null) faction = player;
            pawn.SetFactionDirect(faction);

            Faction host = ResolveFaction(entry.GuestHostGuid, entry.GuestHostDefName, entry.GuestHostWasPlayer);
            Faction slave = ResolveFaction(entry.GuestSlaveGuid, entry.GuestSlaveDefName, entry.GuestSlaveWasPlayer);
            if (pawn.IsPrisoner && host == null) host = player;
            if (pawn.IsSlave && slave == null) slave = player;
            if (pawn.guest != null)
            {
                GuestHostField?.SetValue(pawn.guest, host);
                GuestSlaveField?.SetValue(pawn.guest, slave);
                GuestConversionIdeoField?.SetValue(pawn.guest, null);
            }

            Ideo ideo = playerIdeo;
            if (!playerSide && faction?.ideos?.PrimaryIdeo != null)
                ideo = faction.ideos.PrimaryIdeo;
            RBUTravellingPawns.RebindIdeo(pawn, ideo);
            RBUTravellingPawns.DropForeignRelations(pawn, takingPawns);
            RBUTravellingPawns.RebaseLoadIds(pawn);

            if (targetCaravan != null)
            {
                if (pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(pawn);
                targetCaravan.AddPawn(pawn, false);
                return;
            }

            IntVec3 cell = FindSpawnCell(targetMap, anchorCell, pawn);
            GenSpawn.Spawn(pawn, cell, targetMap, Rot4.Random);
        }

        private static Faction ResolveFaction(string guid, string defName, bool wasPlayer)
        {
            if (wasPlayer) return Faction.OfPlayer;
            if (!string.IsNullOrEmpty(guid) && FactionGuidRegistry.TryGetFaction(guid, out Faction byGuid) && byGuid != null)
                return byGuid;
            if (!string.IsNullOrEmpty(defName))
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
                if (def != null) return Find.FactionManager.FirstFactionOfDef(def);
            }
            return null;
        }

        private static IntVec3 FindSpawnCell(Map map, IntVec3 anchor, Pawn pawn)
        {
            if (anchor.IsValid && anchor.InBounds(map) &&
                CellFinder.TryFindRandomSpawnCellForPawnNear(anchor, map, out IntVec3 cell, 10))
                return cell;
            if (CellFinder.TryFindRandomSpawnCellForPawnNear(map.Center, map, out cell, 10))
                return cell;
            if (CellFinder.TryFindRandomCellNear(map.Center, map, 30,
                    c => c.Standable(map) && !c.Fogged(map), out cell))
                return cell;
            return DropCellFinder.TradeDropSpot(map);
        }
    }
}
