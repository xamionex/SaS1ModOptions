using System;
using System.Reflection;
using HarmonyLib;
using ProjectTower.audio;

namespace SaS1ModOptions
{
    /// <summary>
    ///     The game's menu sounds are internal, so call them through reflection once and cache delegates.
    ///     If a method is missing the helper stays silent instead of breaking the menu.
    /// </summary>
    internal static class MenuSound
    {
        private static readonly Action SelectAction = Create("PlaySelect");
        private static readonly Action AcceptAction = Create("PlayAccept");
        private static readonly Action CancelAction = Create("PlayCancel");

        public static void PlaySelect()
        {
            SelectAction?.Invoke();
        }

        public static void PlayAccept()
        {
            AcceptAction?.Invoke();
        }

        public static void PlayCancel()
        {
            CancelAction?.Invoke();
        }

        private static Action Create(string name)
        {
            try
            {
                var method = AccessTools.Method(typeof(Sound), name);
                if (method == null)
                    return null;

                return (Action)Delegate.CreateDelegate(typeof(Action), method);
            }
            catch
            {
                return null;
            }
        }
    }
}
