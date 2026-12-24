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
        private const float RowHeight = 30f;
        private const float RowStep = 36f;
        private const float TipHeight = 48f;
        private const float MapCaptionHeight = 20f;
        private const float MapGap = 8f;
        private Vector2 layerScroll;
        private string systemCacheKey;
        private string cachedTargetSystem = string.Empty;
        private int cachedSystemX;
        private int cachedSystemY;
        private readonly List<PlanetProfile> cachedPlanets = new List<PlanetProfile>();
        public override Vector2 RequestedTabSize => new Vector2(700f, 600f);
        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), RBUText.T("Tab_Title"));
            Text.Font = GameFont.Small;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            float y = 34f;
            if (anchor != null)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Map_Universe", anchor.UniverseId));
                y += 24f;
                string systemName = anchor.System != null && !string.IsNullOrEmpty(anchor.System.Name)
                    ? anchor.System.Name
                    : RBUNames.SystemName(anchor.SystemId);
                string planetName = anchor.Planet != null && !string.IsNullOrEmpty(anchor.Planet.DisplayName)
                    ? anchor.Planet.DisplayName
                    : RBUNames.PlanetName(systemName, anchor.ActivePlanetIndex);
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Tab_SystemPlanet", systemName, planetName));
                y += 28f;
                if (!string.IsNullOrEmpty(anchor.UniverseId))
                {
                    DrawSystemMap(anchor, inRect, ref y);
                }
            }
            else
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Tab_NoAnchor"));
                y += 30f;
            }
            Text.Font = GameFont.Medium;
            List<PlanetLayer> layers = CollectLayers();
            Widgets.Label(new Rect(0f, y, inRect.width, 26f),
                layers.Count > 1 ? RBUText.T("Tab_Layers", layers.Count) : RBUText.T("Create_PlanetLayers"));
            Text.Font = GameFont.Small;
            y += 30f;
            if (layers.Count == 0)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Tab_NoLayers"));
                DrawTip(inRect);
                return;
            }
            Rect outRect = new Rect(0f, y, inRect.width, Mathf.Max(RowHeight + 8f, inRect.height - y - TipHeight - 4f));
            Rect viewRect = new Rect(0f, 0f, outRect.width - 20f, Mathf.Max(outRect.height, layers.Count * RowStep));
            Widgets.BeginScrollView(outRect, ref layerScroll, viewRect);
            float rowY = 0f;
            for (int i = 0; i < layers.Count; i++)
            {
                PlanetLayer layer = layers[i];
                if (layer == null) continue;
                bool isCurrent = layer.IsSelected;
                AcceptanceReport report = isCurrent ? AcceptanceReport.WasAccepted : layer.CanSelectLayer();
                bool usable = report.Accepted && !isCurrent;
                string label = LayerLabel(layer, isCurrent, report);
                bool prevEnabled = GUI.enabled;
                GUI.enabled = usable;
                if (Widgets.ButtonText(new Rect(0f, rowY, viewRect.width, RowHeight), label) && usable)
                {
                    AcceptanceReport select = layer.CanSelectLayer();
                    if (select.Accepted)
                    {
                        PlanetLayer.Selected = layer;
                        Messages.Message(RBUText.T("Tab_Switched", LayerTag(layer)), MessageTypeDefOf.NeutralEvent, false);
                    }
                    else
                    {
                        Messages.Message(RBUText.T("Tab_CannotSwitch",
                            select.Reason.NullOrEmpty() ? RBUText.T("Tab_NotSelectable") : select.Reason),
                            MessageTypeDefOf.RejectInput, false);
                    }
                }
                GUI.enabled = prevEnabled;
                rowY += RowStep;
            }
            Widgets.EndScrollView();
            DrawTip(inRect);
        }
        private void DrawSystemMap(GameComponent_UniverseAnchor anchor, Rect inRect, ref float y)
        {
            EnsureSystemCache(anchor);
            float reservedBelow = TipHeight + 4f + MapGap + 30f + 26f + 120f;
            float availableMapHeight = inRect.height - y - MapCaptionHeight - 2f - reservedBelow;
            float mapHeight = Mathf.Clamp(availableMapHeight, 140f, 280f);
            string systemName = anchor.System != null && !string.IsNullOrEmpty(anchor.System.Name)
                ? anchor.System.Name
                : RBUNames.SystemName(cachedTargetSystem);
            Widgets.Label(new Rect(0f, y, inRect.width, MapCaptionHeight), RBUText.T("Tab_SystemMap", systemName));
            y += MapCaptionHeight + 2f;
            Rect systemMapRect = new Rect(0f, y, inRect.width, mapHeight);
            int currentPlanet = CurrentPlanetIndex(anchor);
            int currentMoon = CurrentMoonIndex(anchor);
            RBUStarSystemView.Draw(systemMapRect, cachedTargetSystem, cachedPlanets, -1,
                null, null, -1, false, currentPlanet, currentMoon);
            y += mapHeight + MapGap;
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
        private static void DrawTip(Rect inRect)
        {
            Rect tipRect = new Rect(0f, inRect.height - TipHeight, inRect.width, TipHeight);
            Widgets.Label(tipRect, RBUText.T("Tab_Tip"));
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
        private static string LayerLabel(PlanetLayer layer, bool isCurrent, AcceptanceReport report)
        {
            string tag = LayerTag(layer);
            string name = layer.Def != null && !string.IsNullOrEmpty(layer.Def.label) ? layer.Def.label : tag;
            string displayName = string.Equals(name, tag) ? name : RBUText.T("Tab_LayerTag", name, tag);
            if (isCurrent) return RBUText.T("Tab_LayerRowCurrent", displayName, layer.TilesCount);
            if (report.Accepted) return RBUText.T("Tab_LayerRow", displayName, layer.TilesCount);
            string reason = report.Reason.NullOrEmpty() ? RBUText.T("Tab_NotSelectable") : report.Reason;
            return RBUText.T("Tab_LayerRowBlocked", displayName, layer.TilesCount, reason);
        }
    }
}
