using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Thin wrapper around RimWorld's keyed translation system. All RBU UI text
    /// lives in Languages/{English,ChineseSimplified}/Keyed/RBU_UI.xml.
    /// Keys are prefixed centrally so they never collide with vanilla or mods.
    /// </summary>
    public static class RBUText
    {
        public const string Prefix = "RBU_";

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            return Translator.Translate(Prefix + key);
        }

        /// <summary>
        /// v7.47: direct translation keys carry their own placeholders, so
        /// callers no longer stitch fragments together at display time.
        /// </summary>
        public static string T(string key, params object[] args)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            string translated = Translator.Translate(Prefix + key);
            if (args == null || args.Length == 0) return translated;
            NamedArgument[] named = new NamedArgument[args.Length];
            for (int i = 0; i < args.Length; i++)
                named[i] = new NamedArgument(args[i], null);
            return translated.Formatted(named).ToString();
        }

        /// <summary>
        /// v7.46: translate a key when it exists, otherwise fall back to the
        /// caller's already-human-readable text. Used for values that may be
        /// either a generated placeholder or a genuine localised label.
        /// </summary>
        public static string TOr(string key, string fallback)
        {
            if (string.IsNullOrEmpty(key)) return fallback ?? string.Empty;
            string translated = Translator.Translate(Prefix + key);
            // Translator returns the key itself when nothing matched.
            return translated == Prefix + key ? (fallback ?? string.Empty) : translated;
        }

        /// <summary>
        /// v7.46: <c>PlanetProfile.PlanetClass</c> is a PERSISTED save field that
        /// stores a raw English literal ("Terrestrial", "Habitable moon", ...).
        /// It predates the keyed table and must stay that way - rewriting it
        /// would silently change every existing save. Display code therefore
        /// goes through this map, which resolves the literal to a translated
        /// string and leaves anything it does not recognise untouched (a
        /// WorldType label is already localised, so it passes straight through).
        /// </summary>
        public static string PlanetClass(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return T("Create_UndefinedClass");
            string key = PlanetClassKey(raw);
            if (key == null) return raw;
            string translated = Translator.Translate(Prefix + key);
            return translated == Prefix + key ? raw : translated;
        }

        /// <summary>
        /// v7.46: literal -> keyed suffix. Keep in sync with the values written
        /// by StellarCatalog (ClassPool, the moon habitable/vacuum pair,
        /// MoonProfile/PlanetDocument defaults).
        /// </summary>
        private static string PlanetClassKey(string raw)
        {
            switch (raw)
            {
                case "Terrestrial": return "PlanetClass_Terrestrial";
                case "Arid": return "PlanetClass_Arid";
                case "Frozen": return "PlanetClass_Frozen";
                case "Jungle": return "PlanetClass_Jungle";
                case "Oceanic": return "PlanetClass_Oceanic";
                case "Barren": return "PlanetClass_Barren";
                case "Moon": return "PlanetClass_Moon";
                case "Habitable moon": return "PlanetClass_HabitableMoon";
                case "Vacuum moon": return "PlanetClass_VacuumMoon";
                default: return null;
            }
        }
    }
}
