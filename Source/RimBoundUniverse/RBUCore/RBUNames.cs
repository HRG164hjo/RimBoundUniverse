using System;
using System.Text;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Deterministic display names for star systems and their bodies.
    ///
    /// Rule requested by the user:
    /// - system  : random but stable name derived from the system seed
    /// - planet  : &lt;system&gt;-&lt;ROMAN Index&gt;
    /// - moon    : &lt;system&gt;-&lt;ROMAN Index&gt;-&lt;lowercase letter&gt;
    ///
    /// Index uses the catalog's zero-based planet index plus one, so the first
    /// planet of a system is I. A moon letter starts at a.
    /// </summary>
    public static class RBUNames
    {
        private static readonly string[] Head =
        {
            "Ael", "Bri", "Cor", "Dra", "Ery", "Fen", "Gal", "Har", "Ith", "Jor",
            "Kael", "Lyr", "Mor", "Nyx", "Ory", "Pyra", "Quen", "Rho", "Syl", "Tor",
            "Umb", "Vael", "Wyn", "Xan", "Yr", "Zeph"
        };

        private static readonly string[] Tail =
        {
            "ara", "oris", "eus", "ian", "essa", "bul", "ion", "yra", "ixa", "ara",
            "ene", "oth", "ulis", "aan", "yra", "ora", "eth", "yss", "ium", "ael",
            "oth", "iris", "ara", "eon", "yss", "ora"
        };

        private static readonly string[] Suffix =
        {
            string.Empty, string.Empty, " Prime", " Minor", " Major", " Secundus"
        };

        public static string SystemName(string systemId)
        {
            ulong seed = UniverseIds.Hash64("RBU:NAME:SYSTEM:" + (systemId ?? string.Empty));
            string head = Head[(int)(seed % (ulong)Head.Length)];
            string tail = Tail[(int)((seed >> 8) % (ulong)Tail.Length)];
            string suffix = Suffix[(int)((seed >> 16) % (ulong)Suffix.Length)];
            return head + tail + suffix;
        }

        public static string PlanetName(string systemName, int planetIndex)
        {
            return (systemName ?? "System") + "-" + ToRoman(planetIndex + 1);
        }

        public static string MoonName(string systemName, int planetIndex, int moonIndex)
        {
            string planet = PlanetName(systemName, planetIndex);
            char letter = (char)('a' + Math.Max(0, Math.Min(25, moonIndex)));
            return planet + "-" + letter;
        }

        /// <summary>Roman numeral for positive integers; falls back to decimal above 3999.</summary>
        public static string ToRoman(int value)
        {
            if (value <= 0) return "0";
            if (value > 3999) return value.ToString(System.Globalization.CultureInfo.InvariantCulture);

            StringBuilder sb = new StringBuilder();
            int remaining = value;
            Append(ref remaining, sb, 1000, "M");
            Append(ref remaining, sb, 900, "CM");
            Append(ref remaining, sb, 500, "D");
            Append(ref remaining, sb, 400, "CD");
            Append(ref remaining, sb, 100, "C");
            Append(ref remaining, sb, 90, "XC");
            Append(ref remaining, sb, 50, "L");
            Append(ref remaining, sb, 40, "XL");
            Append(ref remaining, sb, 10, "X");
            Append(ref remaining, sb, 9, "IX");
            Append(ref remaining, sb, 5, "V");
            Append(ref remaining, sb, 4, "IV");
            Append(ref remaining, sb, 1, "I");
            return sb.ToString();
        }

        private static void Append(ref int remaining, StringBuilder sb, int unit, string numeral)
        {
            int count = remaining / unit;
            for (int i = 0; i < count; i++) sb.Append(numeral);
            remaining -= count * unit;
        }
    }
}
