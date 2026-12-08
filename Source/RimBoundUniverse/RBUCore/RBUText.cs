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
    }
}
