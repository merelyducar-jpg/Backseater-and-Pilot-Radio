using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace PilotRadio
{
    /// <summary>
    /// The door to the sounds of combat. They need a good deal of the game's weapons, so after an update they may be the first to go, and then nothing
    /// in Combat may even be touched: a missing type there would take the voice with it.
    /// </summary>
    internal static class Fight
    {
        private static bool _on;

        public static void Hook(Harmony harmony)
        {
            try
            {
                Plugin.Log.LogInfo(HookThem(harmony));
                _on = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"The sounds of combat aren't on the radio: they don't fit this version of the game. {e}");
            }
        }

        public static void Begin(Bleed bleed, float size)
        {
            if (_on)
                try { BeginThem(bleed, size); }
                catch (Exception e) when (e is MissingMemberException || e is TypeLoadException) { Off(e); }
        }

        public static void End()
        {
            if (_on)
                try { EndThem(); }
                catch (Exception e) when (e is MissingMemberException || e is TypeLoadException) { Off(e); }
        }

        public static void Tick()
        {
            if (_on)
                try { TickThem(); }
                catch (Exception e) when (e is MissingMemberException || e is TypeLoadException) { Off(e); }
        }

        private static void Off(Exception e)
        {
            _on = false;
            Plugin.Log.LogWarning($"The sounds of combat are off: they don't fit this version of the game. {e.Message}");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string HookThem(Harmony harmony) => Combat.Hook(harmony);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BeginThem(Bleed bleed, float size) => Combat.Begin(bleed, size);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void EndThem() => Combat.End();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TickThem() => Combat.Tick();
    }
}
