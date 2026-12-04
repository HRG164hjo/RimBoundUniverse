namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Guards for cross-planet transitions. Only one World is ever active, so
    /// maintenance components from other mods must not write state while the
    /// active-planet identity is ambiguous.
    /// </summary>
    public static class RBUWorldContext
    {
        public static bool AllowWnaMaintenance = true;

        public static bool IsActivePlanet(string planetId)
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            return anchor != null && !string.IsNullOrEmpty(anchor.ActivePlanetId) &&
                   string.Equals(anchor.ActivePlanetId, planetId, System.StringComparison.Ordinal);
        }
    }
}
