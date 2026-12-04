using System;

namespace Verse
{
    public static class GenFilePaths
    {
        public static string SaveDataFolderPath = string.Empty;
    }
}

namespace RimBoundUniverse.RBUCore
{
    internal static class RBULog
    {
        internal static void Message(string message) { }
        internal static void Warning(string message) { }
        internal static void Error(string message) { Console.WriteLine("LOG ERROR: " + message); }
        internal static void Dev(string message) { }
    }
}
