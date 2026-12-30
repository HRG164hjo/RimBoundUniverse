using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    /// <summary>
    /// Shared visual language for RBU windows: deep-space panels, hairline
    /// frames, accent bars, badges and the procedural starfield used behind
    /// star maps. All textures are generated once and cached; GUI color, font
    /// anchor and word-wrap state are always restored by the helpers.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class RBUTheme
    {
        public static readonly Color SpaceTop = new Color(0.036f, 0.064f, 0.118f, 1f);
        public static readonly Color SpaceMid = new Color(0.016f, 0.028f, 0.058f, 1f);
        public static readonly Color SpaceBottom = new Color(0.008f, 0.013f, 0.026f, 1f);

        public static readonly Color PanelFill = new Color(0.043f, 0.062f, 0.098f, 0.94f);
        public static readonly Color PanelFillAlt = new Color(0.056f, 0.082f, 0.126f, 0.95f);
        public static readonly Color PanelHover = new Color(0.086f, 0.128f, 0.184f, 0.96f);
        public static readonly Color RowFill = new Color(1f, 1f, 1f, 0.026f);
        public static readonly Color RowAltFill = new Color(1f, 1f, 1f, 0.052f);
        public static readonly Color SelectedFill = new Color(0.095f, 0.166f, 0.232f, 0.96f);
        public static readonly Color DisabledFill = new Color(0.038f, 0.048f, 0.068f, 0.85f);

        public static readonly Color Border = new Color(0.42f, 0.64f, 0.76f, 0.34f);
        public static readonly Color BorderSoft = new Color(1f, 1f, 1f, 0.075f);
        public static readonly Color BorderStrong = new Color(0.55f, 0.84f, 0.94f, 0.72f);

        public static readonly Color Accent = new Color(0.47f, 0.83f, 0.93f, 1f);
        public static readonly Color AccentGold = new Color(0.93f, 0.78f, 0.45f, 1f);
        public static readonly Color TextPrimary = new Color(0.91f, 0.94f, 0.97f, 1f);
        public static readonly Color TextSecondary = new Color(0.64f, 0.71f, 0.80f, 1f);
        public static readonly Color TextMuted = new Color(0.47f, 0.54f, 0.64f, 1f);
        public static readonly Color TextDim = new Color(0.34f, 0.39f, 0.47f, 1f);
        public static readonly Color Warning = new Color(0.96f, 0.75f, 0.40f, 1f);
        public static readonly Color Danger = new Color(0.93f, 0.47f, 0.43f, 1f);
        public static readonly Color Success = new Color(0.54f, 0.85f, 0.64f, 1f);

        private static readonly Color PrimaryFill = new Color(0.095f, 0.286f, 0.360f, 0.97f);
        private static readonly Color PrimaryHover = new Color(0.135f, 0.404f, 0.500f, 1f);
        private static readonly Color SecondaryFill = new Color(0.064f, 0.090f, 0.136f, 0.94f);

        private static Texture2D white;
        private static Texture2D gradient;
        private static Texture2D starTile;
        private static Texture2D nebula;
        private static Texture2D vignette;
        private static Texture2D glow;
        private static Texture2D disc;
        private static readonly Dictionary<int, Texture2D> ringCache = new Dictionary<int, Texture2D>();
        private const int RingCacheLimit = 64;

        private static Texture2D White
        {
            get
            {
                if (white == null)
                {
                    white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    white.SetPixel(0, 0, Color.white);
                    white.filterMode = FilterMode.Point;
                    white.wrapMode = TextureWrapMode.Clamp;
                    white.Apply();
                    white.hideFlags = HideFlags.HideAndDontSave;
                }
                return white;
            }
        }

        private static Texture2D GradientTex
        {
            get
            {
                if (gradient != null) return gradient;
                const int h = 64;
                gradient = new Texture2D(1, h, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[h];
                for (int y = 0; y < h; y++)
                {
                    float t = y / (float)(h - 1);
                    Color c = t < 0.5f
                        ? Color.Lerp(SpaceBottom, SpaceMid, t * 2f)
                        : Color.Lerp(SpaceMid, SpaceTop, (t - 0.5f) * 2f);
                    c.a = 1f;
                    pixels[y] = c;
                }
                gradient.SetPixels(pixels);
                gradient.filterMode = FilterMode.Bilinear;
                gradient.wrapMode = TextureWrapMode.Clamp;
                gradient.Apply();
                gradient.hideFlags = HideFlags.HideAndDontSave;
                return gradient;
            }
        }

        private static Texture2D StarTileTex
        {
            get
            {
                if (starTile != null) return starTile;
                const int size = 512;
                starTile = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color32[] pixels = new Color32[size * size];
                System.Random rng = new System.Random(0x5242554E);
                for (int i = 0; i < 920; i++)
                {
                    int x = rng.Next(1, size - 2);
                    int y = rng.Next(1, size - 2);
                    double roll = rng.NextDouble();
                    float brightness = (float)Math.Pow(roll, 1.8);
                    byte alpha = (byte)(26 + 150 * brightness);
                    Color tint;
                    int kind = rng.Next(5);
                    if (kind == 0) tint = new Color(1f, 0.90f, 0.76f);
                    else if (kind == 1) tint = new Color(0.76f, 0.87f, 1f);
                    else tint = Color.white;
                    byte r = (byte)(tint.r * 255f);
                    byte g = (byte)(tint.g * 255f);
                    byte b = (byte)(tint.b * 255f);
                    pixels[y * size + x] = new Color32(r, g, b, alpha);
                    if (brightness > 0.55f)
                    {
                        byte soft = (byte)(alpha * 0.45f);
                        pixels[y * size + x + 1] = new Color32(r, g, b, soft);
                        pixels[y * size + x - 1] = new Color32(r, g, b, soft);
                        pixels[(y + 1) * size + x] = new Color32(r, g, b, soft);
                        pixels[(y - 1) * size + x] = new Color32(r, g, b, soft);
                    }
                }
                starTile.SetPixels32(pixels);
                starTile.filterMode = FilterMode.Bilinear;
                starTile.wrapMode = TextureWrapMode.Repeat;
                starTile.Apply();
                starTile.hideFlags = HideFlags.HideAndDontSave;
                return starTile;
            }
        }

        private static Texture2D NebulaTex
        {
            get
            {
                if (nebula != null) return nebula;
                const int size = 96;
                nebula = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[size * size];
                float half = size * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f - half) / half;
                        float dy = (y + 0.5f - half) / half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d >= 1f)
                        {
                            pixels[y * size + x] = new Color(1f, 1f, 1f, 0f);
                            continue;
                        }
                        float falloff = 1f - d;
                        float a = falloff * falloff * (3f - 2f * falloff);
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                nebula.SetPixels(pixels);
                nebula.filterMode = FilterMode.Bilinear;
                nebula.wrapMode = TextureWrapMode.Clamp;
                nebula.Apply();
                nebula.hideFlags = HideFlags.HideAndDontSave;
                return nebula;
            }
        }

        private static Texture2D VignetteTex
        {
            get
            {
                if (vignette != null) return vignette;
                const int size = 128;
                vignette = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[size * size];
                float half = size * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f - half) / half;
                        float dy = (y + 0.5f - half) / half;
                        float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 1.41421356f);
                        float edge = Mathf.Clamp01((d - 0.32f) / 0.68f);
                        float a = Mathf.Pow(edge, 1.7f) * 0.82f;
                        pixels[y * size + x] = new Color(0f, 0f, 0f, a);
                    }
                }
                vignette.SetPixels(pixels);
                vignette.filterMode = FilterMode.Bilinear;
                vignette.wrapMode = TextureWrapMode.Clamp;
                vignette.Apply();
                vignette.hideFlags = HideFlags.HideAndDontSave;
                return vignette;
            }
        }

        private static Texture2D GlowTex
        {
            get
            {
                if (glow != null) return glow;
                const int size = 96;
                glow = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[size * size];
                float half = size * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f - half) / half;
                        float dy = (y + 0.5f - half) / half;
                        float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                        float a = d >= 1f ? 0f : Mathf.Pow(1f - d, 2.1f);
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                glow.SetPixels(pixels);
                glow.filterMode = FilterMode.Bilinear;
                glow.wrapMode = TextureWrapMode.Clamp;
                glow.Apply();
                glow.hideFlags = HideFlags.HideAndDontSave;
                return glow;
            }
        }

        private static Texture2D DiscTex
        {
            get
            {
                if (disc != null) return disc;
                const int size = 64;
                disc = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[size * size];
                float half = size * 0.5f;
                float radius = half - 1f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x + 0.5f - half;
                        float dy = y + 0.5f - half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(radius - d + 0.5f);
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                disc.SetPixels(pixels);
                disc.filterMode = FilterMode.Bilinear;
                disc.wrapMode = TextureWrapMode.Clamp;
                disc.Apply();
                disc.hideFlags = HideFlags.HideAndDontSave;
                return disc;
            }
        }

        private static Texture2D RingTex(int pixelRadius)
        {
            Texture2D tex;
            if (ringCache.TryGetValue(pixelRadius, out tex)) return tex;
            int size = pixelRadius * 2 + 4;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            Color32 clear = new Color32(255, 255, 255, 0);
            float center = size * 0.5f;
            float ringRadius = pixelRadius + 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1.15f - Mathf.Abs(d - ringRadius));
                    pixels[y * size + x] = alpha > 0f
                        ? new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f))
                        : clear;
                }
            }
            if (ringCache.Count >= RingCacheLimit) ringCache.Clear();
            tex.SetPixels32(pixels);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            ringCache[pixelRadius] = tex;
            return tex;
        }

        private static float Hash01(int seed, int salt)
        {
            unchecked
            {
                uint h = (uint)(seed * 374761393 + salt * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        public static void Fill(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f || color.a <= 0f) return;
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, White);
            GUI.color = previous;
        }

        public static void DrawFrame(Rect rect, Color color, float thickness = 1f)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Fill(new Rect(rect.x, rect.y, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.y + thickness, thickness, rect.height - thickness * 2f), color);
            Fill(new Rect(rect.xMax - thickness, rect.y + thickness, thickness, rect.height - thickness * 2f), color);
        }

        private static void DrawCornerTicks(Rect rect, Color color, float length = 12f, float thickness = 2f)
        {
            if (rect.width < length * 2f || rect.height < length * 2f) return;
            Fill(new Rect(rect.x, rect.y, length, thickness), color);
            Fill(new Rect(rect.x, rect.y, thickness, length), color);
            Fill(new Rect(rect.xMax - length, rect.y, length, thickness), color);
            Fill(new Rect(rect.xMax - thickness, rect.y, thickness, length), color);
            Fill(new Rect(rect.x, rect.yMax - thickness, length, thickness), color);
            Fill(new Rect(rect.x, rect.yMax - length, thickness, length), color);
            Fill(new Rect(rect.xMax - length, rect.yMax - thickness, length, thickness), color);
            Fill(new Rect(rect.xMax - thickness, rect.yMax - length, thickness, length), color);
        }

        public static void DrawPanel(Rect rect, Color? accent = null, bool elevated = false)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Fill(rect, elevated ? PanelFillAlt : PanelFill);
            Fill(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 1f), new Color(1f, 1f, 1f, 0.06f));
            if (accent.HasValue)
                Fill(new Rect(rect.x, rect.y + 1f, 2f, rect.height - 2f), accent.Value);
            DrawFrame(rect, Border);
        }

        public static void DrawDivider(Rect rect, Color? color = null)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, 1f), color ?? BorderSoft);
        }

        public static void DrawSpaceBackdrop(Rect rect, int seed, Vector2 parallax)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Color previous = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(rect, GradientTex);

            float blob = Mathf.Max(rect.width, rect.height) * 0.95f;
            float nx1 = rect.x + rect.width * Mathf.Lerp(0.16f, 0.84f, Hash01(seed, 1));
            float ny1 = rect.y + rect.height * Mathf.Lerp(0.16f, 0.84f, Hash01(seed, 2));
            GUI.color = new Color(0.15f, 0.41f, 0.62f, 0.24f);
            GUI.DrawTexture(new Rect(nx1 - blob * 0.5f, ny1 - blob * 0.5f, blob, blob), NebulaTex);

            float blob2 = blob * 0.72f;
            float nx2 = rect.x + rect.width * Mathf.Lerp(0.16f, 0.84f, Hash01(seed, 3));
            float ny2 = rect.y + rect.height * Mathf.Lerp(0.16f, 0.84f, Hash01(seed, 4));
            GUI.color = new Color(0.42f, 0.25f, 0.58f, 0.17f);
            GUI.DrawTexture(new Rect(nx2 - blob2 * 0.5f, ny2 - blob2 * 0.5f, blob2, blob2), NebulaTex);

            const float tile = 512f;
            float ox = Mathf.Repeat(parallax.x / tile + Hash01(seed, 5), 1f);
            float oy = Mathf.Repeat(parallax.y / tile + Hash01(seed, 6), 1f);
            GUI.color = new Color(1f, 1f, 1f, 0.92f);
            GUI.DrawTextureWithTexCoords(rect, StarTileTex,
                new Rect(ox, oy, rect.width / tile, rect.height / tile));

            GUI.color = Color.white;
            GUI.DrawTexture(rect, VignetteTex);
            GUI.color = previous;

            DrawFrame(rect, new Color(Border.r, Border.g, Border.b, 0.55f));
            DrawCornerTicks(rect, new Color(Accent.r, Accent.g, Accent.b, 0.55f));
        }

        public static void DrawGlow(Vector2 center, float radius, Color color)
        {
            if (radius <= 0.5f || color.a <= 0f) return;
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), GlowTex);
            GUI.color = previous;
        }

        public static void DrawDisc(Vector2 center, float radius, Color color)
        {
            if (radius <= 0.5f || color.a <= 0f) return;
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), DiscTex);
            GUI.color = previous;
        }

        public static void DrawRing(Vector2 center, float radius, Color color)
        {
            if (radius <= 1f || color.a <= 0f) return;
            int pixelRadius = Mathf.Max(2, Mathf.RoundToInt(radius));
            Texture2D ring = RingTex(pixelRadius);
            float size = pixelRadius * 2f + 4f;
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), ring);
            GUI.color = previous;
        }

        public static void DrawLabel(Rect rect, string text, Color color,
            GameFont font = GameFont.Small, TextAnchor anchor = TextAnchor.MiddleLeft, bool singleLine = false)
        {
            if (string.IsNullOrEmpty(text) || rect.width <= 0f || rect.height <= 0f) return;
            Color previousColor = GUI.color;
            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;
            bool previousWrap = Text.WordWrap;
            GUI.color = color;
            Text.Font = font;
            Text.Anchor = anchor;
            if (singleLine)
            {
                Text.WordWrap = false;
                Widgets.LabelEllipses(rect, text);
            }
            else
            {
                Text.WordWrap = true;
                Widgets.Label(rect, text);
            }
            GUI.color = previousColor;
            Text.Font = previousFont;
            Text.Anchor = previousAnchor;
            Text.WordWrap = previousWrap;
        }

        public static void DrawLabelShadow(Rect rect, string text, Color color,
            GameFont font = GameFont.Tiny, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            DrawLabel(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height),
                text, new Color(0f, 0f, 0f, 0.8f), font, anchor, true);
            DrawLabel(rect, text, color, font, anchor, true);
        }

        public static float LabelHeight(string text, float width, GameFont font = GameFont.Small)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            GameFont previousFont = Text.Font;
            bool previousWrap = Text.WordWrap;
            Text.Font = font;
            Text.WordWrap = true;
            float height = Text.CalcHeight(text, Mathf.Max(10f, width));
            Text.Font = previousFont;
            Text.WordWrap = previousWrap;
            return height;
        }

        public static float BadgeWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            GameFont previousFont = Text.Font;
            bool previousWrap = Text.WordWrap;
            Text.Font = GameFont.Tiny;
            Text.WordWrap = false;
            float width = Text.CalcSize(text).x + 14f;
            Text.Font = previousFont;
            Text.WordWrap = previousWrap;
            return width;
        }

        public static void DrawBadge(Rect rect, string text, Color color, bool filled = false)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Fill(rect, filled
                ? new Color(color.r, color.g, color.b, 0.92f)
                : new Color(color.r, color.g, color.b, 0.16f));
            DrawFrame(rect, new Color(color.r, color.g, color.b, filled ? 0.95f : 0.55f));
            DrawLabel(rect, text, filled ? new Color(0.03f, 0.05f, 0.08f, 1f) : color,
                GameFont.Tiny, TextAnchor.MiddleCenter, true);
        }

        public static void DrawSectionHeader(Rect rect, string title, string subtitle = null, Color? accent = null)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Color bar = accent ?? Accent;
            float barHeight = Mathf.Min(16f, rect.height - 6f);
            Fill(new Rect(rect.x, rect.y + (rect.height - barHeight) * 0.5f, 3f, barHeight), bar);
            float subtitleWidth = 0f;
            if (!string.IsNullOrEmpty(subtitle))
                subtitleWidth = Mathf.Min(rect.width * 0.5f, 240f);
            DrawLabel(new Rect(rect.x + 10f, rect.y, rect.width - subtitleWidth - 12f, rect.height),
                title, TextPrimary, GameFont.Medium, TextAnchor.MiddleLeft, true);
            if (!string.IsNullOrEmpty(subtitle))
                DrawLabel(new Rect(rect.xMax - subtitleWidth, rect.y + 2f, subtitleWidth, rect.height - 4f),
                    subtitle, TextSecondary, GameFont.Small, TextAnchor.MiddleRight, true);
        }

        public static bool DrawButton(Rect rect, string label, bool primary = false, bool enabled = true)
        {
            bool interactive = enabled && GUI.enabled;
            bool hovered = interactive && Mouse.IsOver(rect);
            Color fill;
            if (!interactive) fill = DisabledFill;
            else if (primary) fill = hovered ? PrimaryHover : PrimaryFill;
            else fill = hovered ? PanelHover : SecondaryFill;
            Fill(rect, fill);
            Fill(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 1f),
                new Color(1f, 1f, 1f, primary ? 0.14f : 0.07f));
            Color border = primary
                ? (hovered ? Accent : new Color(Accent.r, Accent.g, Accent.b, 0.72f))
                : (hovered ? BorderStrong : Border);
            DrawFrame(rect, border);
            Color textColor = !interactive ? TextDim : (primary ? new Color(0.92f, 0.98f, 1f, 1f) : TextPrimary);
            DrawLabel(rect, label, textColor, GameFont.Small, TextAnchor.MiddleCenter, true);
            if (!interactive) return false;
            return Widgets.ButtonInvisible(rect);
        }

        public static void DrawInfoTile(Rect rect, string caption, string value, Color accent)
        {
            DrawPanel(rect, accent);
            DrawLabel(new Rect(rect.x + 12f, rect.y + 5f, rect.width - 22f, 16f),
                caption, TextSecondary, GameFont.Tiny, TextAnchor.UpperLeft, true);
            DrawLabel(new Rect(rect.x + 12f, rect.y + 19f, rect.width - 22f, rect.height - 23f),
                value, TextPrimary, GameFont.Medium, TextAnchor.MiddleLeft, true);
        }

        public static void DrawKeyValueRow(Rect rect, string key, string value, bool alt = false,
            bool mutedValue = false)
        {
            if (alt) Fill(rect, RowAltFill);
            float keyWidth = Mathf.Clamp(rect.width * 0.40f, 78f, 150f);
            DrawLabel(new Rect(rect.x + 6f, rect.y, keyWidth - 6f, rect.height),
                key, TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
            DrawLabel(new Rect(rect.x + keyWidth + 4f, rect.y, rect.width - keyWidth - 10f, rect.height),
                value, mutedValue ? TextMuted : TextPrimary, GameFont.Small, TextAnchor.MiddleLeft, true);
        }

        public static void DrawStatList(Rect view, ref Vector2 scroll, IList<string> lines, string mutedTail = null)
        {
            if (view.width <= 0f || view.height <= 0f) return;
            float width = view.width - 16f;
            float textWidth = width - 18f;
            float contentHeight = 4f;
            for (int i = 0; i < lines.Count; i++)
                contentHeight += RowHeight(lines[i], textWidth);
            if (!string.IsNullOrEmpty(mutedTail))
                contentHeight += Mathf.Max(18f, LabelHeight(mutedTail, width - 6f, GameFont.Tiny)) + 8f;
            Widgets.BeginScrollView(view, ref scroll, new Rect(0f, 0f, width, Mathf.Max(view.height, contentHeight)));
            float y = 2f;
            for (int i = 0; i < lines.Count; i++)
            {
                float h = RowHeight(lines[i], textWidth);
                Rect row = new Rect(0f, y, width, h);
                if ((i & 1) == 1) Fill(row, RowAltFill);
                Fill(new Rect(5f, y + 9f, 3f, 3f), new Color(Accent.r, Accent.g, Accent.b, 0.55f));
                DrawLabel(new Rect(14f, y + 1f, width - 16f, h), lines[i], TextPrimary, GameFont.Small,
                    TextAnchor.UpperLeft);
                y += h;
            }
            if (!string.IsNullOrEmpty(mutedTail))
            {
                float h = LabelHeight(mutedTail, width - 6f, GameFont.Tiny);
                DrawLabel(new Rect(3f, y + 6f, width - 6f, h + 2f), mutedTail, TextMuted, GameFont.Tiny,
                    TextAnchor.UpperLeft);
            }
            Widgets.EndScrollView();
        }

        private static float RowHeight(string text, float width)
        {
            return Mathf.Max(22f, LabelHeight(text, width, GameFont.Small) + 2f);
        }

        public static float TipHeight(string text, float width)
        {
            return Mathf.Max(36f, LabelHeight(text, Mathf.Max(40f, width - 32f)) + 18f);
        }

        public static void DrawTipPanel(Rect rect, string text)
        {
            DrawPanel(rect, new Color(Accent.r, Accent.g, Accent.b, 0.7f));
            DrawLabel(new Rect(rect.x + 14f, rect.y + 7f, rect.width - 24f, rect.height - 12f),
                text, TextSecondary, GameFont.Small, TextAnchor.UpperLeft);
        }

        public static void DrawRowBackground(Rect rect, bool selected, bool hovered, bool enabled,
            Color accent, bool alt = false)
        {
            Color fill;
            if (selected) fill = SelectedFill;
            else if (!enabled) fill = DisabledFill;
            else if (hovered) fill = PanelHover;
            else fill = alt ? RowAltFill : RowFill;
            Fill(rect, fill);
            if (selected)
                Fill(new Rect(rect.x, rect.y, 3f, rect.height), accent);
            else
                Fill(new Rect(rect.x, rect.y, 2f, rect.height),
                    enabled
                        ? new Color(accent.r, accent.g, accent.b, hovered ? 0.6f : 0.24f)
                        : new Color(1f, 1f, 1f, 0.05f));
            if (selected || hovered)
                DrawFrame(rect, new Color(accent.r, accent.g, accent.b, selected ? 0.5f : 0.3f));
            else
                Fill(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(1f, 1f, 1f, 0.04f));
        }

        public static void DrawFactionBadge(Rect rect, FactionDef def, bool dimmed = false)
        {
            if (def == null || rect.width <= 2f || rect.height <= 2f) return;
            Vector2 center = new Vector2(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f);
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
            Color color = def.DefaultColor;
            DrawGlow(center, radius * 1.55f, new Color(color.r, color.g, color.b, dimmed ? 0.08f : 0.22f));
            DrawDisc(center, radius, new Color(0.02f, 0.03f, 0.05f, dimmed ? 0.7f : 0.92f));
            DrawRing(center, radius - 0.5f, new Color(1f, 1f, 1f, dimmed ? 0.07f : 0.14f));
            Color previous = GUI.color;
            GUI.color = dimmed ? new Color(0.46f, 0.46f, 0.46f, 1f) : color;
            float iconSize = radius * 1.55f;
            Widgets.DrawTextureFitted(new Rect(center.x - iconSize * 0.5f, center.y - iconSize * 0.5f,
                iconSize, iconSize), def.FactionIcon, 1f);
            GUI.color = previous;
        }
    }
}
