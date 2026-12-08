using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.15: per-frame driver for RBU's map-wide visuals.
    ///
    /// Map.FillComponents auto-instantiates every non-abstract MapComponent
    /// subclass with a (Map) constructor, so no Def or XML registration is
    /// needed. MapComponentUpdate runs once per frame outside the map render
    /// callback - exactly the cadence both the landing curtain and the charge
    /// disc need, because Graphics.DrawMesh queues a draw per call and the
    /// cutscene / engine draw methods that used to call it can run several
    /// times per frame (or not at all).
    ///
    /// Idle cost is two bool checks per frame.
    /// </summary>
    public sealed class MapComponent_RBULandingCurtain : MapComponent
    {
        public MapComponent_RBULandingCurtain(Map map) : base(map)
        {
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            RBULandingPresentation.DrawQueued();
        }

        /// <summary>
        /// v7.23: the charge ring is drawn in SCREEN space here. MapComponentOnGUI
        /// runs after the map has been rendered, so the indicator sits on top of
        /// terrain, roofs and the engine's own graphic and cannot be swallowed
        /// by the 3D draw order (which is what hid the earlier mesh versions).
        /// </summary>
        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();
            RBUChargeVisual.DrawAll(WorldComponent_RBUJumpChargeState.Instance);
        }
    }
}
