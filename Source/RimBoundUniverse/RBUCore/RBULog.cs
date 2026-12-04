using Verse;

namespace RimBoundUniverse.RBUCore
{
    internal static class RBULog
    {
        private const string Prefix = "[RBU] ";

        internal static void Message(string message)
        {
            Log.Message(Prefix + message);
        }

        internal static void Warning(string message)
        {
            Log.Warning(Prefix + message);
        }

        internal static void Error(string message)
        {
            Log.Error(Prefix + message);
        }

        internal static void Dev(string message)
        {
            if (Prefs.DevMode) Log.Message(Prefix + "[DEV] " + message);
        }
    }
}
