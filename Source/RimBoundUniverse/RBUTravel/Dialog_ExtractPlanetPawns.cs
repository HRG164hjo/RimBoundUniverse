using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    public sealed class Dialog_ExtractPlanetPawns : Window
    {
        private readonly Map targetMap;
        private readonly Caravan targetCaravan;
        private readonly IntVec3 anchorCell;
        private readonly List<PlanetPawnPoolDocument> documents = new List<PlanetPawnPoolDocument>();
        private readonly HashSet<PlanetPawnPoolEntry> selectedPawns = new HashSet<PlanetPawnPoolEntry>();
        private readonly HashSet<PlanetGoodsPoolEntry> selectedGoods = new HashSet<PlanetGoodsPoolEntry>();
        private Vector2 scrollPosition;

        public Dialog_ExtractPlanetPawns(Map map, Caravan caravan, IntVec3 anchorCell, Pawn negotiator)
        {
            targetMap = map;
            targetCaravan = caravan;
            this.anchorCell = anchorCell;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = true;
            LoadDocuments();
        }

        public override Vector2 InitialSize => new Vector2(760f, 640f);

        private void LoadDocuments()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            string universeId = anchor?.UniverseId;
            if (string.IsNullOrEmpty(universeId)) return;
            List<string> planetIds = PlanetPawnPool.ListPoolPlanetIds(universeId);
            for (int i = 0; i < planetIds.Count; i++)
            {
                PlanetPawnPoolDocument document = PlanetPawnPool.LoadDocument(universeId, planetIds[i]);
                if (document == null) continue;
                bool hasPawns = document.Entries != null && document.Entries.Count > 0;
                bool hasGoods = document.Goods != null && document.Goods.Count > 0;
                if (hasPawns || hasGoods)
                    documents.Add(document);
            }
            documents.Sort((a, b) => string.CompareOrdinal(
                string.IsNullOrEmpty(a.SourcePlanetName) ? a.SourcePlanetId : a.SourcePlanetName,
                string.IsNullOrEmpty(b.SourcePlanetName) ? b.SourcePlanetId : b.SourcePlanetName));
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), RBUText.T("Extract_Title"));
            Text.Font = GameFont.Small;

            string targetLabel = targetCaravan != null
                ? targetCaravan.Label
                : (targetMap != null && targetMap.Parent != null ? targetMap.Parent.Label : RBUText.T("Extract_TargetMap"));
            Widgets.Label(new Rect(0f, 36f, inRect.width, 38f), RBUText.T("Extract_Hint", targetLabel));

            Rect outRect = new Rect(0f, 80f, inRect.width, inRect.height - 80f - 52f);
            int rowCount = 0;
            if (documents.Count == 0) rowCount = 1;
            else
            {
                for (int i = 0; i < documents.Count; i++)
                {
                    PlanetPawnPoolDocument doc = documents[i];
                    rowCount++;
                    if (doc.Entries != null && doc.Entries.Count > 0) rowCount += 1 + doc.Entries.Count;
                    if (doc.Goods != null && doc.Goods.Count > 0) rowCount += 1 + doc.Goods.Count;
                }
            }
            float contentHeight = Mathf.Max(outRect.height, rowCount * 28f + 8f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 24f, contentHeight);
            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
            float curY = 0f;
            if (documents.Count == 0)
            {
                Widgets.Label(new Rect(0f, curY, viewRect.width, 24f), RBUText.T("Extract_None"));
            }
            else
            {
                for (int d = 0; d < documents.Count; d++)
                {
                    PlanetPawnPoolDocument doc = documents[d];
                    string planetName = string.IsNullOrEmpty(doc.SourcePlanetName) ? doc.SourcePlanetId : doc.SourcePlanetName;
                    Widgets.Label(new Rect(0f, curY, viewRect.width, 26f),
                        RBUText.T("Extract_SourceHeader", planetName, doc.SourcePlanetId));
                    curY += 28f;

                    if (doc.Entries != null && doc.Entries.Count > 0)
                    {
                        Widgets.Label(new Rect(8f, curY, viewRect.width - 8f, 24f),
                            RBUText.T("Extract_SectionPawns", doc.Entries.Count));
                        curY += 26f;
                        for (int e = 0; e < doc.Entries.Count; e++)
                        {
                            PlanetPawnPoolEntry entry = doc.Entries[e];
                            if (entry?.Pawn == null) continue;
                            bool value = selectedPawns.Contains(entry);
                            string site = string.IsNullOrEmpty(entry.SiteLabel)
                                ? (string.IsNullOrEmpty(entry.SiteDefName) ? "-" : entry.SiteDefName)
                                : entry.SiteLabel;
                            string label = RBUText.T("Extract_Row",
                                entry.Pawn.LabelShortCap,
                                CategoryLabel(entry.Category),
                                site,
                                entry.SiteTile);
                            Widgets.CheckboxLabeled(new Rect(16f, curY, viewRect.width - 16f, 24f), label, ref value);
                            if (value != selectedPawns.Contains(entry))
                            {
                                if (value) selectedPawns.Add(entry);
                                else selectedPawns.Remove(entry);
                            }
                            curY += 28f;
                        }
                    }

                    if (doc.Goods != null && doc.Goods.Count > 0)
                    {
                        Widgets.Label(new Rect(8f, curY, viewRect.width - 8f, 24f),
                            RBUText.T("Extract_SectionGoods", doc.Goods.Count));
                        curY += 26f;
                        for (int e = 0; e < doc.Goods.Count; e++)
                        {
                            PlanetGoodsPoolEntry entry = doc.Goods[e];
                            Thing thing = entry?.Thing;
                            if (thing == null || thing.Destroyed) continue;
                            bool value = selectedGoods.Contains(entry);
                            string site = string.IsNullOrEmpty(entry.SiteLabel)
                                ? (string.IsNullOrEmpty(entry.SiteDefName) ? "-" : entry.SiteDefName)
                                : entry.SiteLabel;
                            string label = RBUText.T("Extract_GoodsRow",
                                thing.LabelCap, thing.stackCount, site, entry.SiteTile);
                            Widgets.CheckboxLabeled(new Rect(16f, curY, viewRect.width - 16f, 24f), label, ref value);
                            if (value != selectedGoods.Contains(entry))
                            {
                                if (value) selectedGoods.Add(entry);
                                else selectedGoods.Remove(entry);
                            }
                            curY += 28f;
                        }
                    }
                }
            }
            Widgets.EndScrollView();

            Rect bottom = new Rect(0f, inRect.height - 42f, inRect.width, 38f);
            if (Widgets.ButtonText(new Rect(bottom.x, bottom.y, 120f, 36f), RBUText.T("Extract_SelectAll")))
            {
                selectedPawns.Clear();
                selectedGoods.Clear();
                for (int d = 0; d < documents.Count; d++)
                {
                    PlanetPawnPoolDocument doc = documents[d];
                    if (doc.Entries != null)
                    {
                        for (int e = 0; e < doc.Entries.Count; e++)
                            if (doc.Entries[e]?.Pawn != null) selectedPawns.Add(doc.Entries[e]);
                    }
                    if (doc.Goods != null)
                    {
                        for (int e = 0; e < doc.Goods.Count; e++)
                            if (doc.Goods[e]?.Thing != null && !doc.Goods[e].Thing.Destroyed)
                                selectedGoods.Add(doc.Goods[e]);
                    }
                }
            }
            if (Widgets.ButtonText(new Rect(bottom.x + 128f, bottom.y, 120f, 36f), RBUText.T("Extract_Clear")))
            {
                selectedPawns.Clear();
                selectedGoods.Clear();
            }

            int selectedCount = selectedPawns.Count + selectedGoods.Count;
            bool validTarget = targetMap != null || targetCaravan != null;
            Rect confirmRect = new Rect(bottom.xMax - 280f, bottom.y, 150f, 36f);
            bool oldEnabled = GUI.enabled;
            if (!validTarget || selectedCount == 0) GUI.enabled = false;
            if (Widgets.ButtonText(confirmRect, RBUText.T("Extract_Confirm", selectedCount)))
            {
                GUI.enabled = oldEnabled;
                ConfirmExtraction();
                return;
            }
            GUI.enabled = oldEnabled;
            if (Widgets.ButtonText(new Rect(bottom.xMax - 122f, bottom.y, 120f, 36f), RBUText.T("Extract_Cancel")))
                Close();
        }

        private void ConfirmExtraction()
        {
            int totalPawns = 0;
            int totalGoods = 0;
            int totalFailedPawns = 0;
            int totalFailedGoods = 0;
            for (int d = 0; d < documents.Count; d++)
            {
                PlanetPawnPoolDocument doc = documents[d];
                HashSet<PlanetPawnPoolEntry> docSelectedPawns = new HashSet<PlanetPawnPoolEntry>();
                if (doc.Entries != null)
                {
                    for (int e = 0; e < doc.Entries.Count; e++)
                        if (selectedPawns.Contains(doc.Entries[e])) docSelectedPawns.Add(doc.Entries[e]);
                }
                HashSet<PlanetGoodsPoolEntry> docSelectedGoods = new HashSet<PlanetGoodsPoolEntry>();
                if (doc.Goods != null)
                {
                    for (int e = 0; e < doc.Goods.Count; e++)
                        if (selectedGoods.Contains(doc.Goods[e])) docSelectedGoods.Add(doc.Goods[e]);
                }
                if (docSelectedPawns.Count == 0 && docSelectedGoods.Count == 0) continue;
                PlanetPawnPool.ExtractFromDocument(doc, docSelectedPawns, docSelectedGoods,
                    targetMap, targetCaravan, anchorCell,
                    out int extractedPawns, out int extractedGoods,
                    out int failedPawns, out int failedGoods);
                totalPawns += extractedPawns;
                totalGoods += extractedGoods;
                totalFailedPawns += failedPawns;
                totalFailedGoods += failedGoods;
            }
            selectedPawns.Clear();
            selectedGoods.Clear();
            if (totalPawns + totalGoods > 0)
                Messages.Message(RBUText.T("Extract_Done", totalPawns, totalGoods),
                    MessageTypeDefOf.PositiveEvent, historical: false);
            if (totalFailedPawns + totalFailedGoods > 0)
                Messages.Message(RBUText.T("Extract_Failed", totalFailedPawns, totalFailedGoods),
                    MessageTypeDefOf.NegativeEvent, historical: false);
            Close();
        }

        private static string CategoryLabel(string category)
        {
            if (category == PlanetPawnPool.CategoryCamp) return RBUText.T("Extract_Cat_camp");
            if (category == PlanetPawnPool.CategoryWorker) return RBUText.T("Extract_Cat_worker");
            if (category == PlanetPawnPool.CategoryPrisoner) return RBUText.T("Extract_Cat_prisoner");
            return category ?? string.Empty;
        }
    }
}
