using HarmonyLib;
using ProjectTower.hud;

namespace SaS1ModOptions
{
    /// <summary>
    ///     A frame counter that increments once per game update.
    ///     MouseMgr.Update runs once per frame before any player or menu update, so it is a reliable tick for input de-duplication.
    /// </summary>
    internal static class MenuClock
    {
        public static int Frame;
    }

    [HarmonyPatch(typeof(MouseMgr), "Update")]
    internal static class MenuClockPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            MenuClock.Frame++;
        }
    }
}
