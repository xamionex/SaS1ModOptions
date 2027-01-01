using System;
using BepInEx.Configuration;

namespace SaS1ModOptions
{
    /// <summary>
    ///     Stable entry point for mods that do not reference this assembly.
    ///     Every parameter that is a BepInEx type is passed as object, so a caller can reach this class by reflection and still work when Mod Options is not installed.
    ///     Callers should scan AppDomain.CurrentDomain.GetAssemblies() for the type "SaS1ModOptions.SaS1ModOptionsApi" and invoke the methods by name.
    /// </summary>
    public static class SaS1ModOptionsApi
    {
        /// <summary>
        ///     Registers a config entry.
        ///     Returns false when the entry is null, the entry is not a ConfigEntryBase, or the mod name or display name is empty.
        /// </summary>
        public static bool Register(object entry, string modName, string category, string displayName,
            int order, bool perPlayer, string[] acceptableValues, bool showAsPercent)
        {
            if (entry is not ConfigEntryBase configEntry || string.IsNullOrEmpty(modName) || string.IsNullOrEmpty(displayName))
                return false;

            SaS1ModOptions.RegisterConfig(configEntry, modName, category, displayName, order, perPlayer,
                acceptableValues, showAsPercent);
            return true;
        }

        /// <summary>
        ///     Registers a number config entry with the lowest and highest value the menu can set, null means no limit.
        ///     Returns false in the same cases as Register, and when minValue is higher than maxValue.
        ///     It is not an overload of Register, because looking up "Register" by name would then fail with an ambiguous match.
        /// </summary>
        public static bool RegisterNumber(object entry, string modName, string category, string displayName,
            int order, double? minValue, double? maxValue, bool perPlayer, bool showAsPercent)
        {
            if (entry is not ConfigEntryBase configEntry || string.IsNullOrEmpty(modName) ||
                string.IsNullOrEmpty(displayName) || minValue > maxValue)
                return false;

            SaS1ModOptions.RegisterConfig(configEntry, modName, category, displayName, order, minValue, maxValue,
                perPlayer, showAsPercent);
            return true;
        }

        /// <summary>
        ///     Registers a keybind config entry.
        ///     The entry must use the "KbMod|KbKey|PadMod|PadButton|Enabled" string format.
        /// </summary>
        public static bool RegisterKeybind(object entry, string modName, string category, string displayName,
            int order)
        {
            if (entry is not ConfigEntry<string> configEntry || string.IsNullOrEmpty(modName) || string.IsNullOrEmpty(displayName))
                return false;

            SaS1ModOptions.RegisterKeybind(configEntry, modName, category, displayName, order);
            return true;
        }

        /// <summary>
        ///     Builds the label of a registered option from its current value, {value} in the label is replaced with the value text.
        ///     The function runs every frame and can return null for the registered label, pass null to remove it.
        ///     Returns false when the entry is not registered.
        /// </summary>
        public static bool SetDisplayName(object entry, Func<object, string> getDisplayName)
        {
            return SaS1ModOptions.SetNameText(entry as ConfigEntryBase, getDisplayName);
        }

        /// <summary>
        ///     Builds the value text of a registered option from its current value.
        ///     The function runs every frame and can return null for the normal text, pass null to remove it.
        ///     Returns false when the entry is not registered.
        /// </summary>
        public static bool SetValueText(object entry, Func<object, string> getValueText)
        {
            return SaS1ModOptions.SetValueText(entry as ConfigEntryBase, getValueText);
        }

        /// <summary>
        ///     Shows or hides a registered option, also while the menu is open.
        ///     Returns false when the entry is not registered.
        /// </summary>
        public static bool SetVisibility(object entry, bool visible)
        {
            return SaS1ModOptions.UpdateRows(entry as ConfigEntryBase, row => row.Hidden = !visible);
        }

        /// <summary>
        ///     Shows or hides the value on the right side of a registered option, {value} in its label still shows it.
        ///     Returns false when the entry is not registered.
        /// </summary>
        public static bool SetValueVisibility(object entry, bool visible)
        {
            return SaS1ModOptions.UpdateRows(entry as ConfigEntryBase, row => row.ValueHidden = !visible);
        }

        /// <summary>
        ///     Returns the ConfigEntryBase that belongs to a player for a per-player entry, creating it on first access.
        ///     Returns the global entry for entries that are not per-player.
        /// </summary>
        public static object GetPlayerEntry(object entry, int playerId)
        {
            return entry is not ConfigEntryBase configEntry ? null : SaS1ModOptions.GetPlayerConfigEntry(configEntry, playerId);
        }
    }
}
