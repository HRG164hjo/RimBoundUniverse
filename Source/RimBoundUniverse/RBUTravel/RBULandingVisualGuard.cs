using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.12 / v7.14: keeps the parts of Odyssey's landing framing that broke
    /// after an RBU jump out of the way, while leaving the cutscene itself on.
    ///
    /// Untouched (v7.14): the 1-second camera zoom-out to zoomRange.max, the
    /// 10-second manned fly-in capture, the terrain-curtain fade-out. Those are
    /// what makes a vanilla landing look like a landing.
    ///
    /// Neutralised: Find.ScreenshotModeHandler, which InitiateLanding turns on
    /// to hide the HUD (after a reload that is "black-ish screen, no UI"), and
    /// the terrain-curtain texture, which was captured in the discarded scene.
    /// This guard is active only between LandAt() and LandingEnded() and
    /// restores the camera config on every exit path.
    /// </summary>
    internal static class RBULandingVisualGuard
    {
        private static bool hasSavedValue;
        private static bool savedPanOnCutsceneStart;
        private static CameraMapConfig savedConfig;

        /// <summary>Called from InitiateLanding's prefix, i.e. before PanIf runs.</summary>
        internal static void Enter()
        {
            CameraMapConfig config = CurrentConfig();
            if (config == null) return;
            if (!hasSavedValue)
            {
                hasSavedValue = true;
                savedPanOnCutsceneStart = config.gravshipPanOnCutsceneStart;
                savedConfig = config;
            }
            // v7.14: the zoom-out is welcome again; only the settings that make
            // the camera hide the HUD are kept off.
            config.gravshipPanOnCutsceneStart = savedPanOnCutsceneStart;
        }

        /// <summary>Called every WorldComponentUpdate while the landing runs.</summary>
        internal static void Keep()
        {
            // CaptureWorldSkybox() may defer CaptureAndBeginCutscene() to a later
            // frame, so re-apply the flag until LandingEnded() restores it.
            if (!hasSavedValue) return;
            CameraMapConfig config = CurrentConfig();
            if (config != null) config.gravshipPanOnCutsceneStart = savedPanOnCutsceneStart;
        }

        internal static void Exit()
        {
            if (!hasSavedValue) return;
            if (savedConfig != null)
                savedConfig.gravshipPanOnCutsceneStart = savedPanOnCutsceneStart;
            CameraMapConfig current = CurrentConfig();
            if (current != null && current != savedConfig)
                current.gravshipPanOnCutsceneStart = savedPanOnCutsceneStart;
            hasSavedValue = false;
            savedConfig = null;
        }

        private static CameraMapConfig CurrentConfig()
        {
            CameraDriver driver = Find.CameraDriver;
            return driver == null ? null : driver.config;
        }
    }
}
