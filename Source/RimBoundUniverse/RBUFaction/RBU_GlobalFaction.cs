using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
    public class RBU_GlobalFaction : DefModExtension
    {
        public string reason;
    }
    public static class RBUGlobalFactions
    {
        private static readonly HashSet<string> BuiltIn = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "WNA_FactionWNA",
            "WNA_FactionPCC",
            "Mechanoid",
            "Insect",
            "Entities",
        };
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
        public static bool IsMarkedByExtension(FactionDef def)
        {
            if (def == null) return false;
            return def.GetModExtension<RBU_GlobalFaction>() != null;
        }
        public static IEnumerable<string> BuiltInNames()
        {
            return BuiltIn;
        }
    }
}
