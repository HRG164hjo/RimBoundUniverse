using System;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.11: fix the NRE logged once per newly generated planet/moon.
    ///
    /// Vanilla <c>GameComponent_Anomaly.StartedNewGame</c> ends with
    /// <code>monolith = Find.AnyPlayerHomeMap.listerThings.ThingsOfDef(...)</code>.
    /// An RBU destination game is deliberately mapless: the Gravship is still in
    /// flight and the landing map is generated later, so AnyPlayerHomeMap is null.
    /// GameComponentUtility catches the exception and logs it as an ERROR, then
    /// proceeds - which is exactly the "one NRE on new planet generation" in the
    /// log.
    ///
    /// The patch only takes over while RBUDestinationGameBuilder is installing a
    /// mapless game. It replays the two map-independent parts of vanilla's method
    /// (level change notification + harbinger tree timer) and skips just the
    /// monolith lookup. Once the ship lands, vanilla's map generation path looks
    /// up the monolith again, so nothing is lost.
    /// </summary>
    [HarmonyPatch(typeof(GameComponent_Anomaly), "StartedNewGame")]
    internal static class Patch_AnomalyStartedNewGameInMaplessGame
    {
        private static readonly MethodInfo LevelChanged =
            AccessTools.Method(typeof(GameComponent_Anomaly), "Notify_LevelChanged");
        private static readonly FieldInfo NextHarbingerTick =
            AccessTools.Field(typeof(GameComponent_Anomaly), "nextHarbingerTreeCheckTick");
        private static readonly FieldInfo HarbingerInterval =
            AccessTools.Field(typeof(GameComponent_Anomaly), "HarbingerTreeCheckIntervalHours");

        private static bool Prefix(GameComponent_Anomaly __instance)
        {
            // Never touch the ordinary (map-owning) new game path.
            if (!RBUDestinationGameBuilder.InMaplessNewGame || Find.AnyPlayerHomeMap != null) return true;
            if (!ModsConfig.AnomalyActive) return false;

            try
            {
                LevelChanged?.Invoke(__instance, new object[] { true });

                float hours = 12f;
                object range = HarbingerInterval?.GetValue(null);
                if (range is FloatRange floatRange) hours = floatRange.RandomInRange;
                NextHarbingerTick?.SetValue(__instance,
                    Find.TickManager.TicksGame + Mathf.RoundToInt(hours * 2500f));
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not initialise the Anomaly component without a home map: " + ex.Message);
            }
            return false;
        }
    }
}
