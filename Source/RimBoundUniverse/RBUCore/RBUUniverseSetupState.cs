using System;
using System.Collections.Generic;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Result of the pre-scenario universe setup page. Consumed by the anchor's
    /// StartedNewGame so a new colony joins the chosen universe instead of
    /// silently minting one.
    /// </summary>
    public static class RBUUniverseSetupState
    {
        public static bool Completed;
        public static bool CreateNew;
        public static bool SetupPageShown;
        public static string UniverseId;
        public static string SeedText;
        public static readonly List<string> FactionDefNames = new List<string>();

        public static void ChooseExisting(string universeId)
        {
            Reset();
            Completed = true;
            CreateNew = false;
            UniverseId = universeId;
        }

        public static void CreateNewUniverse(string universeId, string seedText, IEnumerable<string> factionDefNames)
        {
            Reset();
            Completed = true;
            CreateNew = true;
            UniverseId = universeId;
            SeedText = seedText;
            if (factionDefNames != null) FactionDefNames.AddRange(factionDefNames);
        }

        public static void Cancel()
        {
            Reset();
            Completed = false;
        }

        public static void Reset()
        {
            Completed = false;
            CreateNew = false;
            UniverseId = null;
            SeedText = null;
            FactionDefNames.Clear();
            SetupPageShown = false;
        }

        public static void Consume()
        {
            Reset();
        }
    }
}
