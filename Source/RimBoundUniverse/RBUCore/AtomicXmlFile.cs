using System;
using System.IO;
using System.Xml.Linq;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Single-file atomic writer with a .bak rollback copy.
    ///
    /// RimWorld's SafeSaver only protects one .rws file; RBU has to coordinate
    /// universe/system/planet files with the save without a shared transaction.
    /// Strategy (docs section 3.9): write external files first, keep the previous
    /// revision as .bak, and treat the native .rws as the final commit point.
    /// </summary>
    public static class AtomicXmlFile
    {
        public static string BackupSuffix => ".bak";

        public static bool Exists(string path)
        {
            return !string.IsNullOrEmpty(path) && File.Exists(path);
        }

        public static XDocument Read(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
                }
            }
            catch (Exception ex)
            {
                RBULog.Error("Failed to read " + path + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Atomically write a document. Returns true on success. On failure the previous
        /// version is restored from the .bak copy when one existed.
        /// </summary>
        public static bool Write(string path, XDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            return Write(path, document.Root);
        }

        public static bool Write(string path, XElement root)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
            if (root == null) throw new ArgumentNullException(nameof(root));
            XDocument document = new XDocument(root);

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = path + ".tmp";
            string backupPath = path + BackupSuffix;
            bool hadPrevious = File.Exists(path);
            bool backupCreated = false;

            try
            {
                // Write and flush to disk before touching the live file.
                using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    document.Save(stream, SaveOptions.None);
                    stream.Flush(flushToDisk: true);
                }

                if (hadPrevious)
                {
                    File.Copy(path, backupPath, overwrite: true);
                    backupCreated = true;
                    try
                    {
                        File.Replace(tempPath, path, null, ignoreMetadataErrors: true);
                    }
                    catch (IOException)
                    {
                        // Some virtualised/protected folders refuse ReplaceFile even though
                        // copy-overwrite is allowed. The .bak copy keeps rollback possible.
                        File.Copy(tempPath, path, overwrite: true);
                    }
                }
                else
                {
                    File.Move(tempPath, path);
                }

                return true;
            }
            catch (Exception ex)
            {
                RBULog.Error("Atomic write failed for " + path + ": " + ex.Message);
                TryRestore(path, backupPath, backupCreated, hadPrevious);
                return false;
            }
            finally
            {
                TryDelete(tempPath);
            }
        }

        /// <summary>Explicit rollback helper; returns true when a valid backup was restored.</summary>
        public static bool RestoreFromBackup(string path)
        {
            string backupPath = path + BackupSuffix;
            if (!File.Exists(backupPath)) return false;
            try
            {
                File.Copy(backupPath, path, overwrite: true);
                RBULog.Warning("Restored " + path + " from backup.");
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Error("Could not restore backup for " + path + ": " + ex.Message);
                return false;
            }
        }

        private static void TryRestore(string path, string backupPath, bool backupCreated, bool hadPrevious)
        {
            if (!hadPrevious) return;
            try
            {
                if (backupCreated && File.Exists(backupPath))
                {
                    if (!File.Exists(path)) File.Copy(backupPath, path, overwrite: false);
                }
            }
            catch (Exception ex)
            {
                RBULog.Error("Rollback failed for " + path + ": " + ex.Message);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not delete temp file " + path + ": " + ex.Message);
            }
        }
    }
}
