using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: the drill shaft that links a surface map with its cavern map.
    ///
    /// This is a vanilla <see cref="MapPortal"/>, so the "Enter" float menu, the
    /// walk-into-the-building job and the cross-map pawn transfer all come from
    /// the base class (FloatMenuOptionProvider_EnterMapPortal.cs,
    /// JobDriver_EnterPortal.cs). Only the two lookups are overridden:
    ///   * GetOtherMap() - the cavern side uses GetOrGenerateMapUtility so the
    ///     cavern map (and its MapParent world object) is created on first use;
    ///     the surface side must already exist, because the drill was built
    ///     inside it;
    ///   * GetDestinationLocation() - the counterpart shaft's cell, so the shaft
    ///     you come out of is the one that leads back.
    ///
    /// The underground is drill-only (v5.5): the cavern layer carries NO
    /// LayerConnection, so gravships cannot path there and transport pods are
    /// rejected by Patch_NoAerialEntry.
    /// </summary>
    public class Building_RBUCavernShaft : MapPortal
    {
        /// <summary>True when this shaft leads down to the caves, false when it
        /// leads back up to the surface.</summary>
        public bool leadsDown = true;

        private PlanetTile otherTile = PlanetTile.Invalid;

        public PlanetTile OtherTile => ResolveOtherTile();

        public override bool AutoDraftOnEnter => false;

        public void SetOtherTile(PlanetTile tile)
        {
            otherTile = tile;
        }

        public override Map GetOtherMap()
        {
            PlanetTile target = ResolveOtherTile();
            if (!target.Valid)
            {
                RBULog.Warning("RBU cavern shaft: no valid counterpart tile.");
                return null;
            }

            // v6.11: BOTH ends are permanent Camp maps. The custom RBU_CavernCamp
            // subclass of Camp never self-removes, so the two shafts keep
            // pointing at live maps even while nobody is inside.
            WorldObjectDef campDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail(RBU_CavernUtility.CampDefName);
            if (campDef == null)
            {
                RBULog.Warning("RBU cavern shaft: world object def " + RBU_CavernUtility.CampDefName + " missing.");
                return null;
            }

            Map map = Current.Game != null ? Current.Game.FindMap(target) : null;
            if (map == null)
            {
                map = GetOrGenerateMapUtility.GetOrGenerateMap(target, Find.World.info.initialMapSize, campDef);
                if (map == null)
                {
                    RBULog.Error("RBU cavern shaft: could not generate camp map at " + target + ".");
                    return null;
                }
            }
            // AbandonComp only appears for Faction.OfPlayer.
            if (map.Parent != null && map.Parent.Faction == null)
                map.Parent.SetFaction(Faction.OfPlayer);
            return map;
        }

        public override IntVec3 GetDestinationLocation()
        {
            Map other = GetOtherMap();
            if (other == null) return IntVec3.Invalid;
            Building_RBUCavernShaft pair = FindCounterpart(other);
            if (pair != null && pair.Spawned) return pair.Position;
            return other.Center;
        }

        public override void OnEntered(Pawn pawn)
        {
            // Deliberately not calling base: the vanilla implementation reports
            // through the exit portal and plays the portal sound, and this shaft
            // has no pocket-map exit reference.
            Notify_ThingAdded(pawn);
        }

        private PlanetTile ResolveOtherTile()
        {
            if (otherTile.Valid) return otherTile;
            if (!Spawned || Map == null) return PlanetTile.Invalid;
            otherTile = leadsDown
                ? RBU_CavernUtility.CavernTileFor(Map.Tile)
                : RBU_CavernUtility.SurfaceTileFor(Map.Tile);
            return otherTile;
        }

        private Building_RBUCavernShaft FindCounterpart(Map map)
        {
            List<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            foreach (Thing thing in buildings)
            {
                Building_RBUCavernShaft shaft = thing as Building_RBUCavernShaft;
                if (shaft != null && shaft.leadsDown != leadsDown) return shaft;
            }
            return null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref otherTile, "rbuOtherTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref leadsDown, "rbuLeadsDown", defaultValue: true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (!otherTile.Valid) otherTile = PlanetTile.Invalid;
            }
        }
    }
}
