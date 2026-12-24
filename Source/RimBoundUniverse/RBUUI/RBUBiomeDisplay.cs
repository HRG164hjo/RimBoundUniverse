using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    /// <summary>
    /// v7.47: PlanetProfile stores raw biome defNames ("RBU_ToxicOcean 30%")
    /// for generation and existing saves; the UI resolves them to localized
    /// BiomeDef labels at display time.
    /// </summary>
    internal static class RBUBiomeDisplay
    {
        public static string Label(string biomeDefName)
        {
            if (string.IsNullOrEmpty(biomeDefName)) return string.Empty;
            BiomeDef def = DefDatabase<BiomeDef>.GetNamedSilentFail(biomeDefName);
            return def != null && !string.IsNullOrEmpty(def.label) ? def.LabelCap : biomeDefName;
        }

        public static string PreferenceOrDistribution(string preference, string distribution)
        {
            if (string.IsNullOrEmpty(distribution)) return Label(preference);
            List<string> parts = new List<string>();
            string[] entries = distribution.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i].Trim();
                if (entry.Length == 0) continue;
                if (entry.EndsWith("%", StringComparison.Ordinal))
                {
                    int split = entry.LastIndexOf(' ');
                    if (split > 0)
                    {
                        string name = entry.Substring(0, split).Trim();
                        string percent = entry.Substring(split + 1).Trim();
                        parts.Add(Label(name) + " " + percent);
                        continue;
                    }
                }
                parts.Add(Label(entry));
            }
            return parts.Count > 0 ? string.Join(", ", parts) : Label(preference);
        }
    }
}
