using System;
using System.IO;
using System.Xml.Linq;

namespace RimBoundUniverse.RBUCore
{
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
                Directory.CreateDirectory(directory);
            string tempPath = path + ".tmp";
            string backupPath = path + BackupSuffix;
            bool hadPrevious = File.Exists(path);
            bool backupCreated = false;

            try
            {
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
                        File.Copy(tempPath, path, overwrite: true);
                    }
                }
                else
                    File.Move(tempPath, path);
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
                    if (!File.Exists(path)) File.Copy(backupPath, path, overwrite: false);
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
