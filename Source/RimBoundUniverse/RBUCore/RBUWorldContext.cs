using RimBoundUniverse.RBUTravel;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Guards for cross-planet transitions. Only one World is ever active, so
    /// maintenance components from other mods must not write state while the
    /// active-planet identity is ambiguous.
    /// </summary>
    public static class RBUWorldContext
    {
        public static bool AllowWnaMaintenance
        {
            get
            {
                // Cross-scene travel: either the source game is being torn down
                // or the destination game has not yet adopted its planet.
                if (TravelBridge.Migrating || RBUJumpTransitionState.HasPending) return false;
                GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
                if (Current.Game != null && anchor != null && string.IsNullOrEmpty(anchor.ActivePlanetId))
                    return false;
                return true;
            }
        }

        public static bool IsActivePlanet(string planetId)
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            return anchor != null && !string.IsNullOrEmpty(anchor.ActivePlanetId) &&
                   string.Equals(anchor.ActivePlanetId, planetId, System.StringComparison.Ordinal);
        }
    }
}
