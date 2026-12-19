using System;
using System.Collections.Generic;
using DialogEdit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using ProjectTower.gamestate;
using ProjectTower.hud;
using ProjectTower.menu;
using ProjectTower.menu.levels;
using ProjectTower.player;

namespace SaS1ModOptions
{
    /// <summary>
    ///     Injects the Mod Options level into the game's fixed menu level table and adds a Mods entry above the exit entries in the main menu, the pause menu and the options menu.
    ///     The level itself draws and updates entirely on its own, so no vanilla menu items are reused.
    ///     The item is found by text at selection time, so Dev Tools can insert its own entry before or after this one without invalidating an index.
    /// </summary>
    [HarmonyPatch]
    internal static class MenuPatch
    {
        public const int ModOptionsLevel = 44;
        public const int ReservedDevToolsLevel = 45;
        public const string ModsItemText = "Mods";
        private const string DevToolsItemText = "Dev Tools";
        private const int RequiredLevelCount = 46;

        private const int MainLevel = 1;
        private const int PauseLevel = 17;
        private const int OptionsLevel = 19;
        private const int PausePanelCategory = 26;

        private static readonly Action<MenuMgr, float, Rectangle> DrawMenus =
            AccessTools.MethodDelegate<Action<MenuMgr, float, Rectangle>>(AccessTools.Method(typeof(MenuMgr), "Draw"));

        // The language screen rewrites the Options menu by hardcoded index, which lands on the inserted Mods row.
        // Keep the inserted item reference so the postfix can restore its text.
        private static readonly Dictionary<MenuLevel, MenuItem> InsertedModsItems = new();

        [HarmonyPatch(typeof(MenuMgr), "Init")]
        [HarmonyPostfix]
        // ReSharper disable once InconsistentNaming
        public static void Init_Postfix(MenuMgr __instance)
        {
            try
            {
                if (__instance.menuLevel.Length < RequiredLevelCount)
                    Array.Resize(ref __instance.menuLevel, RequiredLevelCount);

                if (__instance.menuLevel[ModOptionsLevel] is not LevelModOptions)
                    __instance.menuLevel[ModOptionsLevel] = new LevelModOptions();

                // DevTools takes this slot when installed.
                // Until then the placeholder keeps MenuMgr.Update safe because it dereferences every entry of the array.
                __instance.menuLevel[ReservedDevToolsLevel] ??= new MenuLevel();

                if (__instance.menuLevel.Length > MainLevel)
                    EnsureModsItem(__instance.menuLevel[MainLevel], LocStrings.GetLocStr(240));
                if (__instance.menuLevel.Length > PauseLevel)
                    EnsureModsItem(__instance.menuLevel[PauseLevel], LocStrings.GetLocStr(1124));
                if (__instance.menuLevel.Length > OptionsLevel)
                    EnsureModsItem(__instance.menuLevel[OptionsLevel], LocStrings.GetLocStr(223));

                if (SaS1ModOptions.Instance != null)
                    SaS1ModOptions.Instance.Log.LogInfo("Menu injection complete.");
            }
            catch (Exception ex)
            {
                if (SaS1ModOptions.Instance != null)
                    SaS1ModOptions.Instance.Log.LogError("Menu injection failed: " + ex);
            }
        }

        [HarmonyPatch(typeof(ChangeLanguage), "ResetMenuStrings")]
        [HarmonyPostfix]
        public static void ChangeLanguage_ResetMenuStrings_Postfix(Player p)
        {
            if (p?.menuMgr?.menuLevel == null)
                return;

            if (p.menuMgr.menuLevel.Length <= OptionsLevel)
                return;

            var level = p.menuMgr.menuLevel[OptionsLevel];
            if (level == null)
                return;

            if (!InsertedModsItems.TryGetValue(level, out var item) || item == null)
                return;

            var index = Array.IndexOf(level.item, item);
            if (index < 0)
                return;

            level.ResetItemString(index, ModsItemText);
        }

        private static int EnsureModsItem(MenuLevel level, string beforeText)
        {
            if (level?.item == null)
                return -1;

            var existing = FindItemIndex(level, ModsItemText);
            if (existing >= 0)
            {
                InsertedModsItems[level] = level.item[existing];
                return existing;
            }

            var insertAt = FindItemIndex(level, beforeText);
            if (insertAt < 0)
                insertAt = level.item.Length;

            // Keep Mods above Dev Tools when both menus are installed, regardless of load order.
            var devTools = FindItemIndex(level, DevToolsItemText);
            if (devTools >= 0 && devTools < insertAt)
                insertAt = devTools;

            if (insertAt > level.item.Length)
                insertAt = level.item.Length;

            var items = new MenuItem[level.item.Length + 1];
            for (var i = 0; i < insertAt; i++)
                items[i] = level.item[i];

            items[insertAt] = new MenuItem(insertAt, ModsItemText);

            for (var i = insertAt; i < level.item.Length; i++)
                items[i + 1] = level.item[i];

            level.item = items;
            Reindex(level);
            InsertedModsItems[level] = items[insertAt];
            return insertAt;
        }

