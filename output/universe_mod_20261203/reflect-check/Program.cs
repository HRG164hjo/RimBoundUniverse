using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

internal static class Program
{
    private static int failures;

    private static void Main()
    {
        string path = @"C:/Applications/Steam/steamapps/common/RimWorld/Assembly-CSharp.dll";
        Assembly asm = Assembly.LoadFrom(path);
        Type[] all;
        try { all = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { all = ex.Types.Where(t => t != null).ToArray(); }

        Console.WriteLine("ASM " + asm.FullName);
        Check("v3.7 faction UI local function", CheckFactionUi(asm, all));
        Check("v3.9 faction generator rules", CheckFactionGenerator(asm));
        Check("v3.9 map generator / sky patches", CheckMapAndSky(asm));
        Check("v3.9 permanent condition injection", CheckPermaCondition(asm));
        Check("v3.9 inspect panel patch targets", CheckInspect(asm));
        Check("v3.9 layer chain patch targets", CheckLayers(asm));

        Console.WriteLine(failures == 0 ? "ALL REFLECTION CHECKS PASSED" : failures + " REFLECTION CHECK(S) FAILED");
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }

    private static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        if (!ok) failures++;
    }

    private static bool CheckFactionUi(Assembly asm, Type[] all)
    {
        Type type = asm.GetType("RimWorld.Planet.WorldFactionsUIUtility");
        if (type == null) return false;
        bool found = false;
        foreach (Type t in new[] { type }.Concat(type.GetNestedTypes(
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)))
        {
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.Instance |
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if ((m.Name ?? "").IndexOf("CanAddFaction", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (m.ReturnType.FullName != "Verse.AcceptanceReport") continue;
                Console.WriteLine("  UI " + t.FullName + "::" + m.Name + " static=" + m.IsStatic);
                found = true;
            }
        }
        return found;
    }

    private static bool CheckFactionGenerator(Assembly asm)
    {
        Type type = asm.GetType("RimWorld.FactionGenerator");
        Type layer = asm.GetType("RimWorld.Planet.PlanetLayer");
        Type factionDef = asm.GetType("RimWorld.FactionDef");
        Type listDef = typeof(List<>).MakeGenericType(factionDef ?? typeof(object));
        if (type == null || layer == null || factionDef == null) return false;

        MethodInfo canExist = type.GetMethod("CanExistOnLayer",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { layer, factionDef }, null);
        MethodInfo generate = type.GetMethod("GenerateFactionsIntoWorldLayer",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { layer, listDef }, null);
        MethodInfo create = type.GetMethod("CreateFactionAndAddToManager",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { layer, factionDef }, null);
        Console.WriteLine("  CanExistOnLayer=" + (canExist != null) + " private=" + (canExist != null && canExist.IsPrivate) +
                          " Generate=" + (generate != null) + " Create=" + (create != null));
        return canExist != null && generate != null && create != null;
    }

    private static bool CheckMapAndSky(Assembly asm)
    {
        Type mapGen = asm.GetType("Verse.MapGenerator");
        Type sky = asm.GetType("Verse.SkyManager");
        if (mapGen == null || sky == null) return false;
        MethodInfo generate = mapGen.GetMethod("GenerateMap", BindingFlags.Static | BindingFlags.Public);
        MethodInfo update = sky.GetMethod("SkyManagerUpdate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo force = sky.GetMethod("ForceSetCurSkyGlow", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        FieldInfo mapField = sky.GetField("map", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Console.WriteLine("  GenerateMap=" + (generate != null) + " SkyManagerUpdate=" + (update != null) +
                          " ForceSetCurSkyGlow=" + (force != null) + " mapField=" + (mapField != null));
        return generate != null && update != null && force != null && mapField != null;
    }

    private static bool CheckPermaCondition(Assembly asm)
    {
        Type scenPart = asm.GetType("RimWorld.ScenPart_PermaGameCondition");
        Type scenario = asm.GetType("RimWorld.Scenario");
        Type condition = asm.GetType("RimWorld.GameCondition_NoSunlight");
        if (scenPart == null || scenario == null || condition == null) return false;
        FieldInfo conditionField = scenPart.GetField("gameCondition", BindingFlags.Instance | BindingFlags.NonPublic);
        PropertyInfo allParts = scenario.GetProperty("AllParts", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        FieldInfo colors = condition.GetField("EclipseSkyColors", BindingFlags.Static | BindingFlags.Public);
        Console.WriteLine("  gameConditionField=" + (conditionField != null) +
                          " AllParts=" + (allParts != null) + " EclipseSkyColors=" + (colors != null));
        return conditionField != null && allParts != null && colors != null;
    }

    private static bool CheckInspect(Assembly asm)
    {
        Type tab = asm.GetType("RimWorld.Planet.WITab_Planet");
        if (tab == null) return false;
        MethodInfo fill = tab.GetMethod("FillTab", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo desc = tab.GetMethod("get_Desc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Console.WriteLine("  FillTab=" + (fill != null) + " get_Desc=" + (desc != null));
        return fill != null && desc != null;
    }

    private static bool CheckLayers(Assembly asm)
    {
        Type worldGrid = asm.GetType("RimWorld.Planet.WorldGrid");
        Type planetLayer = asm.GetType("RimWorld.Planet.PlanetLayer");
        Type worldGen = asm.GetType("RimWorld.Planet.WorldGenStep_Terrain");
        if (worldGrid == null || planetLayer == null || worldGen == null) return false;
        MethodInfo create = worldGrid.GetMethod("CreateRequiredLayers", BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo initialize = planetLayer.GetMethod("InitializeLayer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        FieldInfo radius = planetLayer.GetField("radius", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo subdivisions = planetLayer.GetField("subdivisions", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo tempNoise = worldGen.GetField("noiseTemperatureOffset", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo elevationNoise = worldGen.GetField("noiseElevation", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo biomeFrom = worldGen.GetMethod("BiomeFrom", BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        bool ok = create != null && initialize != null && radius != null && subdivisions != null &&
                  tempNoise != null && elevationNoise != null && biomeFrom != null;
        Console.WriteLine("  CreateRequiredLayers=" + (create != null) + " InitializeLayer=" + (initialize != null) +
                          " sizeFields=" + (radius != null && subdivisions != null) +
                          " terrainFields=" + (tempNoise != null && elevationNoise != null) +
                          " BiomeFrom=" + (biomeFrom != null));
        return ok;
    }
}
