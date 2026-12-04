using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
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

        internal static void Draw(Rect rect, string systemId, IList<PlanetProfile> planets,
            int selectedIndex, Action<int> onSelect,
            Action<int, int> onSelectMoon = null, int selectedMoonIndex = -1)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.015f, 0.02f, 0.045f, 0.96f));

            Vector2 center = new Vector2(rect.center.x, rect.center.y + 6f);
            float maxRadius = Mathf.Min(rect.width, rect.height) * 0.41f;
            if (maxRadius < 40f) maxRadius = 40f;

            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.UpperCenter;
            Widgets.Label(new Rect(rect.x, rect.y + 8f, rect.width, 28f), RBUNames.SystemName(systemId));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            Color starColor = StarColor(systemId);
            DrawBodyIcon(center, 15f, Icon(StarIconPath(systemId)), starColor);

            int count = planets != null ? planets.Count : 0;
            for (int i = 0; i < count; i++)
            {
                float radius = Mathf.Lerp(48f, maxRadius, count <= 1 ? 1f : (float)(i + 1) / count);
                DrawOrbit(center, radius);

                ulong h = UniverseIds.Hash64("RBU:ORBIT:" + (planets[i].PlanetId ?? string.Empty));
                float jitter = (float)(h % 41UL) - 20f;
                float angle = (360f / Mathf.Max(1, count)) * i + jitter + (float)((h >> 8) % 15UL);
                Vector2 pos = center + DegreeVector(angle, radius);

                Color planetColor = PlanetColor(planets[i]);
                // v3.9: icon radius follows the named size tier so the star map
                // matches Small/Medium/Large/Huge. Legacy profiles use the
                // physical-radius mapping from v3.5.
                float size = IconRadius(planets[i].PlanetSizeClass, planets[i].PlanetRadius);

                DrawBodyIcon(pos, size, WorldIcon(planets[i].WorldTypeDefName), planetColor);

                // v4.4: draw the reticle above the body icon, not behind it.
                if (i == selectedIndex) DrawSelectionReticle(pos);

                if (planets[i].MoonCount > 0)
                {
                    for (int m = 0; m < planets[i].MoonCount; m++)
                    {
                        float moonAngle = angle + 28f + m * 42f;
                        float moonDist = size + 13f + m * 6f;
                        Vector2 moonPos = pos + DegreeVector(moonAngle, moonDist);
                        DrawBodyIcon(moonPos, MoonIconRadius(planets[i].Index, m),
                            WorldIcon(MoonWorldType(systemId, planets[i].Index, m)), new Color(0.75f, 0.75f, 0.78f));
                        if (i == selectedIndex && m == selectedMoonIndex) DrawSelectionReticle(moonPos);
                        if (onSelectMoon != null &&
                            Widgets.ButtonInvisible(new Rect(moonPos.x - 6f, moonPos.y - 6f, 12f, 12f)))
                        {
                            onSelectMoon(i, m);
                        }
                    }
                }

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(pos.x - 22f, pos.y + size + 2f, 44f, 16f), RBUNames.ToRoman(i + 1));
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                Rect hit = new Rect(pos.x - size - 6f, pos.y - size - 6f, (size + 6f) * 2f, (size + 6f) * 2f);
                if (Widgets.ButtonInvisible(hit) && onSelect != null) onSelect(i);
            }
        }

        /// <summary>
        /// v4.8: universe-level view modelled on Starbound's galaxy map. Stars
        /// are scattered (not a rigid grid) using deterministic per-coordinate
        /// jitter + occupancy derived from the system seed, so scrolling never
        /// changes a system's identity or its visual position. Each coordinate
        /// still maps to one screen slot, which keeps click/jump deterministic.
        /// A single click focuses a star (reticle follows); the page turns a
        /// double click or the Zoom-in button into navigation. Stars use the
        /// StarType tiny icon. Coordinates outside +/-UniverseCoordinateLimit
        /// are left blank (the universe edge).
        /// </summary>
        internal const float UniverseCell = 64f;
        /// <summary>v4.8 legacy default boundary; the active value comes from
        /// the universe document (v4.9) or UniverseSettings for new universes.</summary>
        internal const int UniverseCoordinateLimit = UniverseSettings.DefaultCoordinateLimit;

        internal static void DrawUniverse(Rect rect, string universeId, int centerX, int centerY,
            Vector2 pan, Action<int, int> onFocus, int focusX, int focusY,
            int coordinateLimit, float starOccupancy)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.015f, 0.02f, 0.045f, 0.96f));

            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.UpperCenter;
            Widgets.Label(new Rect(rect.x, rect.y + 8f, rect.width, 28f),
                "Universe map - drag to pan, click to select, double-click to enter");
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            // v4.9: clamp all map content to the black pane so dragging never
            // leaks jittered/brightening stars outside the window.
            Rect map = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            GUI.BeginGroup(map);
            try
            {
                int cols = Mathf.Max(1, Mathf.FloorToInt(map.width / UniverseCell)) + 2;
                int rows = Mathf.Max(1, Mathf.FloorToInt(map.height / UniverseCell)) + 2;
                Vector2 origin = new Vector2(map.width * 0.5f, map.height * 0.5f);

                int baseX = centerX + Mathf.RoundToInt(pan.x);
                int baseY = centerY + Mathf.RoundToInt(pan.y);
                int occupancyPermille = Mathf.Clamp(Mathf.RoundToInt(starOccupancy * 1000f), 0, 1000);

                // v5.0: 0.25 Hz breathing (2*PI*0.25 rad/s) scale + alpha
                // oscillation. A deterministic phase offset keeps it organic.
                const float breathOmega = 6.28318f * 0.25f;

                for (int gy = 0; gy < rows; gy++)
                {
                    for (int gx = 0; gx < cols; gx++)
                    {
                        int wx = baseX + gx - cols / 2;
                        int wy = baseY + gy - rows / 2;
                        // v4.8/v4.9: beyond the per-universe boundary leave blank.
                        if (wx < -coordinateLimit || wx > coordinateLimit ||
                            wy < -coordinateLimit || wy > coordinateLimit) continue;

                        string sid = UniverseIds.SystemId(universeId, wx, wy);
                        ulong visual = UniverseIds.Hash64("RBU:UVIS:" + sid);
                        bool isFocus = wx == focusX && wy == focusY;
                        bool isCurrent = wx == centerX && wy == centerY;

                        // Occupancy from settings (permille); focus/home always drawn.
                        bool occupied = isFocus || isCurrent ||
                                        (visual % 1000UL) < (ulong)occupancyPermille;
                        if (!occupied) continue;

                        // Deterministic jitter within the slot (-0.36..0.36 cell).
                        float jx = ((float)((visual >> 8) % 1000UL) / 1000f - 0.5f) * UniverseCell * 0.72f;
                        float jy = ((float)((visual >> 18) % 1000UL) / 1000f - 0.5f) * UniverseCell * 0.72f;
                        Vector2 pos = new Vector2(
                            (gx - (cols - 1) * 0.5f) * UniverseCell + jx,
                            (gy - (rows - 1) * 0.5f) * UniverseCell + jy);

                        // v4.9: breathing - slow small scale + alpha oscillation.
                        float phase = (float)((visual >> 28) % 1000UL) / 1000f * 6.28318f;
                        float localPulse = Mathf.Sin(Time.realtimeSinceStartup * breathOmega + phase) * 0.5f + 0.5f;
                        float radius = 9f * (0.9f + 0.16f * localPulse);
                        float alpha = 0.78f + 0.22f * localPulse;
                        DrawBodyIcon(pos, radius, Icon(StarTinyIconPath(sid)), StarColor(sid), alpha);
                        if (isFocus) DrawSelectionReticle(pos);

                        Rect hit = new Rect(pos.x - UniverseCell * 0.5f, pos.y - UniverseCell * 0.5f,
                            UniverseCell, UniverseCell);
                        if (Widgets.ButtonInvisible(hit) && onFocus != null) onFocus(wx, wy);
                    }
                }
            }
            finally
            {
                GUI.EndGroup();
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
            try
            {
                return StellarCatalog.DeriveMoon(null, systemId, planetIndex, moonIndex).WorldTypeDefName;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static float IconRadius(string sizeClass, float radius)
        {
            switch (sizeClass)
            {
                case "Small": return 12f;
                case "Medium": return 16f;
                case "Large": return 20f;
                case "Huge": return 24f;
                default: return Mathf.Lerp(12f, 25f, Mathf.Clamp01((radius - 70f) / 60f));
            }
        }

        private static float MoonIconRadius(int planetIndex, int moonIndex)
        {
            MoonProfile profile = StellarCatalog.DeriveMoon(null, "RBU:ICON:" + planetIndex, planetIndex, moonIndex);
            switch (profile.SizeClass)
            {
                case "Small Moon": return 5f;
                case "Large Moon": return 7f;
                default: return 6f;
            }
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
            float alpha = 1f)
        {
            if (texture != null)
            {
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), texture);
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
    }
}
