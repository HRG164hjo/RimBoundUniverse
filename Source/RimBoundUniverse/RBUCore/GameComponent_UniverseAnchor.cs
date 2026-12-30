using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUFaction;
using RimBoundUniverse.RBUTravel;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    public sealed class GameComponent_UniverseAnchor : GameComponent
    {
        public static GameComponent_UniverseAnchor Current;
        public static string PendingNewPlanetId;
        public static string PendingNewSystemId;
        public static int PendingNewSystemX;
        public static int PendingNewSystemY;
        public static int PendingNewPlanetIndex;
        public static string PendingNewSeedText;
        public static string PendingNewMoonId;
        public static int PendingNewMoonIndex = -1;
        public static readonly List<string> PendingFactionDefNames = new List<string>();
        public static readonly List<string> PendingAbsentFactions = new List<string>();
        public string UniverseId;
        public string SystemId;
        public string ActivePlanetId;
        public string OwnerSaveId;
        public long UniverseRevision;
        public int SystemX;
        public int SystemY;
        public int ActivePlanetIndex;
        public string ActiveMoonId;
        public int ActiveMoonIndex = -1;
        private UniverseDocument universe;
        private SystemDocument system;
        private PlanetDocument planet;
        public GameComponent_UniverseAnchor(Game game)
        {
        }
        public UniverseDocument Universe => universe;
        public SystemDocument System => system;
        public PlanetDocument Planet => planet;
        public MoonDocument Moon => planet as MoonDocument;
        public override void ExposeData()
        {
            Scribe_Values.Look(ref UniverseId, "universeId");
            Scribe_Values.Look(ref SystemId, "systemId");
            Scribe_Values.Look(ref ActivePlanetId, "activePlanetId");
            Scribe_Values.Look(ref OwnerSaveId, "ownerSaveId");
            Scribe_Values.Look(ref UniverseRevision, "universeRevision");
            Scribe_Values.Look(ref SystemX, "systemX");
            Scribe_Values.Look(ref SystemY, "systemY");
            Scribe_Values.Look(ref ActivePlanetIndex, "activePlanetIndex");
            Scribe_Values.Look(ref ActiveMoonId, "activeMoonId");
            Scribe_Values.Look(ref ActiveMoonIndex, "activeMoonIndex", -1);
        }

        public override void StartedNewGame()
        {
            Current = this;
            WNACompat.EnsureInstalled();
            RBUGravEngineSet.ResetCache();
            MigrationManifest pending = TravelBridge.Pending;
            if (TravelBridge.Migrating && pending != null && !string.IsNullOrEmpty(pending.UniverseId))
            {
                UniverseId = pending.UniverseId;
                OwnerSaveId = pending.SourceSaveName;
                SystemId = !string.IsNullOrEmpty(PendingNewSystemId) ? PendingNewSystemId : pending.ToSystemId;
                bool toMoon = !string.IsNullOrEmpty(PendingNewMoonId) ||
                              (!string.IsNullOrEmpty(pending.ToPlanetId) &&
                               pending.ToPlanetId.StartsWith("M-", StringComparison.Ordinal));
                string targetId = toMoon
                    ? (!string.IsNullOrEmpty(PendingNewMoonId) ? PendingNewMoonId : pending.ToPlanetId)
                    : (!string.IsNullOrEmpty(PendingNewPlanetId) ? PendingNewPlanetId : pending.ToPlanetId);
                ActivePlanetId = targetId;
                ActiveMoonId = toMoon ? targetId : null;
                ActiveMoonIndex = toMoon
                    ? (TravelBridge.PendingMoonIndex >= 0 ? TravelBridge.PendingMoonIndex : pending.ToMoonIndex)
                    : -1;
                SystemX = TravelBridge.PendingSystemX;
                SystemY = TravelBridge.PendingSystemY;
                ActivePlanetIndex = TravelBridge.PendingPlanetIndex;
                UniverseRevision = 0L;

                universe = UniverseStore.LoadOrCreate(UniverseId, OwnerSaveId);
                system = UniverseStore.LoadOrCreateSystem(UniverseId, SystemId, SystemX, SystemY, 0);
                if (toMoon)
                {
                    MoonProfile moonProfile = TravelBridge.PendingMoonProfile;
                    if (moonProfile != null)
                    {
                        moonProfile.MoonId = targetId;
                        moonProfile.SystemId = SystemId;
                    }
                    planet = UniverseStore.LoadOrCreateMoon(
                        UniverseId, SystemId, targetId, ActiveMoonIndex, moonProfile);
                }
                else
                    planet = UniverseStore.LoadOrCreatePlanet(UniverseId, SystemId, ActivePlanetId, ActivePlanetIndex);
                if (!string.IsNullOrEmpty(TravelBridge.PendingSeedString) && planet != null &&
                    !string.Equals(planet.SeedString, TravelBridge.PendingSeedString, StringComparison.Ordinal))
                    planet.SeedString = TravelBridge.PendingSeedString;
                if (universe != null)
                {
                    universe.KnownSystems.Add(SystemId);
                    universe.VisitedPlanets.Add(ActivePlanetId);
                    universe.Revision = Math.Max(universe.Revision, UniverseRevision) + 1L;
                    UniverseRevision = universe.Revision;
                }
                if (planet != null)
                {
                    planet.Visited = true;
                    planet.LastVisitTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0L;
                }
                if (planet != null && PendingAbsentFactions.Count > 0)
                    planet.SetAbsentFactions(PendingAbsentFactions);
                PendingAbsentFactions.Clear();
                RBULog.Message("RBU new-" + (toMoon ? "moon" : "planet") + " generation adopted universe " +
                               UniverseId + " id " + ActivePlanetId + " index " + ActivePlanetIndex);
                LongEventHandler.ExecuteWhenFinished(UniverseTravelController.DiscardPlaceholderColonists);
                PendingNewPlanetId = null;
                PendingNewMoonId = null;
                PendingNewMoonIndex = -1;
                PendingNewSystemId = null;
            }
            else if (string.IsNullOrEmpty(UniverseId))
            {
                bool adopted = RBUUniverseSetupState.Completed && !string.IsNullOrEmpty(RBUUniverseSetupState.UniverseId);
                if (adopted)
                {
                    UniverseId = RBUUniverseSetupState.UniverseId;
                    RBULog.Message("New colony joined universe " + UniverseId + " selected in setup.");
                }
                else
                    UniverseId = UniverseIds.NewUniverseId(Guid.NewGuid().ToString("N"));
                RBUUniverseSetupState.Consume();
                OwnerSaveId = Guid.NewGuid().ToString("N");
                SystemX = PendingNewSystemX;
                SystemY = PendingNewSystemY;
                bool newMoon = !string.IsNullOrEmpty(PendingNewMoonId);
                ActivePlanetIndex = newMoon ? PendingNewMoonIndex : PendingNewPlanetIndex;
                ActiveMoonIndex = newMoon ? PendingNewMoonIndex : -1;
                SystemId = !string.IsNullOrEmpty(PendingNewSystemId)
                    ? PendingNewSystemId
                    : UniverseIds.SystemId(UniverseId, SystemX, SystemY);
                ActivePlanetId = newMoon
                    ? PendingNewMoonId
                    : (!string.IsNullOrEmpty(PendingNewPlanetId)
                        ? PendingNewPlanetId
                        : UniverseIds.PlanetId(SystemId, ActivePlanetIndex));
                ActiveMoonId = newMoon ? PendingNewMoonId : null;
                PendingNewSystemX = 0;
                PendingNewSystemY = 0;
                PendingNewPlanetIndex = 0;
                PendingNewMoonIndex = -1;
                PendingNewSystemId = null;
                PendingNewPlanetId = null;
                PendingNewMoonId = null;
                UniverseRevision = 0L;
                universe = UniverseStore.LoadOrCreate(UniverseId, OwnerSaveId);
                system = UniverseStore.LoadOrCreateSystem(UniverseId, SystemId, SystemX, SystemY, 1);
                if (newMoon)
                {
                    MoonProfile moonProfile = TravelBridge.PendingMoonProfile;
                    if (moonProfile != null)
                    {
                        moonProfile.MoonId = ActivePlanetId;
                        moonProfile.SystemId = SystemId;
                        moonProfile.SystemX = SystemX;
                        moonProfile.SystemY = SystemY;
                    }
                    planet = UniverseStore.LoadOrCreateMoon(
                        UniverseId, SystemId, ActivePlanetId, ActiveMoonIndex, moonProfile);
                }
                else
                    planet = UniverseStore.LoadOrCreatePlanet(UniverseId, SystemId, ActivePlanetId, ActivePlanetIndex);
                if (universe != null && system != null && planet != null)
                {
                    if (PendingAbsentFactions.Count > 0)
                        planet.SetAbsentFactions(PendingAbsentFactions);
                    PendingAbsentFactions.Clear();
                    universe.KnownSystems.Add(SystemId);
                    planet.Visited = true;
                    planet.LastVisitTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0L;
                    RBULog.Message(adopted ? "New colony adopted universe " + UniverseId : "New RBU universe created: " + UniverseId);
                }
                else
                    RBULog.Error("Failed to create RBU universe files. External database is unavailable.");
            }
            FactionGuidRegistry.Rebuild(universe);
            if (universe != null)
            {
                bool hadRecords = FactionUniverseRegistry.HasRecords(universe);
                if (!hadRecords)
                    FactionUniverseRegistry.CaptureIfEmpty(universe);
                else if (!FactionUniverseRegistry.AppliedFor(Verse.Current.Game))
                    FactionUniverseRegistry.Apply(universe);
                else
                    FactionUniverseRegistry.Capture(universe);
                if (planet != null) RelationSynchronizer.Apply(universe, planet);
                SaveExternal();
            }
            RBU_LayerAccessUtility.MirrorOrbitObjectsToAtmosphere();
            RBUVacuumState.RefreshForCurrentGame();
            if (Find.CurrentMap != null)
                RBUGravshipFacilityLinks.ScheduleEngineSetSync(Find.CurrentMap, "new-game");
            TryRestoreMigration();
            PlanetPawnPool.RefreshOptionalWorldModsAfterLoad();
            TrySaveAsDestination();
        }
        private void TrySaveAsDestination()
        {
            if (!TravelBridge.Migrating || TravelBridge.Pending == null) return;
            string targetPlanet = TravelBridge.Pending.ToPlanetId;
            GameComponent_UniverseAnchor self = this;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                try
                {
                    SaveExternal();
                    GameDataSaveLoader.SaveGame(UniverseTravelController.SaveNameForPlanet(targetPlanet));
                    FactionInstanceNameIndex.Invalidate();
                    TravelBridge.WriteMarker(self.UniverseId, targetPlanet, "destination-saved");
                    RBULog.Message("RBU saved new planet as " + UniverseTravelController.SaveNameForPlanet(targetPlanet));
                }
                catch (Exception ex)
                {
                    RBULog.Error("Could not save new planet destination: " + ex.Message);
                }
            });
        }

        public override void LoadedGame()
        {
            Current = this;
            WNACompat.EnsureInstalled();
            FactionInstanceNameIndex.Invalidate();
            RBUUI.RBUStarSystemView.ResetCaches();
            RBUGravEngineSet.ResetCache();
            RBUGravshipLaunchUtility.ResetStaticState();
            RBU_BiomePlanner.ClearCaches();
            TravelBridge.TryRecoverPending(UniverseId, ActivePlanetId);
            Map loadedMap = Find.CurrentMap;
            if (loadedMap != null)
            {
                try
                {
                    RBUGravshipFacilityLinks.RelinkAll(loadedMap, "load");
                    RBUGravEngineSet.SyncPrimaryReferences(loadedMap);
                    RBULog.Dev("[RBU] Facility links after load: " +
                               RBUGravshipFacilityLinks.Describe(loadedMap));
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not re-link grav engine facilities on load: " + ex.Message);
                }
            }
            SystemDocument currentSystem = UniverseStore.LoadSystem(UniverseId, SystemId);
            bool documentMatchesId = currentSystem != null &&
                string.Equals(UniverseIds.SystemId(UniverseId, currentSystem.X, currentSystem.Y),
                    SystemId, StringComparison.Ordinal);
            if (documentMatchesId && (SystemX != currentSystem.X || SystemY != currentSystem.Y))
            {
                RBULog.Message("[RBU] Repaired anchor coordinates " + SystemX + "," + SystemY +
                               " -> " + currentSystem.X + "," + currentSystem.Y + " for " + SystemId);
                SystemX = currentSystem.X;
                SystemY = currentSystem.Y;
            }
            MigrationManifest arriving = TravelBridge.Pending;
            if (TravelBridge.Migrating && !TravelBridge.PendingRecovered && arriving != null &&
                string.Equals(arriving.ToPlanetId, ActivePlanetId, StringComparison.Ordinal))
            {
                SystemX = TravelBridge.PendingSystemX;
                SystemY = TravelBridge.PendingSystemY;
                ActivePlanetIndex = TravelBridge.PendingPlanetIndex;
                if (arriving.ToMoonIndex >= 0 ||
                    arriving.ToPlanetId.StartsWith("M-", StringComparison.Ordinal))
                {
                    ActiveMoonId = ActivePlanetId;
                    ActiveMoonIndex = arriving.ToMoonIndex >= 0
                        ? arriving.ToMoonIndex
                        : TravelBridge.PendingMoonIndex;
                }
            }
            if (string.IsNullOrEmpty(UniverseId))
            {
                RBULog.Warning("Loaded save has no RBU anchor; creating a new universe entry.");
                StartedNewGame();
                return;
            }
            universe = UniverseStore.LoadOrCreate(UniverseId, OwnerSaveId);
            if (universe == null)
            {
                RBULog.Error("Could not load universe file for " + UniverseId);
                return;
            }
            if (!string.IsNullOrEmpty(OwnerSaveId) && !string.IsNullOrEmpty(universe.OwnerSaveId) &&
                !string.Equals(universe.OwnerSaveId, OwnerSaveId, StringComparison.Ordinal))
            {
                RBULog.Warning("Universe " + UniverseId + " is owned by save " + universe.OwnerSaveId +
                               " but was opened by " + OwnerSaveId + ". Relations will still be mirrored.");
            }
            if (universe.Revision != UniverseRevision)
            {
                RBULog.Warning("Universe revision mismatch: save=" + UniverseRevision + " file=" + universe.Revision +
                               ". Using external file as truth source.");
                UniverseRevision = universe.Revision;
            }
            if (!string.IsNullOrEmpty(SystemId))
            {
                system = UniverseStore.LoadOrCreateSystem(UniverseId, SystemId, SystemX, SystemY, 1);
            }
            if (!string.IsNullOrEmpty(ActivePlanetId))
            {
                if (!string.IsNullOrEmpty(ActiveMoonId) ||
                    ActivePlanetId.StartsWith("M-", StringComparison.Ordinal))
                {
                    if (string.IsNullOrEmpty(ActiveMoonId)) ActiveMoonId = ActivePlanetId;
                    planet = UniverseStore.LoadMoonIfExists(UniverseId, ActivePlanetId) ??
                             UniverseStore.LoadOrCreateMoon(UniverseId, SystemId, ActivePlanetId,
                                 ActiveMoonIndex, null);
                }
                else
                {
                    planet = UniverseStore.LoadOrCreatePlanet(UniverseId, SystemId, ActivePlanetId, ActivePlanetIndex);
                }
                universe.VisitedPlanets.Add(ActivePlanetId);
                if (planet != null)
                {
                    planet.Visited = true;
                    planet.LastVisitTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0L;
                }
            }
            FactionGuidRegistry.Rebuild(universe);
            FactionUniverseRegistry.CaptureIfEmpty(universe);
            RBUWorldLocks.EndForbiddenQuests();
            RelationSynchronizer.Apply(universe, planet);
            RBU_LayerAccessUtility.MirrorOrbitObjectsToAtmosphere();
            RBUVacuumState.RefreshForCurrentGame();
            TryRestoreMigration();
            PlanetPawnPool.RefreshOptionalWorldModsAfterLoad();
        }
        private void TryRestoreMigration()
        {
            if (!TravelBridge.Migrating || TravelBridge.Pending == null) return;
            GameComponent_UniverseAnchor self = this;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                UniverseTravelController.RestorePending(self);
            });
        }
        public void BeforeSave()
        {
            if (universe == null || planet == null)
            {
                RBULog.Warning("RBU anchor has no external documents during save; rebuilding from IDs.");
                universe = UniverseStore.LoadOrCreate(UniverseId, OwnerSaveId);
                system = string.IsNullOrEmpty(SystemId) ? null : UniverseStore.LoadOrCreateSystem(UniverseId, SystemId, SystemX, SystemY, 1);
                if (string.IsNullOrEmpty(ActivePlanetId)) planet = null;
                else if (!string.IsNullOrEmpty(ActiveMoonId) ||
                         ActivePlanetId.StartsWith("M-", StringComparison.Ordinal))
                {
                    planet = UniverseStore.LoadMoonIfExists(UniverseId, ActivePlanetId) ??
                             UniverseStore.LoadOrCreateMoon(UniverseId, SystemId, ActivePlanetId,
                                 ActiveMoonIndex, null);
                }
                else planet = UniverseStore.LoadOrCreatePlanet(UniverseId, SystemId, ActivePlanetId, ActivePlanetIndex);
            }
            if (universe == null || planet == null) return;

            RelationSynchronizer.Capture(universe, planet);
            FactionUniverseRegistry.Capture(universe);
            universe.VisitedPlanets.Add(ActivePlanetId);
            if (!string.IsNullOrEmpty(SystemId)) universe.KnownSystems.Add(SystemId);
            planet.Visited = true;
            if (Find.TickManager != null) planet.LastVisitTick = Find.TickManager.TicksGame;
            universe.Revision = Math.Max(universe.Revision, UniverseRevision) + 1L;
            UniverseRevision = universe.Revision;
            SaveExternal();
        }
        public bool SaveExternal()
        {
            bool ok = true;
            MoonDocument moon = planet as MoonDocument;
            if (moon != null && !UniverseStore.SaveMoon(UniverseId, moon)) ok = false;
            else if (planet != null && moon == null && !UniverseStore.SavePlanet(UniverseId, planet)) ok = false;
            if (system != null && !UniverseStore.SaveSystem(UniverseId, system)) ok = false;
            if (universe != null && !UniverseStore.SaveUniverse(UniverseId, universe)) ok = false;
            return ok;
        }
    }
}
