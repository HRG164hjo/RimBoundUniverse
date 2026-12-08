using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using RimBoundUniverse.RBUCore;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Pure-data bridge for a cross-planet transition. RimWorld's LoadGame disposes
    /// the whole Game and reloads the Play scene (GameDataSaveLoader.cs:153-166),
    /// so nothing in memory survives. The manifest is written to disk before the
    /// switch and read back after the destination game finishes loading.
    ///
    /// CRITICAL: cross-save identity cannot use Thing.loadID or GetUniqueLoadID()
    /// (Thing.cs:392-405, 798-801) — those are per-save counters. Only defName,
    /// stuff defName, stack counts and reconstructible pawn data are stored here.
    /// </summary>
    public sealed class MigratedThing
    {
        public string DefName;
        public string StuffDefName;
        public int StackCount = 1;
        public int HitPoints = -1;
        public string Quality;
        public int Rot;
        /// <summary>Offset from the primary engine for ship structures; 0 for cargo.</summary>
        public int OffsetX;
        public int OffsetZ;

        public XElement ToXml()
        {
            return new XElement("thing",
                new XAttribute("def", DefName ?? string.Empty),
                new XAttribute("stuff", StuffDefName ?? string.Empty),
                new XAttribute("stack", StackCount),
                new XAttribute("hp", HitPoints),
                new XAttribute("quality", Quality ?? string.Empty),
                new XAttribute("rot", Rot),
                new XAttribute("ox", OffsetX),
                new XAttribute("oz", OffsetZ));
        }

        public static MigratedThing FromXml(XElement e)
        {
            if (e == null) return null;
            MigratedThing t = new MigratedThing
            {
                DefName = (string)e.Attribute("def"),
                StuffDefName = (string)e.Attribute("stuff") ?? string.Empty,
                Quality = (string)e.Attribute("quality") ?? string.Empty
            };
            int i;
            if (int.TryParse((string)e.Attribute("stack"), out i)) t.StackCount = i;
            if (int.TryParse((string)e.Attribute("hp"), out i)) t.HitPoints = i;
            if (int.TryParse((string)e.Attribute("rot"), out i)) t.Rot = i;
            if (int.TryParse((string)e.Attribute("ox"), out i)) t.OffsetX = i;
            if (int.TryParse((string)e.Attribute("oz"), out i)) t.OffsetZ = i;
            return t;
        }
    }

    public sealed class MigratedSkill
    {
        public string DefName;
        public int Level;
        public string Passion;

        public XElement ToXml()
        {
            return new XElement("skill",
                new XAttribute("def", DefName ?? string.Empty),
                new XAttribute("level", Level),
                new XAttribute("passion", Passion ?? "None"));
        }

        public static MigratedSkill FromXml(XElement e)
        {
            if (e == null) return null;
            MigratedSkill s = new MigratedSkill
            {
                DefName = (string)e.Attribute("def"),
                Passion = (string)e.Attribute("passion") ?? "None"
            };
            int i;
            if (int.TryParse((string)e.Attribute("level"), out i)) s.Level = i;
            return s;
        }
    }

    public sealed class MigratedTrait
    {
        public string DefName;
        public int Degree;

        public XElement ToXml()
        {
            return new XElement("trait", new XAttribute("def", DefName ?? string.Empty), new XAttribute("degree", Degree));
        }

        public static MigratedTrait FromXml(XElement e)
        {
            if (e == null) return null;
            MigratedTrait t = new MigratedTrait { DefName = (string)e.Attribute("def") };
            int i;
            if (int.TryParse((string)e.Attribute("degree"), out i)) t.Degree = i;
            return t;
        }
    }

    public sealed class MigratedHediff
    {
        public string DefName;
        public float Severity;

        public XElement ToXml()
        {
            return new XElement("hediff",
                new XAttribute("def", DefName ?? string.Empty),
                new XAttribute("severity", Severity.ToString("0.###", CultureInfo.InvariantCulture)));
        }

        public static MigratedHediff FromXml(XElement e)
        {
            if (e == null) return null;
            MigratedHediff h = new MigratedHediff { DefName = (string)e.Attribute("def") };
            float f;
            if (float.TryParse((string)e.Attribute("severity"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) h.Severity = f;
            return h;
        }
    }

    public sealed class MigratedPawn
    {
        public string Guid;
        public string KindDefName;
        public string FactionGuid;
        public string FirstName;
        public string NickName;
        public string LastName;
        public string Gender;
        public float AgeBiologicalYears;
        public string XenotypeDefName;
        public readonly List<MigratedSkill> Skills = new List<MigratedSkill>();
        public readonly List<MigratedTrait> Traits = new List<MigratedTrait>();
        public readonly List<MigratedHediff> Hediffs = new List<MigratedHediff>();
        public readonly List<MigratedThing> Inventory = new List<MigratedThing>();

        public XElement ToXml()
        {
            XElement root = new XElement("pawn",
                new XAttribute("guid", Guid ?? string.Empty),
                new XAttribute("kind", KindDefName ?? string.Empty),
                new XAttribute("faction", FactionGuid ?? string.Empty),
                new XAttribute("first", FirstName ?? string.Empty),
                new XAttribute("nick", NickName ?? string.Empty),
                new XAttribute("last", LastName ?? string.Empty),
                new XAttribute("gender", Gender ?? string.Empty),
                new XAttribute("age", AgeBiologicalYears.ToString("0.##", CultureInfo.InvariantCulture)),
                new XAttribute("xenotype", XenotypeDefName ?? string.Empty));

            XElement skills = new XElement("skills");
            foreach (MigratedSkill s in Skills) skills.Add(s.ToXml());
            root.Add(skills);
            XElement traits = new XElement("traits");
            foreach (MigratedTrait t in Traits) traits.Add(t.ToXml());
            root.Add(traits);
            XElement hediffs = new XElement("hediffs");
            foreach (MigratedHediff h in Hediffs) hediffs.Add(h.ToXml());
            root.Add(hediffs);
            XElement inventory = new XElement("inventory");
            foreach (MigratedThing t in Inventory) inventory.Add(t.ToXml());
            root.Add(inventory);
            return root;
        }

        public static MigratedPawn FromXml(XElement e)
        {
            if (e == null) return null;
            MigratedPawn p = new MigratedPawn
            {
                Guid = (string)e.Attribute("guid"),
                KindDefName = (string)e.Attribute("kind"),
                FactionGuid = (string)e.Attribute("faction"),
                FirstName = (string)e.Attribute("first") ?? string.Empty,
                NickName = (string)e.Attribute("nick") ?? string.Empty,
                LastName = (string)e.Attribute("last") ?? string.Empty,
                Gender = (string)e.Attribute("gender") ?? string.Empty,
                XenotypeDefName = (string)e.Attribute("xenotype") ?? string.Empty
            };
            float f;
            if (float.TryParse((string)e.Attribute("age"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.AgeBiologicalYears = f;

            XElement skills = e.Element("skills");
            if (skills != null) foreach (XElement s in skills.Elements("skill")) p.Skills.Add(MigratedSkill.FromXml(s));
            XElement traits = e.Element("traits");
            if (traits != null) foreach (XElement t in traits.Elements("trait")) p.Traits.Add(MigratedTrait.FromXml(t));
            XElement hediffs = e.Element("hediffs");
            if (hediffs != null) foreach (XElement h in hediffs.Elements("hediff")) p.Hediffs.Add(MigratedHediff.FromXml(h));
            XElement inventory = e.Element("inventory");
            if (inventory != null) foreach (XElement t in inventory.Elements("thing")) p.Inventory.Add(MigratedThing.FromXml(t));
            return p;
        }
    }

    public sealed class MigrationManifest
    {
        /// <summary>
        /// v7.3: bumped whenever the manifest layout or field meaning changes.
        /// 1 = pre-schema files (no schema attribute). 2 = current (gravship
        /// snapshot + structures present, explicit schema).
        /// </summary>
        public const int CurrentSchemaVersion = 2;

        public int SchemaVersion = CurrentSchemaVersion;

        public string UniverseId;
        public string FromPlanetId;
        public string ToPlanetId;
        public string FromSystemId;
        public string ToSystemId;
        /// <summary>-1 means the source/destination is a planet, not a moon.</summary>
        public int FromMoonIndex = -1;
        public int ToMoonIndex = -1;
        public long CreatedTick;
        public string CreatedUtc;
        public string SourceSaveName;
        public string TargetSaveName;
        public readonly List<MigratedPawn> Pawns = new List<MigratedPawn>();
        public readonly List<MigratedThing> Items = new List<MigratedThing>();
        /// <summary>v7.0.10: structures inside the union of all engine substructures.</summary>
        public readonly List<MigratedThing> Structures = new List<MigratedThing>();
        /// <summary>v7.0: optional multi-engine drive array (old manifests stay valid).</summary>
        public RBUGravshipSnapshot Gravship;

        public XElement ToXml()
        {
            XElement root = new XElement("migration",
                new XAttribute("schema", SchemaVersion.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("universe", UniverseId ?? string.Empty),
                new XAttribute("fromPlanet", FromPlanetId ?? string.Empty),
                new XAttribute("toPlanet", ToPlanetId ?? string.Empty),
                new XAttribute("fromSystem", FromSystemId ?? string.Empty),
                new XAttribute("toSystem", ToSystemId ?? string.Empty),
                new XAttribute("fromMoon", FromMoonIndex.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("toMoon", ToMoonIndex.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("tick", CreatedTick.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("createdUtc", CreatedUtc ?? string.Empty),
                new XAttribute("sourceSave", SourceSaveName ?? string.Empty),
                new XAttribute("targetSave", TargetSaveName ?? string.Empty));

            XElement pawns = new XElement("pawns");
            foreach (MigratedPawn p in Pawns) pawns.Add(p.ToXml());
            root.Add(pawns);
            XElement items = new XElement("items");
            foreach (MigratedThing t in Items) items.Add(t.ToXml());
            root.Add(items);
            XElement structures = new XElement("structures");
            foreach (MigratedThing t in Structures) structures.Add(t.ToXml());
            root.Add(structures);
            if (Gravship != null) root.Add(Gravship.ToXml());
            return root;
        }

        public static MigrationManifest FromXml(XDocument document)
        {
            if (document == null || document.Root == null || document.Root.Name != "migration") return null;
            XElement root = document.Root;
            int schema = 1; // files written before v7.3 carry no schema attribute
            int parsedSchema;
            if (int.TryParse((string)root.Attribute("schema"), out parsedSchema)) schema = parsedSchema;
            if (schema > CurrentSchemaVersion)
            {
                RBULog.Error("RBU migration manifest schema " + schema + " is newer than this build (" +
                             CurrentSchemaVersion + "); refusing to apply it to avoid corrupting the save.");
                return null;
            }
            MigrationManifest m = new MigrationManifest
            {
                SchemaVersion = schema,
                UniverseId = (string)root.Attribute("universe"),
                FromPlanetId = (string)root.Attribute("fromPlanet"),
                ToPlanetId = (string)root.Attribute("toPlanet"),
                FromSystemId = (string)root.Attribute("fromSystem"),
                ToSystemId = (string)root.Attribute("toSystem"),
                CreatedUtc = (string)root.Attribute("createdUtc") ?? string.Empty,
                SourceSaveName = (string)root.Attribute("sourceSave") ?? string.Empty,
                TargetSaveName = (string)root.Attribute("targetSave") ?? string.Empty
            };
            int moon;
            if (int.TryParse((string)root.Attribute("fromMoon"), out moon)) m.FromMoonIndex = moon;
            if (int.TryParse((string)root.Attribute("toMoon"), out moon)) m.ToMoonIndex = moon;
            long l;
            if (long.TryParse((string)root.Attribute("tick"), out l)) m.CreatedTick = l;

            XElement pawns = root.Element("pawns");
            if (pawns != null) foreach (XElement p in pawns.Elements("pawn")) m.Pawns.Add(MigratedPawn.FromXml(p));
            XElement items = root.Element("items");
            if (items != null) foreach (XElement t in items.Elements("thing")) m.Items.Add(MigratedThing.FromXml(t));
            XElement structures = root.Element("structures");
            if (structures != null) foreach (XElement t in structures.Elements("thing")) m.Structures.Add(MigratedThing.FromXml(t));
            m.Gravship = RBUGravshipSnapshot.FromXml(root.Element("gravship"));
            return m;
        }
    }
}
