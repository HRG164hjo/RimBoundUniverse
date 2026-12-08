using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    /// <summary>
    /// Starbound-inspired star-system navigator used by the RBU world-creation
    /// page. It is intentionally a lightweight 2D view: central star, concentric
    /// orbits, deterministic planet positions, click-to-select and a side info
    /// card. No world generation is triggered while browsing.
    /// </summary>
    internal static class RBUStarSystemView
    {
        private static readonly Dictionary<int, Texture2D> CircleCache = new Dictionary<int, Texture2D>();
        private static readonly Dictionary<string, Texture2D> IconCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private static readonly HashSet<string> MissingIcons = new HashSet<string>(StringComparer.Ordinal);

        // v4.4: selection reticle. Two textures alternate at 6 Hz (12 switches
        // per second, so each texture is shown 6 times/s). Size is matched to
        // the smallest moon icon (Small Moon radius 5f -> diameter 10f plus a
        // 1f margin per side) so the reticle stays legible on the tiniest body.
        private const string ReticleTextureA = "ui/select";
        private const string ReticleTextureB = "ui/select0";
        private const float ReticleSize = 12f;
        private const float ReticleBlinkHz = 6f;

        // v7.13: "here" is a badge, not a text label. The player faction icon is
        // deliberately drawn much smaller than the body it is pinned to so the
        // planet / star artwork stays readable.
        private const float PlayerBadgeSize = 14f;

        // v6.17: OnGUI runs Layout, MouseDown and Repaint separately. Reading
        // Time.realtimeSinceStartup directly in each event made the clickable
        // rects drift within a frame, so GUI.Button's control id changed and
        // clicks were lost. Cache one timestamp per Unity frame.
        private static int orbitFrame = -1;
        private static float cachedOrbitTime;

        private static float OrbitTime
        {
            get
            {
                int frame = Time.frameCount;
                if (frame != orbitFrame)
                {
                    orbitFrame = frame;
                    cachedOrbitTime = Time.realtimeSinceStartup;
                }
                return cachedOrbitTime;
            }
        }

        // v6.17: slow the star map down to roughly 40% (planets) and 25%
        // (moons) of the v6.16 speed.
        private const float PlanetOrbitSpeedScale = 0.4f;
        private const float MoonOrbitSpeedScale = 0.25f;

        // v7.4: deterministic orbit/moon display data is stable per body, so
        // resolve it once instead of hashing and deriving every frame.
        private static readonly Dictionary<string, ulong> orbitHashCache =
            new Dictionary<string, ulong>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> orbitSpeedCache =
            new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> moonWorldTypeCache =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> moonIconCache =
            new Dictionary<string, float>(StringComparer.Ordinal);

        internal static void Draw(Rect rect, string systemId, IList<PlanetProfile> planets,
            int selectedIndex, Action<int> onSelect,
            Action<int, int> onSelectMoon = null, int selectedMoonIndex = -1,
            bool showTitle = true, int currentPlanetIndex = -1, int currentMoonIndex = -1)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.015f, 0.02f, 0.045f, 0.96f));

            Vector2 center = new Vector2(rect.center.x, rect.center.y + 6f);
            float maxRadius = Mathf.Min(rect.width, rect.height) * 0.41f;
            if (maxRadius < 40f) maxRadius = 40f;

            if (showTitle)
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.UpperCenter;
                Widgets.Label(new Rect(rect.x, rect.y + 8f, rect.width, 28f), RBUNames.SystemName(systemId));
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }

            Color starColor = StarColor(systemId);
            DrawBodyIcon(center, 15f, Icon(StarIconPath(systemId)), starColor);

            // v6.16: continuous orbital motion. Each body keeps a deterministic
            // phase but its angle advances with real time, so crowded systems
            // do not stay overlapped indefinitely.
            float orbitTime = OrbitTime;
            int count = planets != null ? planets.Count : 0;
            for (int i = 0; i < count; i++)
            {
                bool clickHandled = false;
                float radius = Mathf.Lerp(48f, maxRadius, count <= 1 ? 1f : (float)(i + 1) / count);
                DrawOrbit(center, radius);

                ulong h = OrbitHash(planets[i].PlanetId, i);
                float jitter = (float)(h % 41UL) - 20f;
                float phase = (360f / Mathf.Max(1, count)) * i + jitter + (float)((h >> 8) % 15UL);
                float angle = phase + orbitTime * PlanetOrbitSpeed(planets[i].PlanetId, i, count);
                Vector2 pos = center + DegreeVector(angle, radius);

                Color planetColor = PlanetColor(planets[i]);
                // v3.9: icon radius follows the named size tier so the star map
                // matches Small/Medium/Large/Huge. Legacy profiles use the
                // physical-radius mapping from v3.5.
                float size = IconRadius(planets[i].PlanetSizeClass, planets[i].PlanetRadius);

                DrawBodyIcon(pos, size, WorldIcon(planets[i].WorldTypeDefName), planetColor);

                // v4.4: draw the reticle above the body icon, not behind it.
                if (i == selectedIndex) DrawSelectionReticle(pos);
                // v7.14: the badge is centred on the body itself, not pinned to
                // its upper-right corner. It is scaled down for small moons so
                // the artwork underneath stays readable.
                if (i == currentPlanetIndex && currentMoonIndex < 0)
                    DrawPlayerBadge(pos, size);

                if (planets[i].MoonCount > 0)
                {
                    for (int m = 0; m < planets[i].MoonCount; m++)
                    {
                        float moonAngle = angle + MoonPhase(h, m) + orbitTime * MoonOrbitSpeed(h, m);
                        float moonDist = size + 13f + m * 6f;
                        Vector2 moonPos = pos + DegreeVector(moonAngle, moonDist);
                        float moonSize = MoonIconRadius(systemId, planets[i].Index, m);
                        DrawBodyIcon(moonPos, moonSize,
                            WorldIcon(MoonWorldType(systemId, planets[i].Index, m)), new Color(0.75f, 0.75f, 0.78f));
                        if (i == selectedIndex && m == selectedMoonIndex) DrawSelectionReticle(moonPos);
                        if (i == currentPlanetIndex && m == currentMoonIndex)
                            DrawPlayerBadge(moonPos, moonSize);
                        Rect moonHit = new Rect(moonPos.x - 10f, moonPos.y - 10f, 20f, 20f);
                        if (!clickHandled && onSelectMoon != null && MouseDownOver(moonHit))
                        {
                            onSelectMoon(i, m);
                            clickHandled = true;
                            ConsumeClick();
                        }
                    }
                }

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(pos.x - 22f, pos.y + size + 2f, 44f, 16f), RBUNames.ToRoman(i + 1));
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                Rect hit = new Rect(pos.x - size - 10f, pos.y - size - 10f, (size + 10f) * 2f, (size + 10f) * 2f);
                if (!clickHandled && onSelect != null && MouseDownOver(hit))
                {
                    onSelect(i);
                    clickHandled = true;
                    ConsumeClick();
                }
            }
        }

        /// <summary>
        /// v6.19: moving GUI.Button rects still lose clicks because Unity ties
        /// control ids to rects and call order. Test the mouse event directly
        /// instead, so each body's clickable area follows its drawn position.
        /// </summary>
        private static bool MouseDownOver(Rect rect)
        {
            Event current = Event.current;
            return current != null && current.type == EventType.MouseDown &&
                   current.button == 0 && Mouse.IsOver(rect);
        }

        private static void ConsumeClick()
        {
            Event current = Event.current;
            if (current != null) current.Use();
        }

        /// <summary>
        /// v6.16: degrees per second. Inner planets move faster so adjacent
        /// orbits change relative angle quickly; the per-planet hash keeps
        /// systems visually distinct but deterministic at a given time.
        /// </summary>
        private static float PlanetOrbitSpeed(string planetId, int index, int count)
        {
            string key = planetId ?? ("index:" + index);
            float baseSpeed;
            if (!orbitSpeedCache.TryGetValue(key, out baseSpeed))
            {
                ulong h = UniverseIds.Hash64("RBU:ORBIT_SPEED:" + key);
                baseSpeed = 3f + (float)(h % 51UL) / 10f;     // 3.0 .. 8.0 deg/s
                orbitSpeedCache[key] = baseSpeed;
            }
            float innerBoost = count <= 1
                ? 1f
                : Mathf.Lerp(1.7f, 0.7f, (float)index / (count - 1));
            return baseSpeed * innerBoost * PlanetOrbitSpeedScale;
        }

        private static ulong OrbitHash(string planetId, int index)
        {
            string key = planetId ?? ("index:" + index);
            ulong hash;
            if (!orbitHashCache.TryGetValue(key, out hash))
            {
                hash = UniverseIds.Hash64("RBU:ORBIT:" + key);
                orbitHashCache[key] = hash;
            }
            return hash;
        }

        private static float MoonPhase(ulong planetHash, int moonIndex)
        {
            int slot = moonIndex % 4;
            return 20f + moonIndex * 38f + (float)((planetHash >> (16 + slot * 8)) % 45UL);
        }

        private static float MoonOrbitSpeed(ulong planetHash, int moonIndex)
        {
            int slot = moonIndex % 4;
            return (10f + (float)((planetHash >> (24 + slot * 8)) % 12UL) + moonIndex * 2f) * MoonOrbitSpeedScale;
        }

        /// <summary>
        /// v6.0: universe-level view modelled on Starbound's galaxy map.
        /// StarDensity is the probability at each underlying integer XY
        /// coordinate; mapScale controls how many coordinates a screen cell
        /// represents (1 = legacy, 18 = sector, 64 = galaxy). The visible star
        /// list is cached and only rebuilt when pan/zoom/density/focus change.
        /// Bright stars can be joined by deterministic constellation lines.
        /// </summary>
        internal const float UniverseCell = 64f;
        /// <summary>v4.8 legacy default boundary; the active value comes from the universe document.</summary>
        internal const int UniverseCoordinateLimit = UniverseSettings.LegacyDefaultCoordinateLimit;

        private struct StarVisual
        {
            public int X;
            public int Y;
            public string Id;
            public ulong Hash;
            /// <summary>v7.4: position inside its star cell, relative to the cell centre.</summary>
            public Vector2 Local;
        }

        private struct StarLook
        {
            public string IconPath;
            public Color Color;
            /// <summary>v7.8: fixed 0..90 degree tilt, independent of the breathing pulse.</summary>
            public float Angle;
            /// <summary>v7.8: fixed 0.90..1.20 size multiplier.</summary>
            public float Scale;
        }

        // v7.8: every star gets a stable orientation/size so a star cluster looks
        // varied without any per-frame randomness. The ranges are intentionally
        // modest: two neighbouring stars are 64 px apart, and the largest icon
        // (9 px * 1.2) is still far below half that distance.
        private const float StarMaxTiltDegrees = 90f;
        private const float StarMinScale = 0.9f;
        private const float StarMaxScale = 1.2f;
        /// <summary>Below this radius a tilt is invisible, so the draw loop skips
        /// the matrix work (galaxy zoom can show a thousand tiny stars).</summary>
        private const float StarTiltMinRadius = 8f;

        /// <summary>v7.4: icon/colour cache; OnGUI must never call PickStar.</summary>
        private static readonly Dictionary<string, StarLook> StarLookCache =
            new Dictionary<string, StarLook>(StringComparer.Ordinal);

        private static StarLook LookFor(string systemId)
        {
            string key = systemId ?? string.Empty;
            StarLook look;
            if (StarLookCache.TryGetValue(key, out look)) return look;
            RBUStarTypeData star = RBUTypeCatalog.PickStar(key);
            if (star != null)
            {
                look.IconPath = string.IsNullOrEmpty(star.TinyIconPath) ? star.IconPath : star.TinyIconPath;
                look.Color = new Color(star.IconR, star.IconG, star.IconB, star.IconA);
            }
            else
            {
                look.IconPath = null;
                switch (UniverseIds.Hash64("RBU:STAR:" + key) % 5UL)
                {
                    case 0: look.Color = new Color(0.95f, 0.38f, 0.28f); break;
                    case 1: look.Color = new Color(1f, 0.68f, 0.35f); break;
                    case 2: look.Color = new Color(1f, 0.93f, 0.55f); break;
                    case 3: look.Color = new Color(0.88f, 0.94f, 1f); break;
                    default: look.Color = new Color(0.55f, 0.72f, 1f); break;
                }
            }
            // v7.8: separate hash domains from PickStar so a star's type and its
            // tilt/size stay independent.
            ulong tilt = UniverseIds.Hash64("RBU:STAR_TILT:" + key);
            look.Angle = (float)(tilt % 3600UL) / 3599f * StarMaxTiltDegrees;
            look.Scale = StarMinScale +
                         (float)((tilt >> 12) % 1000UL) / 999f * (StarMaxScale - StarMinScale);
            StarLookCache[key] = look;
            return look;
        }

        /// <summary>v7.4: per-coordinate-cell star cache. Panning reuses cells;
        /// only newly exposed cells are rolled.</summary>
        private struct StarCellKey : IEquatable<StarCellKey>
        {
            public long Seed;
            public ulong Threshold;
            public int Stride, CellX, CellY, Limit;

            public bool Equals(StarCellKey o)
            {
                return Seed == o.Seed && Threshold == o.Threshold && Stride == o.Stride &&
                       CellX == o.CellX && CellY == o.CellY && Limit == o.Limit;
            }

            public override bool Equals(object obj)
            {
                return obj is StarCellKey && Equals((StarCellKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = (int)Seed ^ (int)(Seed >> 32);
                    h = h * 397 ^ (int)Threshold ^ (int)(Threshold >> 32);
                    h = h * 397 ^ Stride;
                    h = h * 397 ^ CellX;
                    h = h * 397 ^ CellY;
                    h = h * 397 ^ Limit;
                    return h;
                }
            }
        }

        private struct StarWindowKey
        {
            public int BaseX, BaseY, Cols, Rows, Stride, Limit;
            public int FocusX, FocusY, CenterX, CenterY;
            public long Seed;
            public ulong Threshold;

            public bool Matches(StarWindowKey o)
            {
                return BaseX == o.BaseX && BaseY == o.BaseY && Cols == o.Cols && Rows == o.Rows &&
                       Stride == o.Stride && Limit == o.Limit &&
                       FocusX == o.FocusX && FocusY == o.FocusY &&
                       CenterX == o.CenterX && CenterY == o.CenterY &&
                       Seed == o.Seed && Threshold == o.Threshold;
            }
        }

        private const int StarCellCacheLimit = 768;
        private static readonly Dictionary<StarCellKey, List<StarVisual>> StarCells =
            new Dictionary<StarCellKey, List<StarVisual>>();
        private static readonly List<StarVisual> visibleStars = new List<StarVisual>();
        private static readonly List<Vector2> visiblePositions = new List<Vector2>();
        private static readonly List<int> constellationPairs = new List<int>();
        private static readonly List<int> brightIndices = new List<int>();

        private static StarWindowKey starCacheKey;
        private static bool starCacheValid;

        /// <summary>v7.4: window/UI caches are process-wide; reset on save switch
        /// so visuals never leak across universes.</summary>
        internal static void ResetCaches()
        {
            StarCells.Clear();
            StarLookCache.Clear();
            visibleStars.Clear();
            visiblePositions.Clear();
            constellationPairs.Clear();
            brightIndices.Clear();
            orbitHashCache.Clear();
            orbitSpeedCache.Clear();
            moonWorldTypeCache.Clear();
            moonIconCache.Clear();
            starCacheValid = false;
        }

        internal static void DrawUniverse(Rect rect, string universeId, int centerX, int centerY,
            Vector2 pan, Action<int, int> onFocus, int focusX, int focusY,
            int coordinateLimit, float starDensity, int mapScale, bool constellations,
            bool showTitle = true, bool showCurrentSystemMarker = true,
            int currentSystemX = int.MinValue, int currentSystemY = int.MinValue)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.015f, 0.02f, 0.045f, 0.96f));

            if (showTitle)
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.UpperCenter;
                Widgets.Label(new Rect(rect.x, rect.y + 8f, rect.width, 28f),
                    "Universe map - drag to pan, click to select, double-click to enter");
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }

            // v4.9: clamp all map content to the black pane so dragging never
            // leaks jittered/brightening stars outside the window.
            Rect map = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            GUI.BeginGroup(map);
            try
            {
                int cols = Mathf.Max(1, Mathf.FloorToInt(map.width / UniverseCell)) + 2;
                int rows = Mathf.Max(1, Mathf.FloorToInt(map.height / UniverseCell)) + 2;
                // v5.3: BeginGroup makes (0,0) the pane's top-left; offsets are
                // centred on zero, so they must be translated by the centre.
                Vector2 origin = new Vector2(map.width * 0.5f, map.height * 0.5f);

                int stride = Mathf.Max(1, mapScale);
                ulong seed = UniverseIds.UniverseSeed(universeId);
                ulong threshold = StarMapGenerator.StarThreshold(starDensity);
                StarWindowKey key = new StarWindowKey
                {
                    BaseX = centerX + Mathf.RoundToInt(pan.x) * stride,
                    BaseY = centerY + Mathf.RoundToInt(pan.y) * stride,
                    Cols = cols,
                    Rows = rows,
                    Stride = stride,
                    Limit = coordinateLimit,
                    FocusX = focusX,
                    FocusY = focusY,
                    CenterX = centerX,
                    CenterY = centerY,
                    Seed = (long)seed,
                    Threshold = threshold
                };
                if (!starCacheValid || !starCacheKey.Matches(key))
                {
                    BuildVisibleStars(universeId, key);
                    starCacheKey = key;
                    starCacheValid = true;
                }

                // v7.4: the cell window only changes once per whole screen
                // cell; the sub-cell remainder is a cheap draw offset, so
                // dragging is smooth without re-rolling stars every pixel.
                float fracX = pan.x - Mathf.Round(pan.x);
                float fracY = pan.y - Mathf.Round(pan.y);
                Vector2 offset = new Vector2(-fracX * UniverseCell, fracY * UniverseCell);

                // v5.0: 0.25 Hz breathing (2*PI*0.25 rad/s) scale + alpha.
                const float breathOmega = 6.28318f * 0.25f;
                float hitSize = Mathf.Max(20f, UniverseCell / Mathf.Max(1f, stride * 0.5f));

                if (stride > 1 && constellations) DrawConstellations(origin, offset);

                float now = Time.realtimeSinceStartup;
                for (int i = 0; i < visibleStars.Count; i++)
                {
                    StarVisual star = visibleStars[i];
                    Vector2 pos = origin + visiblePositions[i] + offset;
                    float phase = (float)((star.Hash >> 40) % 1000UL) / 1000f * 6.28318f;
                    float localPulse = Mathf.Sin(now * breathOmega + phase) * 0.5f + 0.5f;
                    float radius = (stride > 1 ? 6.5f : 9f) * (0.9f + 0.16f * localPulse);
                    float alpha = 0.78f + 0.22f * localPulse;
                    StarLook look = LookFor(star.Id);
                    radius *= look.Scale;
                    // A fixed tilt is only visible on a sufficiently large icon;
                    // tiny galaxy-zoom stars skip the matrix work entirely.
                    float tilt = radius >= StarTiltMinRadius ? look.Angle : 0f;
                    DrawBodyIcon(pos, radius, Icon(look.IconPath), look.Color, alpha, tilt);
                    if (star.X == focusX && star.Y == focusY) DrawSelectionReticle(pos);

                    float effectiveHit = Mathf.Max(hitSize, radius * 2f);
                    Rect hit = new Rect(pos.x - effectiveHit * 0.5f, pos.y - effectiveHit * 0.5f,
                        effectiveHit, effectiveHit);
                    if (onFocus != null && MouseDownOver(hit))
                    {
                        onFocus(star.X, star.Y);
                        ConsumeClick();
                    }
                }

                if (showCurrentSystemMarker)
                {
                    int homeX = currentSystemX == int.MinValue ? centerX : currentSystemX;
                    int homeY = currentSystemY == int.MinValue ? centerY : currentSystemY;
                    Vector2 current;
                    if (TryWindowPosition(key, universeId, homeX, homeY, out current))
                        DrawCurrentSystemMarker(current + offset);
                }
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        /// <summary>
        /// v7.14: the current system is marked by a shrunk player-faction icon
        /// centred exactly on its star, instead of the old yellow crosshair,
        /// leader line and "current system" text label.
        /// </summary>
        private static void DrawCurrentSystemMarker(Vector2 pos)
        {
            DrawPlayerBadge(pos, 9f);
        }

        /// <summary>
        /// Draw a small, tinted player-faction icon centred on the given body.
        /// The badge never grows past <see cref="PlayerBadgeSize"/> and shrinks
        /// with the body so a 5 px moon is not completely covered.
        /// </summary>
        private static void DrawPlayerBadge(Vector2 pos, float bodyRadius)
        {
            FactionDef def = Faction.OfPlayerSilentFail != null ? Faction.OfPlayerSilentFail.def : null;
            if (def == null)
            {
                for (int i = 0; i < DefDatabase<FactionDef>.AllDefsListForReading.Count; i++)
                {
                    FactionDef candidate = DefDatabase<FactionDef>.AllDefsListForReading[i];
                    if (candidate.isPlayer) { def = candidate; break; }
                }
            }
            if (def == null) return;
            Texture2D icon = def.FactionIcon;
            if (icon == null) return;

            float badge = Mathf.Clamp(bodyRadius * 1.15f, 6f, PlayerBadgeSize);
            Rect rect = new Rect(pos.x - badge * 0.5f, pos.y - badge * 0.5f, badge, badge);
            Widgets.DrawBoxSolid(new Rect(rect.x - 1.5f, rect.y - 1.5f, rect.width + 3f, rect.height + 3f),
                new Color(0.02f, 0.03f, 0.05f, 0.62f));
            Color previous = GUI.color;
            GUI.color = def.DefaultColor;
            Widgets.DrawTextureFitted(rect, icon, 1f);
            GUI.color = previous;
        }

        /// <summary>
        /// v7.4: rebuild only the visible window from per-cell caches. Cells are
        /// independent of pan, so a 64 px drag rolls ~13 new cells instead of
        /// re-hashing the whole viewport.
        /// </summary>
        private static void BuildVisibleStars(string universeId, StarWindowKey key)
        {
            visibleStars.Clear();
            visiblePositions.Clear();
            brightIndices.Clear();
            constellationPairs.Clear();

            int stride = key.Stride;
            for (int gy = 0; gy < key.Rows; gy++)
            {
                for (int gx = 0; gx < key.Cols; gx++)
                {
                    int cellX = key.BaseX + (gx - key.Cols / 2) * stride;
                    // v6.1: top row = largest Y (Starbound orientation).
                    int cellY = key.BaseY + (key.Rows / 2 - gy) * stride;
                    List<StarVisual> cell = GetCell(universeId, key, cellX, cellY);
                    Vector2 cellBase = new Vector2(
                        (gx - (key.Cols - 1) * 0.5f) * UniverseCell,
                        (gy - (key.Rows - 1) * 0.5f) * UniverseCell);
                    for (int i = 0; i < cell.Count; i++)
                    {
                        StarVisual star = cell[i];
                        visibleStars.Add(star);
                        visiblePositions.Add(cellBase + star.Local);
                    }
                }
            }

            // v6.1: create the real home system if it was not rolled, but never
            // invent a star just because the player jumped/focused there.
            AddForcedStar(universeId, key, key.CenterX, key.CenterY, true);
            AddForcedStar(universeId, key, key.FocusX, key.FocusY, false);

            BuildConstellationPairs();
        }

        private static void BuildConstellationPairs()
        {
            // v7.4: constellation edges are computed once per window/focus
            // change, and only among the brightest stars (cap 64) so the
            // O(n^2) pass can never dominate a frame.
            const int brightCap = 64;
            const float maxSqr = UniverseCell * UniverseCell * 9f;
            for (int i = 0; i < visibleStars.Count && brightIndices.Count < brightCap; i++)
                if (StarMapGenerator.Magnitude(visibleStars[i].Hash) >= 900)
                    brightIndices.Add(i);

            for (int a = 0; a < brightIndices.Count; a++)
            {
                int i = brightIndices[a];
                ulong hi = visibleStars[i].Hash;
                Vector2 pi = visiblePositions[i];
                for (int b = a + 1; b < brightIndices.Count; b++)
                {
                    int j = brightIndices[b];
                    Vector2 diff = pi - visiblePositions[j];
                    if (diff.sqrMagnitude > maxSqr) continue;
                    if (!StarMapGenerator.PairAllowed(hi, visibleStars[j].Hash)) continue;
                    constellationPairs.Add(i);
                    constellationPairs.Add(j);
                }
            }
        }

        private static List<StarVisual> GetCell(string universeId, StarWindowKey key, int cellX, int cellY)
        {
            StarCellKey cellKey = new StarCellKey
            {
                Seed = key.Seed,
                Threshold = key.Threshold,
                Stride = key.Stride,
                CellX = cellX,
                CellY = cellY,
                Limit = key.Limit
            };
            List<StarVisual> list;
            if (StarCells.TryGetValue(cellKey, out list)) return list;
            list = BuildCell(universeId, cellKey);
            if (StarCells.Count >= StarCellCacheLimit) StarCells.Clear();
            StarCells[cellKey] = list;
            return list;
        }

        private static List<StarVisual> BuildCell(string universeId, StarCellKey key)
        {
            List<StarVisual> list = new List<StarVisual>();
            if (key.CellX < -key.Limit || key.CellX > key.Limit ||
                key.CellY < -key.Limit || key.CellY > key.Limit)
                return list;

            if (key.Stride <= 1)
            {
                // Pre-v6.0 universes keep the exact one-coordinate-per-cell
                // behaviour, including the legacy string hash and jitter bits.
                string sid = UniverseIds.SystemId(universeId, key.CellX, key.CellY);
                ulong visual = StarMapGenerator.VisualHash(sid);
                if (!StarMapGenerator.CellHasStar(visual, key.Threshold)) return list;
                list.Add(new StarVisual
                {
                    X = key.CellX,
                    Y = key.CellY,
                    Id = sid,
                    Hash = visual,
                    Local = LocalForLegacy(visual)
                });
                return list;
            }

            int stride = key.Stride;
            for (int oy = 0; oy < stride; oy++)
            {
                int wy = key.CellY + oy;
                if (wy < -key.Limit || wy > key.Limit) continue;
                for (int ox = 0; ox < stride; ox++)
                {
                    int wx = key.CellX + ox;
                    if (wx < -key.Limit || wx > key.Limit) continue;
                    ulong h = StarMapGenerator.CoordinateHash((ulong)key.Seed, wx, wy);
                    if (!StarMapGenerator.CoordinateHasStar(h, key.Threshold)) continue;
                    list.Add(new StarVisual
                    {
                        X = wx,
                        Y = wy,
                        Id = UniverseIds.SystemId(universeId, wx, wy),
                        Hash = h,
                        Local = LocalForScaled(h, stride, ox, oy)
                    });
                }
            }
            return list;
        }

        /// <summary>v7.4: single transform used by cell building, forced stars
        /// and UniverseStarPosition so drawing, clicks and the transition route
        /// can never drift apart.</summary>
        private static Vector2 LocalForScaled(ulong hash, int stride, int ox, int oy)
        {
            float jx = ((StarMapGenerator.JitterX(hash) / 1023f) - 0.5f) * 0.7f;
            float jy = ((StarMapGenerator.JitterY(hash) / 1023f) - 0.5f) * 0.7f;
            float subX = ((ox + 0.5f + jx) / stride - 0.5f) * UniverseCell;
            // v6.1: larger Y must appear higher on screen, hence the flip.
            float subY = (0.5f - (oy + 0.5f + jy) / stride) * UniverseCell;
            return new Vector2(subX, subY);
        }

        private static Vector2 LocalForLegacy(ulong visual)
        {
            float jx = ((float)((visual >> 20) % 1000UL) / 1000f - 0.5f) * UniverseCell * 0.72f;
            float jy = ((float)((visual >> 30) % 1000UL) / 1000f - 0.5f) * UniverseCell * 0.72f;
            return new Vector2(jx, jy);
        }

        private static Vector2 LocalForForced(int wx, int wy, int cellX, int cellY, int stride)
        {
            float subX = ((wx - cellX + 0.5f) / stride - 0.5f) * UniverseCell;
            float subY = (0.5f - (wy - cellY + 0.5f) / stride) * UniverseCell;
            return new Vector2(subX, subY);
        }

        private static int FloorDiv(int value, int divisor)
        {
            int q = value / divisor;
            if ((value % divisor != 0) && ((value < 0) != (divisor < 0))) q--;
            return q;
        }

        private static void AddForcedStar(string universeId, StarWindowKey key, int wx, int wy,
            bool createIfMissing)
        {
            if (wx < -key.Limit || wx > key.Limit || wy < -key.Limit || wy > key.Limit) return;

            for (int i = 0; i < visibleStars.Count; i++)
                if (visibleStars[i].X == wx && visibleStars[i].Y == wy) return;
            if (!createIfMissing) return;

            int cellIndexX = FloorDiv(wx - key.BaseX, key.Stride);
            int cellIndexY = FloorDiv(wy - key.BaseY, key.Stride);
            int cellX = key.BaseX + cellIndexX * key.Stride;
            int cellY = key.BaseY + cellIndexY * key.Stride;
            int gx = cellIndexX + key.Cols / 2;
            int gy = key.Rows / 2 - cellIndexY;
            if (gx < 0 || gx >= key.Cols || gy < 0 || gy >= key.Rows) return;

            ulong h = StarMapGenerator.CoordinateHash((ulong)key.Seed, wx, wy);
            Vector2 cellBase = new Vector2(
                (gx - (key.Cols - 1) * 0.5f) * UniverseCell,
                (gy - (key.Rows - 1) * 0.5f) * UniverseCell);
            visibleStars.Add(new StarVisual
            {
                X = wx,
                Y = wy,
                Id = UniverseIds.SystemId(universeId, wx, wy),
                Hash = h,
                Local = LocalForForced(wx, wy, cellX, cellY, key.Stride)
            });
            visiblePositions.Add(cellBase + LocalForForced(wx, wy, cellX, cellY, key.Stride));
        }

        /// <summary>Group-local position of a coordinate in the current window.</summary>
        private static bool TryWindowPosition(StarWindowKey key, string universeId, int wx, int wy,
            out Vector2 position)
        {
            position = Vector2.zero;
            if (wx < -key.Limit || wx > key.Limit || wy < -key.Limit || wy > key.Limit) return false;
            int cellIndexX = FloorDiv(wx - key.BaseX, key.Stride);
            int cellIndexY = FloorDiv(wy - key.BaseY, key.Stride);
            int cellX = key.BaseX + cellIndexX * key.Stride;
            int cellY = key.BaseY + cellIndexY * key.Stride;
            int gx = cellIndexX + key.Cols / 2;
            int gy = key.Rows / 2 - cellIndexY;
            if (gx < 0 || gx >= key.Cols || gy < 0 || gy >= key.Rows) return false;
            ulong h = StarMapGenerator.CoordinateHash((ulong)key.Seed, wx, wy);
            Vector2 local = key.Stride <= 1
                ? LocalForLegacy(StarMapGenerator.VisualHash(UniverseIds.SystemId(universeId, wx, wy)))
                : LocalForForced(wx, wy, cellX, cellY, key.Stride);
            position = new Vector2(
                (gx - (key.Cols - 1) * 0.5f) * UniverseCell + local.x,
                (gy - (key.Rows - 1) * 0.5f) * UniverseCell + local.y);
            return true;
        }

        private static void DrawConstellations(Vector2 origin, Vector2 offset)
        {
            // v6.1: Starbound-style bright green; alpha raised for visibility,
            // line width stays at 1f as requested.
            Color lineColor = new Color(0f, 1f, 0f, 0.5f);
            for (int p = 0; p + 1 < constellationPairs.Count; p += 2)
            {
                Vector2 a = origin + visiblePositions[constellationPairs[p]] + offset;
                Vector2 b = origin + visiblePositions[constellationPairs[p + 1]] + offset;
                Widgets.DrawLine(a, b, lineColor, 1f);
            }
        }

        private static void DrawOrbit(Vector2 center, float radius)
        {
            const int segments = 48;
            Color orbit = new Color(0.55f, 0.68f, 0.68f, 0.32f);
            Vector2 prev = center + DegreeVector(0f, radius);
            for (int i = 1; i <= segments; i++)
            {
                Vector2 next = center + DegreeVector(360f * i / segments, radius);
                Widgets.DrawLine(prev, next, orbit, 1f);
                prev = next;
            }
        }

        private static Vector2 DegreeVector(float degrees, float radius)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians) * radius, Mathf.Sin(radians) * radius);
        }

        private static string StarIconPath(string systemId)
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar(systemId);
            return star != null ? star.IconPath : null;
        }

        /// <summary>
        /// v4.7: tiny icon for the universe-level map. Falls back to the full
        /// icon when a StarType has no tiny path (older saves / custom defs).
        /// </summary>
        private static string StarTinyIconPath(string systemId)
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar(systemId);
            if (star == null) return null;
            return string.IsNullOrEmpty(star.TinyIconPath) ? star.IconPath : star.TinyIconPath;
        }

        private static string MoonWorldType(string systemId, int planetIndex, int moonIndex)
        {
            string key = (systemId ?? string.Empty) + ":" + planetIndex + ":" + moonIndex;
            string worldType;
            if (moonWorldTypeCache.TryGetValue(key, out worldType)) return worldType;
            try
            {
                worldType = StellarCatalog.DeriveMoon(null, systemId, planetIndex, moonIndex).WorldTypeDefName;
            }
            catch (Exception)
            {
                worldType = string.Empty;
            }
            moonWorldTypeCache[key] = worldType;
            return worldType;
        }

        private static float IconRadius(string sizeClass, float radius)
        {
            // v7.4: tier labels come from PlanetSizeRules, not a hard-coded
            // switch. Small..Huge => 12/16/20/24; unknown classes keep the
            // legacy physical-radius mapping.
            PlanetSize[] tiers = PlanetSizeRules.Tiers;
            for (int i = 0; i < tiers.Length; i++)
                if (string.Equals(tiers[i].Label, sizeClass, StringComparison.Ordinal))
                    return 12f + i * 4f;
            return Mathf.Lerp(12f, 25f, Mathf.Clamp01((radius - 70f) / 60f));
        }

        private static float MoonIconRadius(string systemId, int planetIndex, int moonIndex)
        {
            // v7.3: derive the tier from the REAL moon id. The old code fed a
            // fake icon-only system id, so the icon tier could disagree with the
            // moon's actual size class and with its world-type icon.
            string key = (systemId ?? string.Empty) + ":" + planetIndex + ":" + moonIndex;
            float cached;
            if (moonIconCache.TryGetValue(key, out cached)) return cached;
            ulong planetSeed = UniverseIds.PlanetSeed(systemId, planetIndex);
            string moonId = UniverseIds.MoonId(planetSeed, moonIndex);
            PlanetSize size = MoonSizeRules.Pick(moonId);
            // v7.4: map the 40..60 radius tiers onto 5..7 px instead of naming
            // individual labels.
            float icon = Mathf.Lerp(5f, 7f, Mathf.Clamp01((size.Radius - 40f) / 20f));
            moonIconCache[key] = icon;
            return icon;
        }

        private static Texture2D Icon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Texture2D texture;
            if (IconCache.TryGetValue(path, out texture)) return texture;
            texture = ContentFinder<Texture2D>.Get(path, false);
            if (texture == null)
            {
                if (MissingIcons.Add(path))
                    RBULog.Warning("RBU star-map icon missing, using procedural fallback: " + path);
                return null;
            }
            IconCache[path] = texture;
            return texture;
        }

        private static Texture2D WorldIcon(string worldTypeDefName)
        {
            if (string.IsNullOrEmpty(worldTypeDefName)) return null;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(worldTypeDefName);
            return world != null ? Icon(world.IconPath) : null;
        }

        /// <summary>
        /// v4.4: blinking crosshair drawn on top of the selected body. Two
        /// textures alternate so the mark is visible on both light and dark
        /// planet icons. Time.realtimeSinceStartup keeps blinking while the
        /// game is paused on the world-creation screen.
        /// </summary>
        private static void DrawSelectionReticle(Vector2 center)
        {
            bool phase = Mathf.FloorToInt(Time.realtimeSinceStartup * (ReticleBlinkHz * 2f)) % 2 == 0;
            Texture2D reticle = Icon(phase ? ReticleTextureA : ReticleTextureB);
            if (reticle == null) reticle = Icon(phase ? ReticleTextureB : ReticleTextureA);
            if (reticle == null) return;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(center.x - ReticleSize * 0.5f, center.y - ReticleSize * 0.5f,
                ReticleSize, ReticleSize), reticle);
            GUI.color = Color.white;
        }

        private static void DrawBodyIcon(Vector2 center, float radius, Texture2D texture, Color fallbackColor,
            float alpha = 1f, float angleDegrees = 0f)
        {
            if (texture != null)
            {
                GUI.color = new Color(1f, 1f, 1f, alpha);
                Rect rect = new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f);
                if (angleDegrees == 0f)
                {
                    GUI.DrawTexture(rect, texture);
                }
                else
                {
                    // v7.8: rotate the sprite around its own centre. GUIUtility
                    // uses scaled screen coordinates, so the pivot must go
                    // through UI.RotateAroundPivot (it multiplies by UIScale).
                    Matrix4x4 saved = GUI.matrix;
                    UI.RotateAroundPivot(angleDegrees, center);
                    GUI.DrawTexture(rect, texture);
                    GUI.matrix = saved;
                }
                GUI.color = Color.white;
                return;
            }
            Color c = new Color(fallbackColor.r, fallbackColor.g, fallbackColor.b, fallbackColor.a * alpha);
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), Circle(fallbackColor));
            GUI.color = Color.white;
        }

        private static Color StarColor(string systemId)
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar(systemId);
            if (star != null)
                return new Color(star.IconR, star.IconG, star.IconB, star.IconA);
            switch (UniverseIds.Hash64("RBU:STAR:" + (systemId ?? string.Empty)) % 5UL)
            {
                case 0: return new Color(0.95f, 0.38f, 0.28f); // M
                case 1: return new Color(1f, 0.68f, 0.35f);     // K
                case 2: return new Color(1f, 0.93f, 0.55f);     // G
                case 3: return new Color(0.88f, 0.94f, 1f);     // F
                default: return new Color(0.55f, 0.72f, 1f);    // A
            }
        }

        private static Color PlanetColor(PlanetProfile profile)
        {
            if (profile == null) return Color.gray;
            string biome = profile.BiomePreference ?? string.Empty;
            if (biome.Contains("Desert") || biome.Contains("Arid")) return new Color(0.86f, 0.70f, 0.38f);
            if (biome.Contains("Tundra") || biome.Contains("SeaIce") || biome.Contains("ColdBog")) return new Color(0.70f, 0.82f, 0.90f);
            if (biome.Contains("TropicalRainforest") || biome.Contains("Jungle")) return new Color(0.25f, 0.62f, 0.28f);
            if (biome.Contains("Ocean")) return new Color(0.24f, 0.50f, 0.86f);
            if (biome.Contains("Swamp")) return new Color(0.36f, 0.53f, 0.30f);
            if (biome.Contains("BorealForest")) return new Color(0.34f, 0.50f, 0.35f);
            return new Color(0.55f, 0.70f, 0.42f);
        }

        private static Texture2D Circle(Color color)
        {
            int key = ColorUtility.ToHtmlStringRGBA(color).GetHashCode();
            Texture2D tex;
            if (CircleCache.TryGetValue(key, out tex)) return tex;

            const int size = 64;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            float radius = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - size * 0.5f;
                    float dy = y + 0.5f - size * 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d <= radius - 2f) pixels[y * size + x] = color;
                    else if (d <= radius) pixels[y * size + x] = new Color(color.r * 0.7f, color.g * 0.7f, color.b * 0.7f, Mathf.Min(1f, color.a));
                    else pixels[y * size + x] = Color.clear;
                }
            }
            tex.SetPixels(pixels);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            CircleCache[key] = tex;
            return tex;
        }

        /// <summary>Absolute screen position of a star exactly as DrawUniverse places it.</summary>
        internal static Vector2 UniverseStarPosition(Rect rect, string universeId, int x, int y,
            int centerX, int centerY, int coordinateLimit, float starDensity, int mapScale)
        {
            Rect map = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            Vector2 origin = new Vector2(map.width * 0.5f, map.height * 0.5f);
            int cols = Mathf.Max(1, Mathf.FloorToInt(map.width / UniverseCell)) + 2;
            int rows = Mathf.Max(1, Mathf.FloorToInt(map.height / UniverseCell)) + 2;
            int stride = Mathf.Max(1, mapScale);
            StarWindowKey key = new StarWindowKey
            {
                BaseX = centerX,
                BaseY = centerY,
                Cols = cols,
                Rows = rows,
                Stride = stride,
                Limit = coordinateLimit,
                CenterX = centerX,
                CenterY = centerY,
                Seed = (long)UniverseIds.UniverseSeed(universeId),
                Threshold = StarMapGenerator.StarThreshold(starDensity)
            };
            Vector2 local;
            if (!TryWindowPosition(key, universeId, x, y, out local)) return origin;
            return origin + local;
        }

        /// <summary>Absolute screen position of a planet exactly as Draw places it.</summary>
        internal static Vector2 PlanetPosition(Rect rect, IList<PlanetProfile> planets, int index)
        {
            Vector2 center = new Vector2(rect.center.x, rect.center.y + 6f);
            float maxRadius = Mathf.Min(rect.width, rect.height) * 0.41f;
            if (maxRadius < 40f) maxRadius = 40f;
            int count = planets != null ? planets.Count : 0;
            if (count == 0 || index < 0 || index >= count) return center;
            float radius = Mathf.Lerp(48f, maxRadius, count <= 1 ? 1f : (float)(index + 1) / count);
            ulong h = UniverseIds.Hash64("RBU:ORBIT:" + (planets[index].PlanetId ?? string.Empty));
            float jitter = (float)(h % 41UL) - 20f;
            float phase = (360f / Mathf.Max(1, count)) * index + jitter + (float)((h >> 8) % 15UL);
            float angle = phase + OrbitTime * PlanetOrbitSpeed(planets[index].PlanetId, index, count);
            return center + DegreeVector(angle, radius);
        }

        /// <summary>
        /// v7.14: absolute screen position of a moon exactly as Draw places it.
        /// Reuses the very same orbit/jitter/phase formulas so the transition
        /// route endpoint can land on the moon rather than its parent planet.
        /// </summary>
        internal static Vector2 MoonPosition(Rect rect, IList<PlanetProfile> planets,
            int planetIndex, int moonIndex)
        {
            Vector2 planet = PlanetPosition(rect, planets, planetIndex);
            int count = planets != null ? planets.Count : 0;
            if (count == 0 || planetIndex < 0 || planetIndex >= count || moonIndex < 0) return planet;
            PlanetProfile profile = planets[planetIndex];
            if (profile == null || moonIndex >= profile.MoonCount) return planet;

            ulong h = OrbitHash(profile.PlanetId, planetIndex);
            float jitter = (float)(h % 41UL) - 20f;
            float phase = (360f / Mathf.Max(1, count)) * planetIndex + jitter + (float)((h >> 8) % 15UL);
            float angle = phase + OrbitTime * PlanetOrbitSpeed(profile.PlanetId, planetIndex, count);
            float size = IconRadius(profile.PlanetSizeClass, profile.PlanetRadius);
            float moonAngle = angle + MoonPhase(h, moonIndex) + OrbitTime * MoonOrbitSpeed(h, moonIndex);
            float moonDist = size + 13f + moonIndex * 6f;
            return planet + DegreeVector(moonAngle, moonDist);
        }

        /// <summary>
        /// v7.14: resolve a stored planet id ("P-...") or moon id ("M-...")
        /// into the on-screen position of that exact body. An interstellar jump
        /// to a moon used to fall through to the parent's planet index.
        /// </summary>
        internal static Vector2 BodyPosition(Rect rect, string systemId,
            IList<PlanetProfile> planets, string bodyId)
        {
            int count = planets != null ? planets.Count : 0;
            for (int i = 0; i < count; i++)
            {
                PlanetProfile profile = planets[i];
                if (profile == null) continue;
                if (string.Equals(profile.PlanetId, bodyId, StringComparison.Ordinal))
                    return PlanetPosition(rect, planets, i);
                for (int m = 0; m < profile.MoonCount; m++)
                {
                    string moonId = UniverseIds.MoonId(UniverseIds.PlanetSeed(systemId, i), m);
                    if (string.Equals(moonId, bodyId, StringComparison.Ordinal))
                        return MoonPosition(rect, planets, i, m);
                }
            }
            return PlanetPosition(rect, planets, 0);
        }
    }
}
