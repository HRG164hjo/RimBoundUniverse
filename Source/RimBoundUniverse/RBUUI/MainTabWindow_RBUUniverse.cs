using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    public sealed class MainTabWindow_RBUUniverse : MainTabWindow
    {
        private const float RowHeight = 36f;
        private const float RowStep = 40f;
        private Vector2 layerScroll;
        private string systemCacheKey;
        private string cachedTargetSystem = string.Empty;
        private int cachedSystemX;
        private int cachedSystemY;
        private readonly List<PlanetProfile> cachedPlanets = new List<PlanetProfile>();
        public override Vector2 RequestedTabSize => new Vector2(1080f, 600f);
        public override void DoWindowContents(Rect inRect)
        {
            float x = inRect.x;
            float y = inRect.y;
            float width = inRect.width;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;

            RBUTheme.Fill(new Rect(x, y + 4f, 3f, 24f), RBUTheme.Accent);
            RBUTheme.DrawLabel(new Rect(x + 12f, y, width - 300f, 32f), RBUText.T("Tab_Title"),
                RBUTheme.TextPrimary, GameFont.Medium, TextAnchor.MiddleLeft, true);
            if (anchor != null && !string.IsNullOrEmpty(anchor.UniverseId))
                RBUTheme.DrawLabel(new Rect(x + width - 290f, y + 4f, 290f, 24f),
                    RBUText.T("Map_Universe", anchor.UniverseId), RBUTheme.TextSecondary, GameFont.Tiny,
                    TextAnchor.MiddleRight, true);
            y += 38f;
            RBUTheme.DrawDivider(new Rect(x, y, width, 1f));
            y += 10f;

            List<PlanetLayer> layers = CollectLayers();
            string layersTitle = layers.Count > 1
                ? RBUText.T("Tab_Layers", layers.Count)
                : RBUText.T("Create_PlanetLayers");
            string tip = RBUText.T("Tab_Tip");
            float contentTop = y;
            float contentBottom = inRect.yMax;
            float contentHeight = Mathf.Max(120f, contentBottom - contentTop);

            if (anchor != null)
            {
                string systemName = anchor.System != null && !string.IsNullOrEmpty(anchor.System.Name)
                    ? anchor.System.Name
                    : RBUNames.SystemName(anchor.SystemId);
                string planetName = anchor.Planet != null && !string.IsNullOrEmpty(anchor.Planet.DisplayName)
                    ? anchor.Planet.DisplayName
                    : RBUNames.PlanetName(systemName, anchor.ActivePlanetIndex);

                float sidebarWidth = Mathf.Clamp(width * 0.29f, 230f, 310f);
                const float columnGap = 14f;
                float leftWidth = Mathf.Max(200f, width - sidebarWidth - columnGap);
                float leftX = x;
                float sidebarX = x + leftWidth + columnGap;

                RBUTheme.Fill(new Rect(leftX, contentTop + 5f, 3f, 10f), RBUTheme.Accent);
                RBUTheme.DrawLabel(new Rect(leftX + 10f, contentTop, leftWidth - 10f, 20f),
                    RBUText.T("Tab_SystemMap", systemName), RBUTheme.TextSecondary, GameFont.Small,
                    TextAnchor.MiddleLeft, true);

                // 16:9 star map: as wide as the left column, or height-limited on
                // small windows, keeping the exact aspect ratio.
                float tipHeight = RBUTheme.TipHeight(tip, leftWidth);
                float maxMapHeight = Mathf.Max(120f, contentHeight - 24f - 10f - tipHeight);
                float mapHeight = Mathf.Min(leftWidth * 9f / 16f, maxMapHeight);
                float mapWidth = mapHeight * 16f / 9f;
                float mapX = leftX + (leftWidth - mapWidth) * 0.5f;
                float mapY = contentTop + 24f;
                if (!string.IsNullOrEmpty(anchor.UniverseId))
                {
                    EnsureSystemCache(anchor);
                    Rect mapRect = new Rect(mapX, mapY, mapWidth, mapHeight);
                    int currentPlanet = CurrentPlanetIndex(anchor);
                    int currentMoon = CurrentMoonIndex(anchor);
                    RBUStarSystemView.Draw(mapRect, cachedTargetSystem, cachedPlanets, -1,
                        null, null, -1, false, currentPlanet, currentMoon);
                }
                float tipY = contentBottom - tipHeight;
                RBUTheme.DrawTipPanel(new Rect(leftX, tipY, leftWidth, tipHeight), tip);

                const float tileGap = 8f;
                const float tileHeight = 54f;
                RBUTheme.DrawInfoTile(new Rect(sidebarX, contentTop, sidebarWidth, tileHeight),
                    RBUText.T("Tab_CaptionSystem"), systemName, RBUTheme.AccentGold);
                RBUTheme.DrawInfoTile(new Rect(sidebarX, contentTop + tileHeight + tileGap,
                    sidebarWidth, tileHeight), RBUText.T("Tab_CaptionBody"), planetName, RBUTheme.Accent);
                float layersTop = contentTop + tileHeight * 2f + tileGap + 12f;
                RBUTheme.DrawSectionHeader(new Rect(sidebarX, layersTop, sidebarWidth, 28f),
                    layersTitle, null, RBUTheme.AccentGold);
                Rect listRect = new Rect(sidebarX, layersTop + 34f, sidebarWidth,
                    Mathf.Max(60f, contentBottom - layersTop - 34f));
                DrawLayerList(listRect, layers);
                return;
            }

            RBUTheme.DrawPanel(new Rect(x, contentTop, width, 40f), RBUTheme.Warning);
            RBUTheme.DrawLabel(new Rect(x + 12f, contentTop, width - 24f, 40f), RBUText.T("Tab_NoAnchor"),
                RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
            y = contentTop + 52f;
            RBUTheme.DrawSectionHeader(new Rect(x, y, width, 28f), layersTitle, null, RBUTheme.AccentGold);
            y += 34f;
            float tipHeightNoAnchor = RBUTheme.TipHeight(tip, width);
            float tipYNoAnchor = contentBottom - tipHeightNoAnchor;
            DrawLayerList(new Rect(x, y, width, Mathf.Max(40f, tipYNoAnchor - 8f - y)), layers);
            RBUTheme.DrawTipPanel(new Rect(x, tipYNoAnchor, width, tipHeightNoAnchor), tip);
        }

        private void DrawLayerList(Rect listRect, List<PlanetLayer> layers)
        {
            if (layers.Count == 0)
            {
                RBUTheme.DrawPanel(listRect);
                RBUTheme.DrawLabel(new Rect(listRect.x + 12f, listRect.y, listRect.width - 24f, 36f),
                    RBUText.T("Tab_NoLayers"), RBUTheme.TextSecondary, GameFont.Small,
                    TextAnchor.MiddleLeft, true);
                return;
            }
            float viewWidth = listRect.width - 18f;
            float contentHeight = Mathf.Max(listRect.height, layers.Count * RowStep);
            Widgets.BeginScrollView(listRect, ref layerScroll,
                new Rect(0f, 0f, viewWidth, contentHeight));
            for (int i = 0; i < layers.Count; i++)
            {
                PlanetLayer layer = layers[i];
                if (layer == null) continue;
                bool isCurrent = layer.IsSelected;
                AcceptanceReport report = isCurrent ? AcceptanceReport.WasAccepted : layer.CanSelectLayer();
                bool usable = report.Accepted && !isCurrent;
                Rect row = new Rect(0f, i * RowStep, viewWidth, RowHeight);
                bool hovered = usable && Mouse.IsOver(row);
                Color accent = isCurrent ? RBUTheme.AccentGold : RBUTheme.Accent;
                RBUTheme.DrawRowBackground(row, isCurrent, hovered, usable || isCurrent, accent, (i & 1) == 1);

                string tag = LayerTag(layer);
                string name = layer.Def != null && !string.IsNullOrEmpty(layer.Def.label)
                    ? layer.Def.label
                    : tag;
                string displayName = string.Equals(name, tag) ? name : RBUText.T("Tab_LayerTag", name, tag);
                Color titleColor = isCurrent || usable ? RBUTheme.TextPrimary : RBUTheme.TextDim;
                float reservedRight;
                if (isCurrent)
                {
                    string badgeText = RBUText.T("Tab_CurrentBadge");
                    float badgeWidth = RBUTheme.BadgeWidth(badgeText);
                    RBUTheme.DrawBadge(new Rect(row.xMax - badgeWidth - 8f, row.y + 9f, badgeWidth, 18f),
                        badgeText, RBUTheme.AccentGold, true);
                    reservedRight = badgeWidth + 16f;
                }
                else
                {
                    string countText = RBUText.T("Tab_TileCount", layer.TilesCount);
                    reservedRight = 106f;
                    RBUTheme.DrawLabel(new Rect(row.xMax - reservedRight, row.y, reservedRight - 10f, row.height),
                        countText, usable ? RBUTheme.TextSecondary : RBUTheme.TextDim, GameFont.Small,
                        TextAnchor.MiddleRight, true);
                    if (!usable)
                    {
                        string reason = report.Reason.NullOrEmpty()
                            ? RBUText.T("Tab_NotSelectable")
                            : report.Reason;
                        TooltipHandler.TipRegion(row, reason);
                    }
                }
                RBUTheme.DrawLabel(
                    new Rect(row.x + 12f, row.y, row.width - 12f - reservedRight - 8f, row.height),
                    displayName, titleColor, GameFont.Small, TextAnchor.MiddleLeft, true);
                if (usable && Widgets.ButtonInvisible(row))
                {
                    AcceptanceReport select = layer.CanSelectLayer();
                    if (select.Accepted)
                    {
                        PlanetLayer.Selected = layer;
                        Messages.Message(RBUText.T("Tab_Switched", LayerTag(layer)),
                            MessageTypeDefOf.NeutralEvent, false);
                    }
                    else
                    {
                        Messages.Message(RBUText.T("Tab_CannotSwitch",
                                select.Reason.NullOrEmpty() ? RBUText.T("Tab_NotSelectable") : select.Reason),
                            MessageTypeDefOf.RejectInput, false);
                    }
                }
            }
            Widgets.EndScrollView();
        }
        private void EnsureSystemCache(GameComponent_UniverseAnchor anchor)
        {
            string key = (anchor.UniverseId ?? string.Empty) + "|" + (anchor.SystemId ?? string.Empty) + "|" +
                         anchor.SystemX + "|" + anchor.SystemY;
            if (string.Equals(systemCacheKey, key, StringComparison.Ordinal)) return;
            systemCacheKey = key;
            SystemDocument document = UniverseStore.LoadSystem(anchor.UniverseId, anchor.SystemId);
            cachedSystemX = document != null ? document.X : anchor.SystemX;
            cachedSystemY = document != null ? document.Y : anchor.SystemY;
            string derived = UniverseIds.SystemId(anchor.UniverseId, cachedSystemX, cachedSystemY);
            cachedTargetSystem = string.IsNullOrEmpty(derived) ? (anchor.SystemId ?? string.Empty) : derived;
            cachedPlanets.Clear();
            int count = Math.Max(1, UniverseIds.PlanetCount(cachedTargetSystem));
            for (int i = 0; i < count; i++)
            {
                cachedPlanets.Add(StellarCatalog.DerivePlanet(anchor.UniverseId, cachedTargetSystem, i,
                    cachedSystemX, cachedSystemY));
            }
        }
        private int CurrentPlanetIndex(GameComponent_UniverseAnchor anchor)
        {
            if (anchor == null || cachedPlanets.Count == 0) return -1;
            int moonIndex = CurrentMoonIndex(anchor);
            if (moonIndex >= 0)
            {
                string moonId = !string.IsNullOrEmpty(anchor.ActiveMoonId) ? anchor.ActiveMoonId : anchor.ActivePlanetId;
                MoonDocument moonDoc = anchor.Moon;
                if (moonDoc != null && !string.IsNullOrEmpty(moonDoc.ParentPlanetId))
                {
                    for (int i = 0; i < cachedPlanets.Count; i++)
                    {
                        if (string.Equals(UniverseIds.PlanetId(cachedTargetSystem, i), moonDoc.ParentPlanetId,
                                StringComparison.Ordinal)) return i;
                    }
                }
                for (int i = 0; i < cachedPlanets.Count; i++)
                {
                    PlanetProfile profile = cachedPlanets[i];
                    if (profile == null || moonIndex >= profile.MoonCount) continue;
                    string id = UniverseIds.MoonId(UniverseIds.PlanetSeed(cachedTargetSystem, i), moonIndex);
                    if (string.Equals(id, moonId, StringComparison.Ordinal)) return i;
                }
            }
            for (int i = 0; i < cachedPlanets.Count; i++)
            {
                PlanetProfile profile = cachedPlanets[i];
                if (profile != null &&
                    string.Equals(profile.PlanetId, anchor.ActivePlanetId, StringComparison.Ordinal))
                    return i;
            }
            return Mathf.Clamp(anchor.ActivePlanetIndex, 0, cachedPlanets.Count - 1);
        }
        private static int CurrentMoonIndex(GameComponent_UniverseAnchor anchor)
        {
            if (anchor == null || anchor.ActiveMoonIndex < 0) return -1;
            if (!string.IsNullOrEmpty(anchor.ActiveMoonId)) return anchor.ActiveMoonIndex;
            return !string.IsNullOrEmpty(anchor.ActivePlanetId) &&
                   anchor.ActivePlanetId.StartsWith("M-", StringComparison.Ordinal)
                ? anchor.ActiveMoonIndex : -1;
        }
        private static List<PlanetLayer> CollectLayers()
        {
            List<PlanetLayer> result = new List<PlanetLayer>();
            WorldGrid grid = Find.WorldGrid;
            if (grid == null || grid.PlanetLayers == null) return result;
            List<PlanetLayer> all = new List<PlanetLayer>(grid.PlanetLayers.Values);
            all.Sort((a, b) => a.LayerID.CompareTo(b.LayerID));
            HashSet<int> seen = new HashSet<int>();
            Queue<PlanetLayer> queue = new Queue<PlanetLayer>();
            PlanetLayer surface = grid.Surface;
            if (surface != null)
            {
                queue.Enqueue(surface);
                seen.Add(surface.LayerID);
            }
            while (queue.Count > 0)
            {
                PlanetLayer current = queue.Dequeue();
                result.Add(current);
                foreach (KeyValuePair<PlanetLayer, PlanetLayerConnection> pair in current.Connections)
                {
                    PlanetLayer next = pair.Key;
                    if (next == null || next == current) continue;
                    if (seen.Add(next.LayerID)) queue.Enqueue(next);
                }
            }
            for (int i = 0; i < all.Count; i++)
            {
                PlanetLayer layer = all[i];
                if (layer == null || !seen.Add(layer.LayerID)) continue;
                result.Add(layer);
            }
            return result;
        }
        private static string LayerTag(PlanetLayer layer)
        {
            if (!string.IsNullOrEmpty(layer.ScenarioTag)) return layer.ScenarioTag;
            return layer.Def != null ? layer.Def.defName : "layer " + layer.LayerID;
        }
    }
}
