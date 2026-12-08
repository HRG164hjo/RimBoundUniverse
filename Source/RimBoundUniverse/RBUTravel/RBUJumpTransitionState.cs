namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Cross-scene bridge for the star-map jump transition. Static because
    /// UniverseTravelController reloads the Play scene while the transition
    /// window is on screen; the window is re-added by a Root_Play.Start postfix.
    /// </summary>
    public static class RBUJumpTransitionState
    {
        public static bool Active;
        public static bool TransitionWindowShown;
        public static bool LandingPickerShown;

        /// <summary>
        /// v7.14: "this landing belongs to an RBU jump". Since v7.14 RBU KEEPS
        /// the full vanilla landing cutscene - the hull is handed to
        /// WorldComponent_GravshipController with its crew already inside, so
        /// Odyssey captures and flies in a manned ship exactly like an ordinary
        /// gravship landing. Only the two pieces that do not survive a Play
        /// scene reload are still suppressed: the captured terrain curtain
        /// texture (opaque black quad) and the one-second camera zoom-out that
        /// hid the main UI (the v7.12 black screen).
        /// Set by RBUGravshipArrival.LandAt, cleared by the LandingEnded postfix.
        /// </summary>
        public static bool SuppressLandingCutscene;

        public static int Mode;
        public static string FromSystemId;
        public static string ToSystemId;
        public static string FromPlanetId;
        public static string ToPlanetId;
        public static int FromSystemX;
        public static int FromSystemY;
        public static int SystemX;
        public static int SystemY;
        public static int PlanetIndex;
        public static int MoonIndex;

        public static bool HasPending => Active;

        public static void Begin(RBUGravshipLaunchState state, int fromX, int fromY, string fromPlanetId)
        {
            Active = true;
            TransitionWindowShown = false;
            LandingPickerShown = false;
            SuppressLandingCutscene = false;
            Mode = (int)state.Mode;
            FromSystemId = state.FromSystemId;
            ToSystemId = state.ToSystemId;
            FromPlanetId = fromPlanetId;
            ToPlanetId = state.ToPlanetId;
            FromSystemX = fromX;
            FromSystemY = fromY;
            SystemX = state.SystemX;
            SystemY = state.SystemY;
            PlanetIndex = state.PlanetIndex;
            MoonIndex = state.MoonIndex;
        }

        public static void End()
        {
            Active = false;
        }
    }
}
