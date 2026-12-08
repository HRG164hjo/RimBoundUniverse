using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// POCO description of the multi-engine drive array carried across a jump.
    /// Only defNames, numeric state and offsets cross the scene reload - never
    /// live Thing/Map/World references (see TravelBridge).
    /// </summary>
    public sealed class RBUGravshipEngineRecord
    {
        public string DefName;
        public string ThingId;
        public string Name;
        public int OffsetX;
        public int OffsetZ;
        public int Rotation;

        public XElement ToXml()
        {
            return new XElement("engine",
                new XAttribute("def", DefName ?? string.Empty),
                new XAttribute("thingId", ThingId ?? string.Empty),
                new XAttribute("name", Name ?? string.Empty),
                new XAttribute("dx", OffsetX),
                new XAttribute("dz", OffsetZ),
                new XAttribute("rot", Rotation));
        }

        public static RBUGravshipEngineRecord FromXml(XElement element)
        {
            if (element == null) return null;
            RBUGravshipEngineRecord record = new RBUGravshipEngineRecord
            {
                DefName = (string)element.Attribute("def"),
                ThingId = (string)element.Attribute("thingId") ?? string.Empty,
                Name = (string)element.Attribute("name") ?? string.Empty
            };
            int value;
            if (int.TryParse((string)element.Attribute("dx"), out value)) record.OffsetX = value;
            if (int.TryParse((string)element.Attribute("dz"), out value)) record.OffsetZ = value;
            if (int.TryParse((string)element.Attribute("rot"), out value)) record.Rotation = value;
            return record;
        }
    }

    public sealed class RBUGravshipSnapshot
    {
        /// <summary>v7.3: layout version for the drive-array payload.</summary>
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;

        public readonly List<RBUGravshipEngineRecord> Engines = new List<RBUGravshipEngineRecord>();
        public string PrimaryDefName;
        public int ShipCells;
        public float LaunchQuality = 1f;
        public bool DoNegativeOutcome;
        public int CooldownDays;

        public XElement ToXml()
        {
            XElement root = new XElement("gravship",
                new XAttribute("schema", SchemaVersion.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("primary", PrimaryDefName ?? string.Empty),
                new XAttribute("cells", ShipCells),
                new XAttribute("quality", LaunchQuality.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("negative", DoNegativeOutcome ? "true" : "false"),
                new XAttribute("cooldownDays", CooldownDays));
            foreach (RBUGravshipEngineRecord engine in Engines) root.Add(engine.ToXml());
            return root;
        }

        public static RBUGravshipSnapshot FromXml(XElement element)
        {
            if (element == null) return null;
            int schema = 0;
            int parsedSchema;
            if (int.TryParse((string)element.Attribute("schema"), out parsedSchema)) schema = parsedSchema;
            if (schema > CurrentSchemaVersion)
            {
                RBULog.Error("RBU gravship snapshot schema " + schema + " is newer than this build (" +
                             CurrentSchemaVersion + "); skipping drive-array restore.");
                return null;
            }
            RBUGravshipSnapshot snapshot = new RBUGravshipSnapshot
            {
                SchemaVersion = schema,
                PrimaryDefName = (string)element.Attribute("primary") ?? string.Empty,
                DoNegativeOutcome = string.Equals((string)element.Attribute("negative"), "true", StringComparison.Ordinal)
            };
            int integer;
            if (int.TryParse((string)element.Attribute("cells"), out integer)) snapshot.ShipCells = integer;
            if (int.TryParse((string)element.Attribute("cooldownDays"), out integer)) snapshot.CooldownDays = integer;
            float quality;
            if (float.TryParse((string)element.Attribute("quality"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out quality)) snapshot.LaunchQuality = quality;
            foreach (XElement child in element.Elements("engine"))
            {
                RBUGravshipEngineRecord record = RBUGravshipEngineRecord.FromXml(child);
                if (record != null) snapshot.Engines.Add(record);
            }
            return snapshot;
        }

        public static RBUGravshipSnapshot Capture(Building_GravEngine primary,
            List<Building_GravEngine> engines, int cooldownDays)
        {
            RBUGravshipSnapshot snapshot = new RBUGravshipSnapshot
            {
                PrimaryDefName = primary == null ? string.Empty : primary.def.defName,
                ShipCells = RBUGravEngineSet.ShipCellCount(engines),
                CooldownDays = cooldownDays,
                LaunchQuality = primary != null && primary.launchInfo != null
                    ? primary.launchInfo.quality : 1f,
                DoNegativeOutcome = primary != null && primary.launchInfo != null &&
                                    primary.launchInfo.doNegativeOutcome
            };
            if (engines == null || primary == null) return snapshot;
            IntVec3 origin = primary.Position;
            foreach (Building_GravEngine engine in engines)
            {
                snapshot.Engines.Add(new RBUGravshipEngineRecord
                {
                    DefName = engine.def.defName,
                    ThingId = engine.ThingID,
                    Name = engine.nameHidden ? string.Empty : engine.RenamableLabel,
                    OffsetX = engine.Position.x - origin.x,
                    OffsetZ = engine.Position.z - origin.z,
                    Rotation = engine.Rotation.AsInt
                });
            }
            return snapshot;
        }

        public static IntVec3 Restore(RBUGravshipSnapshot snapshot, Map map)
        {
            if (snapshot == null || map == null || snapshot.Engines.Count == 0) return IntVec3.Invalid;
            IntVec3 spot;
            if (!DropCellFinder.FindSafeLandingSpot(out spot, Faction.OfPlayer, map))
                spot = new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);

            List<Building_GravEngine> restored = new List<Building_GravEngine>();
            foreach (RBUGravshipEngineRecord record in snapshot.Engines)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(record.DefName);
                if (def == null) continue;
                Thing thing = ThingMaker.MakeThing(def);
                if (thing == null) continue;
                thing.SetFactionDirect(Faction.OfPlayer);
                Building_GravEngine engine = thing as Building_GravEngine;
                if (engine == null) continue;
                if (!string.IsNullOrEmpty(record.Name))
                {
                    engine.RenamableLabel = record.Name;
                }
                IntVec3 cell = spot + new IntVec3(record.OffsetX, 0, record.OffsetZ);
                if (!cell.InBounds(map)) cell = spot;
                GenSpawn.Spawn(engine, cell, map, new Rot4(record.Rotation));
                restored.Add(engine);
            }
            RBUGravEngineSet.SetBaseCooldown(restored, snapshot.CooldownDays);
            RBULog.Message("[RBU] Restored " + restored.Count + " grav engine(s) on arrival.");
            return spot;
        }
    }
}
