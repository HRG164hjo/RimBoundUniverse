using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Adds a visible "RBU star map" gizmo to a selected player Gravship so the
    /// cross-planet travel flow is discoverable without developer mode.
    /// </summary>
    [HarmonyPatch(typeof(WorldObject), "GetGizmos")]
    internal static class Patch_GravshipGizmo
    {
        private static readonly Texture2D StarMapIcon = ContentFinder<Texture2D>.Get("UI/Commands/Allies", true);

        private static void Postfix(WorldObject __instance, ref IEnumerable<Gizmo> __result)
        {
            Gravship ship = __instance as Gravship;
            if (ship == null || ship.Faction != Faction.OfPlayer) return;
            if (!UniverseMapWindow.HasAnchor) return;

            Command_Action command = new Command_Action
            {
                defaultLabel = "RBU star map",
                defaultDesc = "Open the RimBound Universe star map to travel to another planet in this system or universe.",
                icon = StarMapIcon,
                action = delegate
                {
                    Find.WindowStack.Add(new UniverseMapWindow());
                }
            };
            List<Gizmo> list = new List<Gizmo>(__result);
            list.Add(command);
            __result = list;
        }
    }
}