        private static void Reindex(MenuLevel level)
        {
            for (var i = 0; i < level.item.Length; i++)
                level.item[i].idx = i;
        }

        private static int FindItemIndex(MenuLevel level, string text)
        {
            if (level?.item == null || text == null)
                return -1;

            for (var i = 0; i < level.item.Length; i++)
            {
                var item = level.item[i];
                if (item?.str == null || item.str.Length == 0 || item.str[0] == null)
                    continue;

                if (item.str[0].ToString() == text)
                    return i;
            }

            return -1;
        }

        private static bool IsSelected(MenuLevel level, string text)
        {
            var index = FindItemIndex(level, text);
            return index >= 0 && level.selected == index;
        }

        [HarmonyPatch(typeof(Main), "Select")]
        [HarmonyPrefix]
        // ReSharper disable once InconsistentNaming
        public static bool Main_Select_Prefix(Main __instance, Player p)
        {
            if (IsSelected(__instance, ModsItemText))
            {
                Open(p);
                return false;
            }

            // The vanilla switch uses fixed indices.
            // The new entries sit above Exit, so handle the shifted exit by text and keep the original action.
            if (!IsSelected(__instance, LocStrings.GetLocStr(240))) return true;
            p?.menuMgr.DoLevelTrans(2);
            return false;

        }

        [HarmonyPatch(typeof(Pause), "Select")]
        [HarmonyPrefix]
        // ReSharper disable once InconsistentNaming
        public static bool Pause_Select_Prefix(Pause __instance, Player p)
        {
            if (IsSelected(__instance, ModsItemText))
            {
                Open(p);
                return false;
            }

            if (IsSelected(__instance, LocStrings.GetLocStr(1124)))
            {
                p?.menuMgr.DoLevelTrans(18);
                return false;
            }

            if (!IsSelected(__instance, LocStrings.GetLocStr(240))) return true;
            p?.menuMgr.DoLevelTrans(42);
            return false;

        }

        [HarmonyPatch(typeof(Options), "Select")]
        [HarmonyPrefix]
        // ReSharper disable once InconsistentNaming
        public static bool Options_Select_Prefix(Options __instance, Player p)
        {
            if (IsSelected(__instance, ModsItemText))
            {
                Open(p);
                return false;
            }

            if (!IsSelected(__instance, LocStrings.GetLocStr(223))) return true;
            p?.menuMgr.DoLevelTrans(GameStateManager.gameState == 1 ? 17 : 1);

            return false;

        }

        /// <summary>
        ///     The pause panel draws the vanilla select and back hint below any menu it hosts, under the Mod Options tooltip.
        ///     While this menu is visible, draw only the panel and its menus because the menu has its own controls footer.
        ///     __runOriginal is false when another menu mod already drew the panel.
        /// </summary>
        [HarmonyPatch(typeof(InvPicker), "Draw")]
        [HarmonyPrefix]
        // ReSharper disable InconsistentNaming
        public static bool InvPicker_Draw_Prefix(InvPicker __instance, float scale, Rectangle dRect, Player ___p,
            bool __runOriginal)
        // ReSharper restore InconsistentNaming
        {
            if (!__runOriginal)
                return false;

            var levels = ___p?.menuMgr?.menuLevel;
            if (__instance.category != PausePanelCategory || levels == null || levels.Length <= ModOptionsLevel ||
                levels[ModOptionsLevel].alpha <= 0f)
                return true;

            dRect.X += (int)(__instance.alpha * 20f);
            InterfaceRender.DrawRect(dRect, __instance.alpha * 0.7f, 4);
            DrawMenus(___p.menuMgr, scale, dRect);
            return false;
        }

        private static void Open(Player p)
        {
            if (p?.menuMgr?.menuLevel == null)
                return;

            if (p.menuMgr.menuLevel.Length <= ModOptionsLevel)
                return;

            var level = p.menuMgr.menuLevel[ModOptionsLevel];
            if (level is not LevelModOptions)
            {
                level = new LevelModOptions();
                p.menuMgr.menuLevel[ModOptionsLevel] = level;
            }

            var parent = p.menuMgr.curLev;
            ((LevelModOptions)level).Prepare(p, parent);

            // DoLevelTrans reads showParent to decide whether the child becomes current immediately.
            level.showParent = parent;
            p.menuMgr.DoLevelTrans(ModOptionsLevel);
        }
    }
}
