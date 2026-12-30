using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.10: carry the REAL Pawn objects across an RBU jump instead of
    /// regenerating them.
    ///
    /// Why this is safe: vanilla already keeps pawns alive without a map -
    /// <c>Pawn.ExitMap</c> ends with <c>Find.WorldPawns.PassToWorld(this)</c>,
    /// and <c>TravellingTransporters</c> holds deep-serialised
    /// <c>ActiveTransporterInfo</c> containers. RBU reuses exactly that shape:
    ///
    ///   takeoff : crew.ExitMap -> WorldPawns -> ActiveTransporterInfo holder
    ///             (removed from WorldPawns so the GC can never discard them)
    ///   transfer: the holder is serialised into transfer.gravship, so the
    ///             pawns never touch the destination .rws and cannot collide
    ///             with its load IDs
    ///   landing : holder container -> GenSpawn on the destination map
    ///
    /// Two references cannot survive a different save and are rebuilt here:
    ///   * <c>pawn.ideo</c> -> the player faction's universe ideoligion
    ///     (restored by FactionUniverseRegistry, so it is the same on every
    ///     planet);
    ///   * <c>pawn.relations</c> -> every edge whose other pawn is not in this
    ///     jump is dropped (A) and replaced with a time-limited memory (B).
    ///     Leaving them would make Scribe write "Pawn_null" on the next save.
    /// </summary>
    public static class RBUTravellingPawns
    {
        private const string LostContactThoughtDefName = "RBU_LostContactAfterJump";

        /// <summary>
        /// v7.15: handed out instead of the lost-contact memory when every
        /// relation the jump cuts belongs to someone this pawn hated anyway.
        /// </summary>
        private const string GetRidOfRivalThoughtDefName = "RBU_GetRidOfRival";

        /// <summary>v7.14: the Gravship whose pawn dictionary now owns the crew.</summary>
        private static Gravship handedOffShip;
        private static bool handoffDone;

        /// <summary>
        /// Detach the crew from the source map and park them in a portable
        /// container. Returns false when there is nothing to carry.
        /// </summary>
        public static bool Capture(Map map, IEnumerable<Pawn> crew)
        {
            if (map == null || crew == null || Current.Game == null) return false;

            List<Pawn> taken = new List<Pawn>();
            foreach (Pawn pawn in crew)
            {
                if (pawn == null || pawn.Destroyed) continue;
                if (taken.Contains(pawn)) continue;
                taken.Add(pawn);
            }
            if (taken.Count == 0) return false;

            // v7.11 (A+B, moved before serialisation): a standalone transfer
            // file cannot contain the far end of a relation that stays on the
            // source planet. Leaving those edges in made Scribe write a
            // dangling "Pawn_x" reference and flooded the load with
            // "Could not resolve reference" / "relation with null pawn"
            // warnings. Drop them now, while both ends are still alive, and
            // give the pawn its time-limited "lost contact" memory right away
            // (the thought is deep-saved with the pawn and survives the load).
            HashSet<Pawn> travelling = new HashSet<Pawn>(taken);
            for (int i = 0; i < taken.Count; i++)
            {
                Pawn pawn = taken[i];
                CutRelationTally tally = DropForeignRelations(pawn, travelling);
                // v7.15: the memory now depends on who was left behind.
                GainJumpMemory(pawn, tally);
            }

            // ExitMap puts the pawn into vanilla's "no map" state (WorldPawns) and
            // emits the usual left-map notifications, so lords, quest signals and
            // ideo membership bookkeeping stay consistent. It is the same call
            // vanilla makes when a gravship abandons a map.
            for (int i = 0; i < taken.Count; i++)
            {
                Pawn pawn = taken[i];
                try
                {
                    if (pawn.Spawned) pawn.ExitMap(false, Rot4.Invalid);
                    else if (!pawn.IsWorldPawn())
                        Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not detach " + pawn + " for travel: " + ex.Message);
                }
            }

            // Take them back out of WorldPawns: the container is now their only
            // owner, so the world-pawn GC can never mothball or discard them
            // while the ship is in flight.
            for (int i = 0; i < taken.Count; i++)
            {
                Pawn pawn = taken[i];
                try
                {
                    if (pawn != null && !pawn.Destroyed && pawn.IsWorldPawn())
                        Find.WorldPawns.RemovePawn(pawn);
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not unregister " + pawn + " from world pawns: " + ex.Message);
                }
            }

            RBUTravellingCrew.Current = new RBUTravellingCrew(taken);
            RBULog.Message("[RBU] Captured " + taken.Count + " crew pawn(s) as live objects for travel.");
            return true;
        }

        /// <summary>
        /// v7.14: put the live crew BACK into Gravship.pawns just before vanilla's
        /// InitiateLanding. From here on GravshipPlacementUtility.SpawnPawns owns
        /// them: hull, crew and their exact in-ship offsets / facing / drafted
        /// state are placed in one pass, and BeginGravshipRender captures a
        /// MANNED ship for the fly-in cutscene. v7.13 cleared Gravship.pawns, so
        /// the map showed an empty hull and the crew popped in only after
        /// LandingEnded.
        ///
        /// This also fixes repeated intra-system jumps: the RBU fallback used
        /// GravshipRoot(map) + a rotated offset, which can disagree with the
        /// root vanilla actually placed the hull at (multi-engine hulls,
        /// non-rotatable engine centre adjustment, blocked cells). Vanilla uses
        /// the very same root for hull and pawns, so the crew can never drift.
        /// </summary>
        public static bool HandOffToVanilla(Gravship gravship)
        {
            RBUTravellingCrew crew = RBUTravellingCrew.Current;
            if (gravship == null || crew == null || crew.Pawns.Count == 0) return false;
            FieldInfo pawnField = AccessTools.Field(typeof(Gravship), "pawns");
            if (pawnField == null) return false;
            IDictionary map;
            try
            {
                map = pawnField.GetValue(gravship) as IDictionary;
                if (map == null)
                {
                    map = Activator.CreateInstance(pawnField.FieldType) as IDictionary;
                    if (map == null) return false;
                    pawnField.SetValue(gravship, map);
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not open the gravship pawn dictionary: " + ex.Message);
                return false;
            }

            Faction player = Faction.OfPlayer;
            Ideo ideo = player != null && player.ideos != null ? player.ideos.PrimaryIdeo : null;
            HashSet<Pawn> travelling = new HashSet<Pawn>();
            for (int i = 0; i < crew.Pawns.Count; i++)
                if (crew.Pawns[i] != null) travelling.Add(crew.Pawns[i]);

            int handed = 0;
            for (int i = 0; i < crew.Pawns.Count; i++)
            {
                Pawn pawn = crew.Pawns[i];
                if (pawn == null || pawn.Destroyed) continue;
                try
                {
                    PrepareForSpawn(pawn, crew, travelling, player, ideo);
                    RBUCrewPlacement placement = PlacementFor(crew, i);
                    PositionData data = new PositionData();
                    if (placement != null)
                    {
                        data.position = placement.RawLocal;
                        data.relativeRotation = (RotationDirection)placement.RelativeRotation;
                        data.drafted = placement.Drafted;
                    }
                    map[pawn] = data;
                    handed++;
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not hand off crew member " + pawn + ": " + ex.Message);
                }
            }

            handedOffShip = gravship;
            handoffDone = handed > 0;
            crew.HandedOff = handoffDone;
            RBULog.Message("[RBU] Handed " + handed +
                           " crew pawn(s) back to the vanilla landing spawn.");
            return handoffDone;
        }

        /// <summary>v7.14: everything a carried pawn needs before it is spawned.</summary>
        private static void PrepareForSpawn(Pawn pawn, RBUTravellingCrew crew, HashSet<Pawn> travelling,
            Faction player, Ideo ideo)
        {
            crew.Detach(pawn);
            if (pawn.Faction != player && player != null) pawn.SetFaction(player);
            RebindIdeo(pawn, ideo);
            // v7.15: rival-aware memory selection.
            CutRelationTally tally = DropForeignRelations(pawn, travelling);
            GainJumpMemory(pawn, tally);
            RebaseLoadIds(pawn);
            if (pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(pawn);
        }

        /// <summary>
        /// v7.14: drop the runtime-only pawn references from the in-flight
        /// Gravship world object. The pawns are real map things now; leaving
        /// them in the world object's dictionary would deep-save each of them a
        /// second time when the destination save is written.
        /// </summary>
        private static void ClearHandoffDictionary()
        {
            if (handedOffShip == null) return;
            try
            {
                FieldInfo pawnField = AccessTools.Field(typeof(Gravship), "pawns");
                IDictionary map = pawnField == null ? null : pawnField.GetValue(handedOffShip) as IDictionary;
                map?.Clear();
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not clear the handed-off gravship pawns: " + ex.Message);
            }
            handedOffShip = null;
            handoffDone = false;
        }

        /// <summary>
        /// v7.14: called from LandingEnded. Vanilla's SpawnPawns gave each crew
        /// pawn a map home, so the Gravship world object must stop referencing
        /// them, otherwise the destination save deep-saves them a second time
        /// (the exact "Cannot register ... Id already used" storm of v7.11).
        /// The crew still lives on in RBUTravellingCrew.Current for the
        /// post-landing bookkeeping pass.
        /// </summary>
        public static void ClearHandedOffPawns()
        {
            ClearHandoffDictionary();
            RBUTravellingCrew crew = RBUTravellingCrew.Current;
            if (crew == null) return;
            crew.HandedOff = true;
            RBULog.Dev("[RBU] Released the landed crew from the gravship world object.");
        }

        /// <summary>
        /// Take the parked pawns out of the container and put them back on a
        /// map. After a successful v7.14 hand-off vanilla already spawned them,
        /// so this becomes the bookkeeping / fallback pass only.
        /// </summary>
        public static int Restore(Map map)
        {
            RBUTravellingCrew crew = RBUTravellingCrew.Current;
            // v7.14: a failed hand-off must not leak the dictionary into saves.
            ClearHandoffDictionary();
            if (map == null || crew == null || crew.Pawns.Count == 0) return 0;

            Faction player = Faction.OfPlayer;
            Ideo ideo = player != null && player.ideos != null ? player.ideos.PrimaryIdeo : null;
            // v7.13: replay vanilla's GravshipPlacementUtility.SpawnPawns using
            // the placements harvested before Gravship.pawns was cleared.
            IntVec3 root = UniverseTravelController.GravshipRoot(map);

            int spawned = 0;
            int onMap = 0;
            for (int i = 0; i < crew.Pawns.Count; i++)
            {
                Pawn pawn = crew.Pawns[i];
                if (pawn == null || pawn.Destroyed) continue;
                try
                {
                    // v7.14: after a successful hand-off the pawn is already a
                    // map thing spawned by vanilla's SpawnPawns at
                    // root + placement.local. Only finish the bookkeeping.
                    if (pawn.Spawned && pawn.Map == map)
                    {
                        if (pawn.drafter != null && crew.HandedOff)
                        {
                            RBUCrewPlacement saved = PlacementFor(crew, i);
                            if (saved != null) pawn.drafter.Drafted = saved.Drafted;
                        }
                        onMap++;
                        continue;
                    }

                    // Holders must not keep the pawn when it is about to spawn.
                    crew.Detach(pawn);

                    if (pawn.Faction != player && player != null) pawn.SetFaction(player);
                    RebindIdeo(pawn, ideo);
                    // v7.11: (A) already ran in Capture before the transfer was
                    // written, so this is only a belt-and-braces pass for edges
                    // that survived the standalone load. No second thought is
                    // handed out because the tally is normally empty here.
                    CutRelationTally tally = DropForeignRelations(pawn, crew.MemberSet);
                    GainJumpMemory(pawn, tally);
                    // v7.13: the pawn was deep-saved into a standalone transfer
                    // file, so its genes/hediffs/abilities still carry SOURCE
                    // world load IDs. The destination allocated the same numeric
                    // range to its own placeholder colonists, which produced
                    // "Gene_126 is already here" warnings on every save. Reissue
                    // those IDs from the destination allocator.
                    RebaseLoadIds(pawn);

                    // Coming back from the container is the mirror of leaving the
                    // map: register again so world-pawn bookkeeping is sane, then
                    // spawn (Spawning removes the world-pawn registration).
                    if (pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(pawn);

                    RBUCrewPlacement placement = PlacementFor(crew, i);
                    IntVec3 cell = IntVec3.Invalid;
                    if (placement != null && root.IsValid)
                    {
                        IntVec3 exact = root + placement.Local;
                        if (exact.InBounds(map) && exact.Standable(map) &&
                            exact.GetFirstPawn(map) == null) cell = exact;
                    }
                    if (!cell.IsValid)
                    {
                        // No placement (pawn was outside the ship), or the
                        // exact cell is blocked on the new map: keep the old
                        // "somewhere inside the hull" fallback.
                        cell = UniverseTravelController.CrewSpawnCell(map);
                        if (!cell.IsValid) cell = CellFinder.RandomEdgeCell(map);
                    }
                    GenSpawn.Spawn(pawn, cell, map,
                        placement != null ? placement.Rotation : pawn.Rotation);
                    if (placement != null && pawn.drafter != null)
                        pawn.drafter.Drafted = placement.Drafted;
                    if (pawn.Downed || pawn.Deathresting)
                    {
                        Building_Bed bed = map.thingGrid.ThingAt<Building_Bed>(pawn.Position);
                        if (bed != null) RestUtility.TuckIntoBed(bed, pawn, pawn, false);
                    }
                    spawned++;
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not restore crew member " + pawn + ": " + ex);
                }
            }

            if (onMap > 0)
                RBULog.Message("[RBU] " + onMap + " crew pawn(s) were already landed by the vanilla spawn" +
                               (spawned > 0 ? "; " + spawned + " recovered by the RBU fallback." : "."));
            crew.Pawns.Clear();
            RBUTravellingCrew.Current = null;
            return spawned + onMap;
        }

        /// <summary>
        /// v7.13: reissue the IDs of the ILoadReferenceable objects nested in
        /// a carried pawn. v7.14 also reissues the pawn's own thingIDNumber:
        /// the crew is still inside the plain transfer list at this point (not
        /// in any ThingOwner, map grid or lookup), so changing it cannot break
        /// a hash lookup. Only Gene.loadID / Hediff.loadID / Ability.Id and the
        /// pawn's own ID collide in practice, because the destination world
        /// allocated the same numeric range to its placeholder colonists.
        /// </summary>
        internal static void RebaseLoadIds(Pawn pawn)
        {
            if (pawn == null || Current.Game == null || Current.Game.uniqueIDsManager == null) return;
            UniqueIDsManager ids = Current.Game.uniqueIDsManager;
            try
            {
                // v7.14: the pawn's own thingIDNumber comes from the SOURCE
                // save too. The destination allocated the same numeric range to
                // its placeholder colonists, so on a repeatedly reused transfer
                // (a second intra-system jump) the ID can already be taken.
                // Reissuing it is safe here because the pawn is not in any
                // ThingOwner or lookup yet - it is still inside the transfer
                // container, which is a plain List<Pawn>. Also rebase every
                // nested ILoadReferenceable (genes, hediffs, abilities, worn
                // apparel, inventory, equipment) for the same reason.
                int fresh = ids.GetNextThingID();
                if (pawn.thingIDNumber != fresh && !ThingIdInUse(pawn, fresh))
                    pawn.thingIDNumber = fresh;

                if (pawn.genes != null)
                {
                    RebaseGenes(pawn.genes.Xenogenes, ids);
                    RebaseGenes(pawn.genes.Endogenes, ids);
                }
                if (pawn.health != null && pawn.health.hediffSet != null &&
                    pawn.health.hediffSet.hediffs != null)
                {
                    List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
                    for (int i = 0; i < hediffs.Count; i++)
                        if (hediffs[i] != null) hediffs[i].loadID = ids.GetNextHediffID();
                }
                if (pawn.abilities != null && pawn.abilities.abilities != null)
                {
                    List<Ability> abilities = pawn.abilities.abilities;
                    for (int i = 0; i < abilities.Count; i++)
                        if (abilities[i] != null) abilities[i].Id = ids.GetNextAbilityID();
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not rebase load IDs for " + pawn + ": " + ex.Message);
            }
        }

        /// <summary>
        /// v7.14: guard for the thingIDNumber rebase. The thing lookup only
        /// contains map/world things, so a crew pawn still inside the transfer
        /// container is never found there; the check is a cheap safety net for
        /// a transfer written mid-landing.
        /// </summary>
        private static bool ThingIdInUse(Pawn pawn, int id)
        {
            try
            {
                List<Map> maps = Find.Maps;
                if (maps == null) return false;
                for (int m = 0; m < maps.Count; m++)
                {
                    if (maps[m] == null) continue;
                    List<Thing> things = maps[m].listerThings?.AllThings;
                    if (things == null) continue;
                    for (int i = 0; i < things.Count; i++)
                        if (things[i] != null && things[i] != pawn && things[i].thingIDNumber == id)
                            return true;
                }
            }
            catch (Exception)
            {
                // A failed probe only means "assume free"; the allocator never
                // hands out the same ID twice inside one Game.
            }
            return false;
        }

        private static void RebaseGenes(List<Gene> genes, UniqueIDsManager ids)
        {
            if (genes == null) return;
            for (int i = 0; i < genes.Count; i++)
                if (genes[i] != null) genes[i].loadID = ids.GetNextGeneID();
        }

        /// <summary>v7.13: find the saved in-ship placement for a Pawns index.</summary>
        private static RBUCrewPlacement PlacementFor(RBUTravellingCrew crew, int index)
        {
            if (crew == null || crew.Placements == null) return null;
            for (int i = 0; i < crew.Placements.Count; i++)
            {
                RBUCrewPlacement placement = crew.Placements[i];
                if (placement != null && placement.PawnIndex == index) return placement;
            }
            return null;
        }

        /// <summary>Drop the live-crew block (used when the trip is abandoned).</summary>
        public static void Clear()
        {
            ClearHandoffDictionary();
            if (RBUTravellingCrew.Current != null)
            {
                RBUTravellingCrew.Current.Pawns.Clear();
                RBUTravellingCrew.Current.Placements.Clear();
            }
            RBUTravellingCrew.Current = null;
        }

        internal static void RebindIdeo(Pawn pawn, Ideo ideo)
        {
            if (ideo == null || pawn.ideo == null) return;
            if (pawn.ideo.Ideo == ideo) return;
            try
            {
                pawn.ideo.SetIdeo(ideo);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not rebind ideoligion for " + pawn + ": " + ex.Message);
            }
        }

        /// <summary>
        /// (A) Remove every social edge whose other pawn is not on this trip.
        /// A relation edge is stored twice (both ends); the far end lives in
        /// another save, so it cannot be reproduced here.
        ///
        /// v7.15: also reports how the cut ties break down, so the caller can
        /// pick the right memory. <see cref="CutRelationTally.AllRivals"/> is
        /// true only when there was at least one cut edge and every single one
        /// of those pawns was a rival (opinion at or below vanilla's
        /// <c>Pawn_RelationsTracker.RivalOpinionThreshold</c>).
        /// </summary>
        internal static CutRelationTally DropForeignRelations(Pawn pawn, HashSet<Pawn> travelling)
        {
            CutRelationTally tally = default;
            if (pawn.relations == null) return tally;
            List<DirectPawnRelation> direct = pawn.relations.DirectRelations;
            if (direct == null || direct.Count == 0) return tally;

            for (int i = direct.Count - 1; i >= 0; i--)
            {
                Pawn other = direct[i].otherPawn;
                if (other != null && travelling.Contains(other)) continue;
                direct.RemoveAt(i);
                tally.Dropped++;
                // OpinionOf already returns 0 for a non-humanlike or dead
                // other pawn, which keeps those ties on the neutral side and
                // therefore never turns the jump into a "good riddance".
                if (other != null && other != pawn &&
                    pawn.relations.OpinionOf(other) <= Pawn_RelationsTracker.RivalOpinionThreshold)
                    tally.Rivals++;
            }

            tally.AllRivals = tally.Dropped > 0 && tally.Rivals == tally.Dropped;
            return tally;
        }

        /// <summary>
        /// v7.15: pick the memory that matches what was actually cut and give
        /// it to the pawn. A pawn that only left rivals behind is relieved
        /// (<c>RBU_GetRidOfRival</c>); everyone else grieves the contact loss
        /// (<c>RBU_LostContactAfterJump</c>). A mixed bag counts as a loss -
        /// losing friends is not cancelled out by losing enemies.
        /// </summary>
        private static void GainJumpMemory(Pawn pawn, CutRelationTally tally)
        {
            if (tally.Dropped <= 0 || pawn == null || pawn.Destroyed) return;
            if (pawn.needs == null || pawn.needs.mood == null || pawn.needs.mood.thoughts == null) return;

            if (tally.AllRivals)
            {
                ThoughtDef ridOfRival = DefDatabase<ThoughtDef>.GetNamedSilentFail(GetRidOfRivalThoughtDefName);
                if (ridOfRival != null)
                {
                    pawn.needs.mood.thoughts.memories.TryGainMemory(ridOfRival);
                    RBULog.Dev("[RBU] " + pawn.LabelShort + " got rid of " + tally.Rivals +
                               " rival(s) by leaving them behind.");
                    return;
                }
                // No def (old save, def removed): fall through to the neutral
                // alternative rather than silently giving nothing at all.
            }

            ThoughtDef lostContact = DefDatabase<ThoughtDef>.GetNamedSilentFail(LostContactThoughtDefName);
            if (lostContact != null)
            {
                pawn.needs.mood.thoughts.memories.TryGainMemory(lostContact);
                RBULog.Dev("[RBU] " + pawn.LabelShort + " lost " + tally.Dropped +
                           " cross-save relation(s).");
            }
        }

        /// <summary>v7.15: result of one DropForeignRelations pass.</summary>
        internal struct CutRelationTally
        {
            public int Dropped;
            public int Rivals;
            public bool AllRivals;
        }
    }
}
