using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// In-flight state for one RBU jump: created when the player confirms the
    /// destination, consumed by the ritual bridge, cleared after arrival.
    /// Only POCO data crosses the Play-scene reload (TravelBridge handles that).
    /// </summary>
    public sealed class RBUGravshipLaunchState
    {
        public RBUJumpMode Mode;
        public string FromSystemId;
        public string ToSystemId;
        public string ToPlanetId;
        public int SystemX;
        public int SystemY;
        public int PlanetIndex;
        public int MoonIndex = -1;
        public Building_GravEngine Primary;
        public float RitualQuality;
        public Pawn Pilot;
        public Pawn Copilot;

        public static RBUGravshipLaunchState Active;
    }
}
