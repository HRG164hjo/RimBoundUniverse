using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: the cavern layer itself. Same tile type as the surface (so the whole
    /// world-map interaction set works), but it is unreachable by layer travel:
    /// <see cref="PlanetLayer.CanReachLayer"/> is false, which PlanetLayer.TryGetPath
    /// checks before walking an edge (PlanetLayer.cs:1141), so gravships have no
    /// route in or out. Drilling bypasses layer travel entirely by loading the
    /// destination map directly.
    /// </summary>
    public class RBU_CavernLayer : SurfaceLayer
    {
        /// <summary>
        /// Required by Scribe: WorldGrid stores layers via LookMode.Deep and
        /// reconstructs them with a parameterless ctor before ExposeData fills
        /// the fields. Without it, loading any save containing the cavern
        /// layer throws MissingMethodException and corrupts the layer table.
        /// </summary>
        public RBU_CavernLayer()
        {
        }

        public RBU_CavernLayer(int layerId, PlanetLayerDef def, float radius, Vector3 origin,
            Vector3 viewCenter, float viewAngle, int subdivisions, float extraCameraAltitude,
            float backgroundWorldCameraOffset, float backgroundWorldCameraParallaxDistancePer100Cells)
            : base(layerId, def, radius, origin, viewCenter, viewAngle, subdivisions, extraCameraAltitude,
                backgroundWorldCameraOffset, backgroundWorldCameraParallaxDistancePer100Cells)
        {
        }

        public override bool CanReachLayer => false;

        public override AcceptanceReport CanSelectLayer()
        {
            return true;
        }
    }
}
