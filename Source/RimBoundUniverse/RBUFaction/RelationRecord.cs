using System;
using System.Xml.Linq;

namespace RimBoundUniverse.RBUFaction
{
    /// <summary>
    /// One external relation entry. "goodwill" is the base goodwill, not the
    /// final GoodwillWith value (which is capped by GoodwillSituationManager).
    /// </summary>
    public sealed class RelationRecord : IEquatable<RelationRecord>
    {
        public string A;
        public string B;
        public int Goodwill;
        public string Kind;

        public RelationRecord()
        {
        }

        public RelationRecord(string a, string b, int goodwill, string kind)
        {
            A = a;
            B = b;
            Goodwill = goodwill;
            Kind = kind;
        }

        public string Key
        {
            get
            {
                return string.CompareOrdinal(A, B) <= 0 ? A + "|" + B : B + "|" + A;
            }
        }

        public XElement ToXml()
        {
            return new XElement("relation",
                new XAttribute("a", A ?? string.Empty),
                new XAttribute("b", B ?? string.Empty),
                new XAttribute("goodwill", Goodwill),
                new XAttribute("kind", Kind ?? "Neutral"));
        }

        public static RelationRecord FromXml(XElement element)
        {
            if (element == null) return null;
            string a = (string)element.Attribute("a");
            string b = (string)element.Attribute("b");
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return null;
            int goodwill;
            if (!int.TryParse((string)element.Attribute("goodwill"), out goodwill)) goodwill = 0;
            string kind = (string)element.Attribute("kind");
            return new RelationRecord(a, b, goodwill, string.IsNullOrEmpty(kind) ? "Neutral" : kind);
        }

        public bool Equals(RelationRecord other)
        {
            if (other == null) return false;
            return string.Equals(Key, other.Key, StringComparison.Ordinal) &&
                   Goodwill == other.Goodwill &&
                   string.Equals(Kind, other.Kind, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as RelationRecord);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Key == null ? 0 : Key.GetHashCode();
                hash = hash * 397 ^ Goodwill;
                return hash * 397 ^ (Kind == null ? 0 : Kind.GetHashCode());
            }
        }
    }
}
