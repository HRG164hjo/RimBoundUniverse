using System;
using System.IO;
using System.Xml.Linq;
using RimBoundUniverse.RBUCore;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Cross-scene bridge. C# static fields survive UnityEngine's SceneManager.LoadScene
    /// (RimWorld itself relies on this: LongEventHandler.toExecuteWhenFinished is static
    /// and survives GameDataSaveLoader.LoadGame's Play-scene reload).
    ///
    /// RULE: only POCO strings / defNames cross here. Never hold a live Pawn, Map,
    /// World or Faction — the old Game is disposed during the switch.
    ///
    /// The disk marker is the authoritative recovery record: if the process dies
    /// mid-switch, the next game start can detect and clean up a half-finished trip.
    /// </summary>
    public static class TravelBridge
    {
        private const string MigrationFolder = "migration";
        private const string ActiveMarker = "active.marker";

        public static MigrationManifest Pending;
        public static bool Migrating;
        public static string PendingSeedString;
        public static int PendingCoverageMode;
        public static int PendingSystemX;
        public static int PendingSystemY;
        public static int PendingPlanetIndex;
        public static int PendingMoonIndex = -1;
        public static string PendingMoonId;
        /// <summary>POCO profile; survives the Play-scene reload and is written to .moon once.</summary>
        public static MoonProfile PendingMoonProfile;

        public static string MigrationDirectory(string universeId)
        {
            return Path.Combine(UniversePaths.UniverseDirectory(universeId), MigrationFolder);
        }

        public static string ManifestPath(string universeId, string fromPlanetId, string toPlanetId)
        {
            return Path.Combine(MigrationDirectory(universeId), fromPlanetId + "-to-" + toPlanetId + ".migration");
        }

        public static string MarkerPath(string universeId)
        {
            return Path.Combine(MigrationDirectory(universeId), ActiveMarker);
        }

        public static bool WriteManifest(MigrationManifest manifest)
        {
            if (manifest == null || string.IsNullOrEmpty(manifest.UniverseId)) return false;
            UniversePaths.EnsureUniverseDirectory(manifest.UniverseId);
            Directory.CreateDirectory(MigrationDirectory(manifest.UniverseId));
            string path = ManifestPath(manifest.UniverseId, manifest.FromPlanetId, manifest.ToPlanetId);
            return AtomicXmlFile.Write(path, manifest.ToXml());
        }

        public static MigrationManifest ReadManifest(string universeId, string fromPlanetId, string toPlanetId)
        {
            XDocument doc = AtomicXmlFile.Read(ManifestPath(universeId, fromPlanetId, toPlanetId));
            return MigrationManifest.FromXml(doc);
        }

        /// <summary>Write the recovery marker. Value is the target planet id.</summary>
        public static void WriteMarker(string universeId, string toPlanetId, string stage)
        {
            if (string.IsNullOrEmpty(universeId)) return;
            Directory.CreateDirectory(MigrationDirectory(universeId));
            string text = string.Join("|", new[] { toPlanetId ?? string.Empty, stage ?? string.Empty, DateTime.UtcNow.ToString("o") });
            try
            {
                File.WriteAllText(MarkerPath(universeId), text);
            }
            catch (Exception ex)
            {
                RBULog.Error("Could not write travel marker: " + ex.Message);
            }
        }

        /// <summary>Read the recovery marker; returns null when none exists.</summary>
        public static string[] ReadMarker(string universeId)
        {
            string path = MarkerPath(universeId);
            if (!File.Exists(path)) return null;
            try
            {
                string text = File.ReadAllText(path);
                return string.IsNullOrEmpty(text) ? null : text.Split('|');
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not read travel marker: " + ex.Message);
                return null;
            }
        }

        public static void ClearMarker(string universeId)
        {
            string path = MarkerPath(universeId);
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
        }

        /// <summary>Reset all in-memory bridge state. Call at the start of every trip.</summary>
        public static void Reset()
        {
            Pending = null;
            Migrating = false;
            PendingSeedString = null;
            PendingCoverageMode = 0;
            PendingSystemX = 0;
            PendingSystemY = 0;
            PendingPlanetIndex = 0;
            PendingMoonIndex = -1;
            PendingMoonId = null;
            PendingMoonProfile = null;
        }
    }
}
