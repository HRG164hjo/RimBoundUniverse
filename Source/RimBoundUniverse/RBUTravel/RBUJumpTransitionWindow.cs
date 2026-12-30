using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUUI;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Full-screen pure star-map jump transition. Only shown when
    /// Prefs.GravshipCutscenes is enabled. Click or Esc skips it.
    ///
    /// v7.26: the duration is no longer a fixed 10 seconds. It scales with the
    /// distance actually travelled, so a hop to the next system looks quick and
    /// a cross-universe jump takes noticeably longer:
    ///
    ///   system grid distance between FromSystemX/Y and SystemX/Y, divided by
    ///   the universe coordinate limit -> 0..1 -> lerped between
    ///   <see cref="MinSeconds"/> and <see cref="MaxSeconds"/>.
    ///
    /// Both bounds are clamped so a neighbouring system never flashes past and
    /// a huge jump never becomes an interminable wait. The interstellar leg
    /// keeps its fixed 6-second star-to-star phase; the in-system leg reuses the
    /// remaining time.
    /// </summary>
    public sealed class RBUJumpTransitionWindow : Window
    {
        private static readonly Color RouteColor = new Color(0f, 190f / 255f, 214f / 255f);

        /// <summary>Shortest total transition (adjacent system).</summary>
        private const float MinSeconds = 3.5f;
        /// <summary>Longest total transition (opposite ends of the universe).</summary>
        private const float MaxSeconds = 10f;
        /// <summary>Star-to-star phase for an interstellar jump.</summary>
        private const float UniverseLegSeconds = 6f;
        /// <summary>In-system leg never gets shorter than this, however short the total.</summary>
        private const float MinSystemLegSeconds = 1.6f;
        /// <summary>Universe coordinate limit used by the RBU universe schema.</summary>
        private const float CoordinateLimit = 65535f;

        private Texture2D shipIcon;
        private float elapsed;
        private float totalSeconds;
        private bool finished;
        private bool travelStarted;

        public override Vector2 InitialSize => new Vector2(UI.screenWidth, UI.screenHeight);
        protected override float Margin => 0f;

        public RBUJumpTransitionWindow()
        {
            forcePause = false;
            absorbInputAroundWindow = true;
            layer = WindowLayer.Super;
            totalSeconds = ComputeTotalSeconds();
            shipIcon = ContentFinder<Texture2D>.Get("ui/ship", false) ??
                       ContentFinder<Texture2D>.Get("ui/HeroArt/ExpansionIcon_Odyssey", false);
        }

        /// <summary>
        /// v7.26: duration proportional to the distance between the two systems
        /// on the universe grid, clamped into [MinSeconds, MaxSeconds].
        /// </summary>
        private static float ComputeTotalSeconds()
        {
            float dx = RBUJumpTransitionState.SystemX - RBUJumpTransitionState.FromSystemX;
            float dy = RBUJumpTransitionState.SystemY - RBUJumpTransitionState.FromSystemY;
            float cells = Mathf.Sqrt(dx * dx + dy * dy);
            // Normalise against the universe coordinate limit so the result does
            // not depend on world size or star density.
            float t = Mathf.Clamp01(cells / CoordinateLimit);
            // sqrt curve: short hops stay short, long jumps still get the full span.
            t = Mathf.Sqrt(t);
            return Mathf.Clamp(Mathf.Lerp(MinSeconds, MaxSeconds, t), MinSeconds, MaxSeconds);
        }

        /// <summary>Seconds spent on the star-to-star phase (0 for in-system).</summary>
        private float UniverseLeg
        {
            get
            {
                if (RBUJumpTransitionState.Mode != (int)RBUJumpMode.Interstellar) return 0f;
                // Never consume more than ~70% of the total, so the in-system
                // leg always has room to play.
                return Mathf.Min(UniverseLegSeconds, totalSeconds * 0.7f);
            }
        }

        private float SystemLegSeconds
        {
            get { return Mathf.Max(MinSystemLegSeconds, totalSeconds - UniverseLeg); }
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (finished) return;
            elapsed += Time.deltaTime;
            if (elapsed >= totalSeconds) Finish();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                Event.current.Use();
                Finish();
                return;
            }

            Widgets.DrawBoxSolid(inRect, RBUTheme.SpaceBottom);
            bool interstellar = RBUJumpTransitionState.Mode == (int)RBUJumpMode.Interstellar;
            float t = Mathf.Clamp01(elapsed / totalSeconds);

            if (interstellar && elapsed < UniverseLeg)
            {
                DrawUniverseLeg(inRect, elapsed / UniverseLeg);
            }
            else
            {
                float legT = interstellar
                    ? Mathf.Clamp01((elapsed - UniverseLeg) / SystemLegSeconds)
                    : t;
                DrawSystemLeg(inRect, legT, interstellar);
            }

            RBUTheme.DrawLabelShadow(new Rect(0f, inRect.height - 38f, inRect.width, 24f),
                RBUText.T("Transition_SkipHint"), RBUTheme.TextSecondary, GameFont.Small,
                TextAnchor.LowerCenter);

            if (Widgets.ButtonInvisible(inRect)) Finish();
        }

        private void DrawUniverseLeg(Rect rect, float t)
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null) return;
            int mapScale = UniverseSettings.MapScaleAt(anchor.Universe.MapScale);
            RBUStarSystemView.DrawUniverse(rect, anchor.UniverseId,
                RBUJumpTransitionState.FromSystemX, RBUJumpTransitionState.FromSystemY,
                Vector2.zero, null, RBUJumpTransitionState.SystemX, RBUJumpTransitionState.SystemY,
                anchor.Universe.CoordinateLimit, anchor.Universe.StarDensity, mapScale, true, false,
                showCurrentSystemMarker: false);

            Vector2 start = RBUStarSystemView.UniverseStarPosition(rect, anchor.UniverseId,
                RBUJumpTransitionState.FromSystemX, RBUJumpTransitionState.FromSystemY,
                RBUJumpTransitionState.FromSystemX, RBUJumpTransitionState.FromSystemY,
                anchor.Universe.CoordinateLimit, anchor.Universe.StarDensity, mapScale);
            Vector2 end = RBUStarSystemView.UniverseStarPosition(rect, anchor.UniverseId,
                RBUJumpTransitionState.SystemX, RBUJumpTransitionState.SystemY,
                RBUJumpTransitionState.FromSystemX, RBUJumpTransitionState.FromSystemY,
                anchor.Universe.CoordinateLimit, anchor.Universe.StarDensity, mapScale);
            DrawRoute(rect, start, end, t, RBUText.T("Transition_InterstellarUniverse"));
        }

        private void DrawSystemLeg(Rect rect, float t, bool interstellar)
        {
            string systemId = interstellar ? RBUJumpTransitionState.ToSystemId : RBUJumpTransitionState.FromSystemId;
            List<PlanetProfile> planets = new List<PlanetProfile>();
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            int count = Mathf.Max(1, UniverseIds.PlanetCount(systemId));
            for (int i = 0; i < count; i++)
                planets.Add(StellarCatalog.DerivePlanet(anchor == null ? string.Empty : anchor.UniverseId,
                    systemId, i, RBUJumpTransitionState.SystemX, RBUJumpTransitionState.SystemY));

            int fromIndex = PlanetIndex(systemId, RBUJumpTransitionState.FromPlanetId, planets.Count);
            RBUStarSystemView.Draw(rect, systemId, planets, fromIndex, null, null, -1, false);

            // v7.14: resolve the real body, not just a planet index. A moon id
            // ("M-...") never matched UniverseIds.PlanetId(), so the route used
            // to stop on the parent planet instead of the moon itself.
            Vector2 start;
            Vector2 end;
            if (interstellar)
            {
                // The departure body lives in a different system; show the
                // last leg as an inbound flight from this system's star.
                start = new Vector2(rect.center.x, rect.center.y + 6f);
                end = RBUStarSystemView.BodyPosition(rect, systemId, planets,
                    RBUJumpTransitionState.ToPlanetId);
            }
            else
            {
                start = RBUStarSystemView.BodyPosition(rect, systemId, planets,
                    RBUJumpTransitionState.FromPlanetId);
                end = RBUStarSystemView.BodyPosition(rect, systemId, planets,
                    RBUJumpTransitionState.ToPlanetId);
            }
            // v7.13: the transition is a flight animation, not a location
            // readout. "You are here" now lives on the destination picker as a
            // small player-faction badge; the route markers already show the
            // departure and arrival bodies, so no text label is drawn here.
            DrawRoute(rect, start, end, t, interstellar
                ? RBUText.T("Transition_InterstellarSystem")
                : RBUText.T("Transition_Planetary"));
        }

        private static int PlanetIndex(string systemId, string planetId, int count)
        {
            for (int i = 0; i < count; i++)
                if (string.Equals(UniverseIds.PlanetId(systemId, i), planetId)) return i;
            return 0;
        }

        private void DrawRoute(Rect rect, Vector2 start, Vector2 end, float t, string label)
        {
            DrawMarker(start);
            DrawMarker(end);
            Color glow = new Color(RouteColor.r, RouteColor.g, RouteColor.b, 0.16f);
            Color core = new Color(RouteColor.r, RouteColor.g, RouteColor.b, 0.90f);
            Widgets.DrawLine(start, end, glow, 2.6f);
            Widgets.DrawLine(start, end, core, 0.55f);
            Vector2 shipPos = Vector2.Lerp(start, end, t);
            float angle = Mathf.Atan2(end.y - start.y, end.x - start.x) * Mathf.Rad2Deg;
            RBUTheme.DrawGlow(shipPos, 22f, new Color(RouteColor.r, RouteColor.g, RouteColor.b, 0.35f));
            if (shipIcon != null)
                Widgets.DrawTextureRotated(shipPos, shipIcon, angle, 1f);
            else
                RBUTheme.DrawDisc(shipPos, 4f, RouteColor);

            GameFont previousFont = Text.Font;
            bool previousWrap = Text.WordWrap;
            Text.Font = GameFont.Small;
            Text.WordWrap = false;
            Vector2 labelSize = Text.CalcSize(label);
            Text.Font = previousFont;
            Text.WordWrap = previousWrap;
            float pillWidth = Mathf.Clamp(labelSize.x + 36f, 160f, Mathf.Max(160f, rect.width - 40f));
            Rect pill = new Rect(rect.center.x - pillWidth * 0.5f, rect.y + 18f, pillWidth, 28f);
            RBUTheme.Fill(pill, new Color(0.025f, 0.040f, 0.070f, 0.84f));
            RBUTheme.Fill(new Rect(pill.x, pill.y + 4f, 2f, pill.height - 8f), RBUTheme.Accent);
            RBUTheme.DrawFrame(pill, RBUTheme.Border);
            RBUTheme.DrawLabel(pill, label, RBUTheme.TextPrimary, GameFont.Small,
                TextAnchor.MiddleCenter, true);
        }

        private static void DrawMarker(Vector2 pos)
        {
            RBUTheme.DrawGlow(pos, 14f, new Color(RouteColor.r, RouteColor.g, RouteColor.b, 0.32f));
            RBUTheme.DrawDisc(pos, 4.5f, new Color(0.02f, 0.03f, 0.05f, 0.90f));
            RBUTheme.DrawRing(pos, 6f, RouteColor);
            RBUTheme.DrawDisc(pos, 2f, RouteColor);
        }

        private void Finish()
        {
            if (finished) return;
            finished = true;
            RBUJumpTransitionState.TransitionWindowShown = true;
            if (!travelStarted)
            {
                travelStarted = true;
                RBUGravshipLaunchUtility.ExecutePendingTravel();
            }
            Close();
        }
    }
}
