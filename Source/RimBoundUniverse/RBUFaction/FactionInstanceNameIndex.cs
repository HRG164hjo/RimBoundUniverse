using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using RimBoundUniverse.RBUCore;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
    /// <summary>
    /// v6.14: reads already-generated faction INSTANCE names from a universe's
    /// destination saves, so the setup page can show "海可诺特洛（外域文明）"
    /// instead of only the FactionDef label. The universe XML stores def names
    /// only; the real instance names live in RimWorld's .rws factionManager.
    /// Cached per universe to keep OnGUI cheap.
    /// </summary>
    public static class FactionInstanceNameIndex
    {
        private static string cachedUniverseId;
        private static int cachedSaveStamp = -1;
        private static readonly Dictionary<string, string> NamesByDef =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public static string NameFor(string universeId, string defName)
        {
            if (string.IsNullOrEmpty(defName)) return string.Empty;
            if (!string.Equals(cachedUniverseId, universeId, StringComparison.Ordinal) ||
                cachedSaveStamp != UniverseStore.SaveStamp)
                Rebuild(universeId);
            string value;
            return NamesByDef.TryGetValue(defName, out value) ? value : string.Empty;
        }

        public static void Invalidate()
        {
            cachedUniverseId = null;
            cachedSaveStamp = -1;
            NamesByDef.Clear();
        }

        private static void Rebuild(string universeId)
        {
            cachedUniverseId = universeId;
            cachedSaveStamp = UniverseStore.SaveStamp;
            NamesByDef.Clear();
            if (string.IsNullOrEmpty(universeId)) return;

            UniverseDocument doc = UniverseStore.LoadOrCreate(universeId, string.Empty);
            if (doc == null) return;

            // v7.7: the universe's faction registry is the primary source; the
            // save scan below only exists for universes captured before v7.7.
            for (int i = 0; i < doc.FactionRecords.Count; i++)
            {
                UniverseFactionRecord record = doc.FactionRecords[i];
                if (record == null || string.IsNullOrEmpty(record.DefName) || string.IsNullOrEmpty(record.Name)) continue;
                if (!NamesByDef.ContainsKey(record.DefName)) NamesByDef[record.DefName] = record.Name;
            }

            foreach (string planetId in doc.VisitedPlanets)
            {
                if (string.IsNullOrEmpty(planetId)) continue;
                string path = GenFilePaths.FilePathForSavedGame("RBU_" + planetId);
                if (!File.Exists(path)) continue;
                try
                {
                    XDocument save = XDocument.Load(path);
                    XElement manager = save.Descendants("factionManager").FirstOrDefault();
                    if (manager == null) continue;
                    XElement all = manager.Element("allFactions");
                    if (all == null) continue;
                    foreach (XElement li in all.Elements("li"))
                    {
                        string defName = (string)li.Element("def");
                        string name = (string)li.Element("name");
                        if (string.IsNullOrEmpty(defName) || string.IsNullOrEmpty(name)) continue;
                        if (!NamesByDef.ContainsKey(defName)) NamesByDef[defName] = name;
                    }
                }
                catch (Exception)
                {
                    // A save may be mid-write or from an older version; the
                    // label-only fallback is always safe.
                }
            }
        }
    }
}
