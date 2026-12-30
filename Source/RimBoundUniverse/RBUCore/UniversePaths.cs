using System;
using System.IO;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Physical layout of the RBU external database:
    ///
    ///   RimWorld by Ludeon Studios\RBU_Universes\&lt;universeId&gt;\
    ///       &lt;universeId&gt;.universe
    ///       &lt;systemId&gt;.system
    ///       &lt;planetId&gt;.world
    ///
    /// SaveDataFolderPath is used instead of a hardcoded user directory so the
    /// layout follows -savedatafolder and non-Windows installs.
    ///
    /// v3.5: renamed the folder from "Universes" to "RBU_Universes" so the
    /// database is unmistakable next to RimWorld's own Saves folder. Existing
    /// universes are copied forward non-destructively by MigrateLegacyUniverses;
    /// the old folder is kept as a backup and is never deleted.
    /// </summary>
    public static class UniversePaths
    {
        public const string FolderName = "RBU_Universes";
        public const string LegacyFolderName = "Universes";
        public const string UniverseExtension = ".universe";
        public const string SystemExtension = ".system";
        public const string PlanetExtension = ".world";
        public const string MoonExtension = ".moon";
        /// <summary>v7.7: per-universe faction identities (names, ideos, global leaders).</summary>
        public const string FactionFolderName = "Factions";
        public const string IdeoExtension = ".ideo";
        /// <summary>Sidecar files holding live pawn pools per source planet/moon.</summary>
        public const string PlanetStateFolderName = "PlanetState";
        public const string PawnPoolExtension = ".pool";

        public static string Root
        {
            get { return Path.Combine(GenFilePaths.SaveDataFolderPath, FolderName); }
        }

        public static string LegacyRoot
        {
            get { return Path.Combine(GenFilePaths.SaveDataFolderPath, LegacyFolderName); }
        }

        public static string UniverseDirectory(string universeId)
        {
            return Path.Combine(Root, universeId ?? "UNKNOWN");
        }

        public static string UniverseFile(string universeId)
        {
            return Path.Combine(UniverseDirectory(universeId), universeId + UniverseExtension);
        }

        public static string SystemFile(string universeId, string systemId)
        {
            return Path.Combine(UniverseDirectory(universeId), systemId + SystemExtension);
        }

        public static string PlanetFile(string universeId, string planetId)
        {
            return Path.Combine(UniverseDirectory(universeId), planetId + PlanetExtension);
        }

        /// <summary>v3.8: moons get their own file so a moon can never collide
        /// with a planet catalog entry that happens to share an id prefix.</summary>
        public static string MoonFile(string universeId, string moonId)
        {
            return Path.Combine(UniverseDirectory(universeId), moonId + MoonExtension);
        }

        /// <summary>v7.7: folder holding one .ideo per universe faction instance.</summary>
        public static string FactionDirectory(string universeId)
        {
            return Path.Combine(UniverseDirectory(universeId), FactionFolderName);
        }

        /// <summary>v7.7: absolute path of a faction's saved ideoligion.</summary>
        public static string FactionIdeoFile(string universeId, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            string safe = fileName;
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            if (!safe.EndsWith(IdeoExtension, StringComparison.OrdinalIgnoreCase))
                safe += IdeoExtension;
            return Path.Combine(FactionDirectory(universeId), safe);
        }

        public static bool EnsureFactionDirectory(string universeId)
        {
            if (!EnsureUniverseDirectory(universeId)) return false;
            string directory = FactionDirectory(universeId);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            return Directory.Exists(directory);
        }

        public static string PlanetStateDirectory(string universeId)
        {
            return Path.Combine(UniverseDirectory(universeId), PlanetStateFolderName);
        }

        public static string PawnPoolFile(string universeId, string planetId)
        {
            string safe = planetId ?? "UNKNOWN";
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            return Path.Combine(PlanetStateDirectory(universeId), safe + PawnPoolExtension);
        }

        public static string PawnPoolRelativePath(string planetId)
        {
            string safe = planetId ?? "UNKNOWN";
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            return PlanetStateFolderName + "/" + safe + PawnPoolExtension;
        }

        public static bool EnsurePlanetStateDirectory(string universeId)
        {
            if (!EnsureUniverseDirectory(universeId)) return false;
            string directory = PlanetStateDirectory(universeId);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            return Directory.Exists(directory);
        }

        public static bool EnsureUniverseDirectory(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return false;
            string directory = UniverseDirectory(universeId);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            return Directory.Exists(directory);
        }

        public static bool UniverseDirectoryExists(string universeId)
        {
            return !string.IsNullOrEmpty(universeId) &&
                   Directory.Exists(UniverseDirectory(universeId));
        }

        /// <summary>v7.48: recursive delete used when a same-seed universe is overwritten.</summary>
        public static bool DeleteUniverseDirectory(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return false;
            try
            {
                string root = Path.GetFullPath(Root);
                string directory = Path.GetFullPath(UniverseDirectory(universeId));
                string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                                    Path.DirectorySeparatorChar;
                if (!directory.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    RBULog.Warning("Refusing to delete universe directory outside RBU root: " + directory);
                    return false;
                }
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
                return !Directory.Exists(directory);
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not delete universe directory " + universeId + ": " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// One-time, non-destructive copy of universes stored under the old
        /// "Universes" folder into RBU_Universes. Files that already exist at
        /// the destination are never overwritten, and the legacy tree is left
        /// in place as a backup. Returns the number of universe directories
        /// copied (0 when nothing needed migrating).
        /// </summary>
        public static int MigrateLegacyUniverses()
        {
            int copied = 0;
            try
            {
                string legacy = LegacyRoot;
                string current = Root;
                if (!Directory.Exists(legacy) || string.Equals(legacy, current, StringComparison.OrdinalIgnoreCase)) return 0;

                foreach (string sourceDir in Directory.GetDirectories(legacy))
                {
                    string id = Path.GetFileName(sourceDir);
                    if (string.IsNullOrEmpty(id)) continue;
                    // Only directories that actually hold a universe document
                    // are part of the RBU database.
                    if (!File.Exists(Path.Combine(sourceDir, id + UniverseExtension))) continue;

                    string targetDir = Path.Combine(current, id);
                    foreach (string sourceFile in Directory.GetFiles(sourceDir))
                    {
                        string targetFile = Path.Combine(targetDir, Path.GetFileName(sourceFile));
                        if (File.Exists(targetFile)) continue;
                        if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
                        File.Copy(sourceFile, targetFile, false);
                    }
                    copied++;
                }
                if (copied > 0)
                {
                    RBULog.Message("Migrated " + copied + " universe(s) from " + legacy + " to " + current +
                                   " (legacy folder kept as backup).");
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not migrate legacy universes: " + ex.Message);
            }
            return copied;
        }
    }
}
