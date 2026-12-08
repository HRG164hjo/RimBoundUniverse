using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.13: one crew member's position *inside the ship*. Vanilla keeps this
    /// in Gravship.pawns as PositionData (local offset from the engine, facing,
    /// drafted flag) and GravshipPlacementUtility.SpawnPawns puts the pawn back
    /// at root + data.local. RBU clears Gravship.pawns before writing the
    /// standalone transfer (v7.11), so the same values are carried here.
    ///
    /// PawnIndex is an index into RBUTravellingCrew.Pawns, not a Scribe
    /// reference: a deep-saved pawn in a standalone file has no stable
    /// cross-save reference, and v7.11 showed how easily those break.
    /// </summary>
    public sealed class RBUCrewPlacement : IExposable
    {
        public int PawnIndex = -1;
        /// <summary>Rotation-adjusted offset (root + Local), used by the RBU fallback spawner.</summary>
        public IntVec3 Local;
        public Rot4 Rotation = Rot4.North;
        public bool Drafted;

        /// <summary>
        /// v7.14: the ORIGINAL Gravship.pawns PositionData values. Vanilla's
        /// PawnPlacements applies GetAdjustedLocalPosition(position, rotation)
        /// on top of these, so handing the crew back to SpawnPawns requires the
        /// unrotated offset and the relative rotation - reusing Local would
        /// rotate the crew a second time.
        /// </summary>
        public IntVec3 RawLocal;
        public int RelativeRotation;

        public void ExposeData()
        {
            Scribe_Values.Look(ref PawnIndex, "pawnIndex", -1);
            Scribe_Values.Look(ref Local, "local");
            Scribe_Values.Look(ref Rotation, "rotation", Rot4.North);
            Scribe_Values.Look(ref Drafted, "drafted", false);
            Scribe_Values.Look(ref RawLocal, "rawLocal");
            Scribe_Values.Look(ref RelativeRotation, "relativeRotation", 0);
        }
    }

    /// <summary>
    /// v7.10: a plain container that carries live Pawn objects across the RBU
    /// scene reload.
    ///
    /// It is deliberately NOT a <see cref="RimWorld.Planet.TravellingTransporters"/>
    /// world object: that class ticks, draws on the world map and executes an
    /// arrival action. RBU only needs vanilla's well-tested serialisation shape
    /// for pawns-in-a-ThingOwner, so the containers are nested inside the
    /// transfer file and read back by hand.
    ///
    /// <c>savePawnsWithReferenceMode</c> is false on purpose: it writes
    /// pawns as <c>Pawn_x</c> references (because a real TravellingTransporters
    /// also registers them in WorldPawns). Here the pawns are *only* inside
    /// this container, so they must be written as deep objects.
    ///
    /// v7.11: the holders are NOT persisted. They exist only so ThingOwner
    /// applies its ownership bookkeeping on capture; the flat <see cref="Pawns"/>
    /// list is the single serialised copy of each pawn (see ExposeData).
    /// </summary>
    public sealed class RBUTravellingCrew : IExposable
    {
        /// <summary>Set for the duration of one trip.</summary>
        public static RBUTravellingCrew Current;

        public List<Pawn> Pawns = new List<Pawn>();
        public readonly HashSet<Pawn> MemberSet = new HashSet<Pawn>();

        /// <summary>v7.13: vanilla-equivalent in-ship placements, keyed by Pawns index.</summary>
        public List<RBUCrewPlacement> Placements = new List<RBUCrewPlacement>();

        /// <summary>v7.14: true once vanilla's SpawnPawns took ownership.</summary>
        public bool HandedOff;

        /// <summary>
        /// Kept only while capturing. Once the trip is under way the pawns live
        /// in <see cref="Pawns"/>; the holders exist so vanilla's ThingOwner
        /// semantics (recache, ownership book-keeping) are applied on the way
        /// out exactly once.
        /// </summary>
        private List<ActiveTransporterInfo> containers = new List<ActiveTransporterInfo>();

        public RBUTravellingCrew()
        {
        }

        public RBUTravellingCrew(IEnumerable<Pawn> pawns)
        {
            containers.Clear();
            Pawns.Clear();
            MemberSet.Clear();
            Placements.Clear();

            // Thin out the holders so a large crew does not create one container
            // per pawn; the value is irrelevant, only the ownership matters.
            const int PerContainer = 64;
            ActiveTransporterInfo container = null;
            int inCurrent = PerContainer;
            if (pawns == null) return;
            foreach (Pawn pawn in pawns)
            {
                if (pawn == null) continue;
                if (container == null || inCurrent >= PerContainer)
                {
                    container = new ActiveTransporterInfo
                    {
                        innerContainer = new ThingOwner<Thing>(),
                        savePawnsWithReferenceMode = false,
                        parent = null
                    };
                    containers.Add(container);
                    inCurrent = 0;
                }
                if (container.innerContainer.TryAdd(pawn, false))
                {
                    inCurrent++;
                    Pawns.Add(pawn);
                    MemberSet.Add(pawn);
                }
            }
        }

        /// <summary>Remove a pawn from its holder right before it is spawned.</summary>
        public void Detach(Pawn pawn)
        {
            if (pawn == null) return;
            for (int i = 0; i < containers.Count; i++)
            {
                ActiveTransporterInfo container = containers[i];
                if (container == null || container.innerContainer == null) continue;
                if (container.innerContainer.Contains(pawn)) container.innerContainer.Remove(pawn);
            }
            MemberSet.Remove(pawn);
        }

        public void ExposeData()
        {
            // v7.11: persist ONLY the flat list. The ActiveTransporterInfo
            // holders own the very same Pawn instances while capturing, so
            // deep-saving "containers" as well wrote every pawn - and all of
            // its apparel, hediffs and genes - twice into transfer.gravship.
            // On load Scribe then tried to register two distinct objects under
            // the same loadID (Thing_Human93, Gene_125, ...), producing the
            // "Cannot register ... Id already used" error storm and leaking a
            // second, untracked copy of every crew pawn into the destination.
            //
            // The holders are a capture-time ownership tool only; they are
            // deliberately recreated empty on the destination side.
            Scribe_Collections.Look(ref Pawns, "pawns", LookMode.Deep);
            // v7.13: in-ship offsets/facing/drafted state. These are plain
            // values, so they add no new cross-save references to the transfer.
            Scribe_Collections.Look(ref Placements, "placements", LookMode.Deep);
            // v7.14: set when vanilla's SpawnPawns already placed the crew, so
            // the post-landing pass knows it must not spawn them again.
            Scribe_Values.Look(ref HandedOff, "handedOff", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                containers = new List<ActiveTransporterInfo>();
                MemberSet.Clear();
                if (Placements == null) Placements = new List<RBUCrewPlacement>();
                for (int p = Placements.Count - 1; p >= 0; p--)
                    if (Placements[p] == null) Placements.RemoveAt(p);
                if (Pawns == null) return;
                for (int i = Pawns.Count - 1; i >= 0; i--)
                {
                    if (Pawns[i] == null) Pawns.RemoveAt(i);
                    else MemberSet.Add(Pawns[i]);
                }
            }
        }
    }
}
