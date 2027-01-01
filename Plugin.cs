using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Timers;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.NET.Common;

namespace SaS1ModOptions
{
    [BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
    public class SaS1ModOptions : BasePlugin
    {
        internal static SaS1ModOptions Instance;

        internal static readonly List<RegisteredConfig> RegisteredConfigs = [];

        internal static ConfigEntry<bool> WrapDown;
        internal static ConfigEntry<bool> WrapUp;
        internal static ConfigEntry<bool> RememberLastPosition;
        internal static ConfigEntry<float> MenuWidth;
        internal static ConfigEntry<float> MenuHeight;
        internal static ConfigEntry<string> SwitchModKey;
        internal static Keybind SwitchModKeyBind;

        private FileSystemWatcher _configWatcher;
        private Timer _debounceTimer;

        public override void Load()
        {
            Instance = this;

            WrapDown = Config.Bind("Navigation", "WrapDown", true,
                "When on, pressing down on the last setting wraps around to the top of the list.");
            WrapUp = Config.Bind("Navigation", "WrapUp", true,
                "When on, pressing up on the top tab row wraps around to the bottom of the list.");
            RememberLastPosition = Config.Bind("Navigation", "RememberLastPosition", true,
                "When on, reopening the menu restores the last mod, category and setting.");
            SwitchModKey = Config.Bind("Navigation", "SwitchModKey", "None|None|0|0|1",
                "Optional key or button combo that switches to the next mod tab while the menu is open.");
            MenuWidth = Config.Bind("Appearance", "MenuWidth", 1.0f,
                new ConfigDescription("Width of the full screen Mod Options menu. The in game menu uses the pause panel size.",
                    new AcceptableValueRange<float>(0.5f, 2f)));
            MenuHeight = Config.Bind("Appearance", "MenuHeight", 1.0f,
                new ConfigDescription("Height of the full screen Mod Options menu. The in game menu uses the pause panel size.",
                    new AcceptableValueRange<float>(0.5f, 1.6f)));

            RegisterConfig(WrapDown, "Mod Options", "Navigation", "Wrap Around When Going Down", 1);
            RegisterConfig(WrapUp, "Mod Options", "Navigation", "Wrap Around When Going Up", 2);
            RegisterConfig(RememberLastPosition, "Mod Options", "Navigation", "Remember Last Position", 3);
            RegisterKeybind(SwitchModKey, "Mod Options", "Navigation", "Switch Mod Tab", 4);
            if (RegisteredConfigs.Count > 0)
                SwitchModKeyBind = RegisteredConfigs[RegisteredConfigs.Count - 1].Keybind;
            RegisterConfig(MenuWidth, "Mod Options", "Appearance", "Menu Width", 1);
            RegisterConfig(MenuHeight, "Mod Options", "Appearance", "Menu Height", 2);

            StartConfigWatcher();

            HarmonyInstance.PatchAll();
            Log.LogInfo(PluginInfo.PluginName + " v" + PluginInfo.PluginVersion + " loaded.");
        }

        public override bool Unload()
        {
            if (_configWatcher != null)
            {
                _configWatcher.Dispose();
                _configWatcher = null;
            }

            if (_debounceTimer != null)
            {
                _debounceTimer.Dispose();
                _debounceTimer = null;
            }

            HarmonyInstance.UnpatchSelf();
            return true;
        }

        private void StartConfigWatcher()
        {
            var configDirectory = Path.GetDirectoryName(Config.ConfigFilePath);
            var configFileName = Path.GetFileName(Config.ConfigFilePath);
            if (string.IsNullOrEmpty(configDirectory) || string.IsNullOrEmpty(configFileName))
                return;

            _configWatcher = new FileSystemWatcher(configDirectory, configFileName);
            _configWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size;
            _configWatcher.EnableRaisingEvents = true;
            _configWatcher.Changed += OnConfigFileChanged;

            _debounceTimer = new Timer(1000.0);
            _debounceTimer.AutoReset = false;
            _debounceTimer.Elapsed += OnConfigReload;
        }

        private void OnConfigFileChanged(object sender, FileSystemEventArgs e)
        {
            if (_debounceTimer == null)
                return;

            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void OnConfigReload(object sender, ElapsedEventArgs e)
        {
            try
            {
                Config.Reload();
                Log.LogInfo("Configuration reloaded.");
            }
            catch (Exception ex)
            {
                Log.LogError("Configuration reload failed: " + ex);
            }
        }

        /// <summary>
        ///     For a global config entry that was registered as perPlayer, returns the player specific entry.
        ///     The entry is created on first access and falls back to the global value.
        /// </summary>
        public static ConfigEntryBase GetPlayerConfigEntry(ConfigEntryBase globalEntry, int playerId)
        {
            if (globalEntry == null)
                return null;

            var registered = RegisteredConfigs.FirstOrDefault(t => t.GlobalEntry == globalEntry);

            if (registered == null)
            {
                LogError("Config entry " + globalEntry.Definition.Key + " is not registered with SaS1ModOptions.");
                return globalEntry;
            }

            if (registered.IsPerPlayer) return registered.GetEntryForPlayer(playerId);
            LogWarning("Config entry " + globalEntry.Definition.Key + " is not per-player. Returning the global entry.");
            return globalEntry;

        }

        private static void LogError(string message)
        {
            Instance?.Log.LogError(message);
        }

        private static void LogWarning(string message)
        {
            Instance?.Log.LogWarning(message);
        }

        public static void RegisterConfig(ConfigEntryBase entry, string modName, string displayName, int order = 0,
            bool perPlayer = false, string[] acceptableValues = null, bool showAsPercent = false)
        {
            RegisterConfig(entry, modName, null, displayName, order, perPlayer, acceptableValues, showAsPercent);
        }

        public static void RegisterConfig(ConfigEntryBase entry, string modName, string displayName, int order)
        {
            RegisterConfig(entry, modName, null, displayName, order, false, null, false);
        }

        /// <summary>
        ///     String entries whose value is four comma separated numbers in R,G,B,A format are
        ///     shown as color rows with a channel editor. R, G and B use 0-255, A uses 0-1.
        /// </summary>
        public static void RegisterConfig(ConfigEntryBase entry, string modName, string category, string displayName,
            int order = 0, bool perPlayer = false, string[] acceptableValues = null, bool showAsPercent = false)
        {
            if (entry == null)
                return;

            RegisteredConfigs.Add(new RegisteredConfig(entry, modName, category, displayName, order, perPlayer,
                acceptableValues, null, showAsPercent));
        }

        /// <summary>
        ///     Registers a number option with a minimum and maximum value, without a category.
        ///     See the overload with a category for the parameters.
        /// </summary>
        public static void RegisterConfig(ConfigEntryBase entry, string modName, string displayName, int order,
            double? minValue, double? maxValue = null, bool perPlayer = false, bool showAsPercent = false)
        {
            RegisterConfig(entry, modName, null, displayName, order, minValue, maxValue, perPlayer, showAsPercent);
        }

        /// <summary>
        ///     Registers a number option with a minimum and maximum value.
        ///     The limits apply to changes made in the menu.
        ///     Bind the entry with an <see cref="AcceptableValueRange{T}" /> to also limit values from the config file.
        /// </summary>
        /// <param name="entry">The config entry to show. Types that are not numbers ignore the limits.</param>
        /// <param name="modName">Mod name shown in the top tab row.</param>
        /// <param name="category">Category shown in the second tab row. When null, the mod name is used.</param>
        /// <param name="displayName">Label shown next to the value, {value} in it is replaced with the value text.</param>
        /// <param name="order">Ascending sort order within the mod.</param>
        /// <param name="minValue">Lowest value the menu can set, or null for no minimum. Use whole numbers for whole number entries.</param>
        /// <param name="maxValue">Highest value the menu can set, or null for no maximum. Use whole numbers for whole number entries.</param>
        /// <param name="perPlayer">When true, each local co-op player gets their own copy of the setting.</param>
        /// <param name="showAsPercent">When true, decimal values are shown as a percentage. The limits stay raw, so a maximum of 2 is 200%.</param>
        // minValue has no default on purpose, because calls without limits would then be ambiguous with the overloads above.
        public static void RegisterConfig(ConfigEntryBase entry, string modName, string category, string displayName,
            int order, double? minValue, double? maxValue = null, bool perPlayer = false, bool showAsPercent = false)
        {
            if (entry == null)
                return;

            if (minValue > maxValue)
                throw new ArgumentException("minValue " + minValue + " is higher than maxValue " + maxValue + " for \"" + displayName + "\".");

            RegisteredConfigs.Add(new RegisteredConfig(entry, modName, category, displayName, order, perPlayer, null,
                null, showAsPercent)
            {
                MinValue = minValue,
                MaxValue = maxValue
            });
        }

        public static void RegisterKeybind(ConfigEntry<string> entry, string modName, string displayName, int order = 0)
        {
            RegisterKeybind(entry, modName, null, displayName, order);
        }

        public static void RegisterKeybind(ConfigEntry<string> entry, string modName, string category, string displayName,
            int order = 0)
        {
            if (entry == null)
                return;

            RegisteredConfigs.Add(new RegisteredConfig(entry, modName, category, displayName, order, false, null,
                new Keybind(entry), false));
        }

        /// <summary>
        ///     Changes the label of a registered option, also while the menu is open.
        ///     Rows keep the position they have with the label they were registered with.
        /// </summary>
        /// <param name="entry">The config entry that was registered.</param>
        /// <param name="displayName">New label, {value} in it is replaced with the value text. Null restores the registered label.</param>
        public static void SetDisplayName(ConfigEntryBase entry, string displayName)
        {
            SetNameText(entry, displayName == null ? null : _ => displayName);
        }

        /// <summary>
        ///     Builds the label of a registered option from its current value.
        ///     Rows keep the position they have with the label they were registered with.
        /// </summary>
        /// <param name="entry">The config entry that was registered.</param>
        /// <param name="getDisplayName">
        ///     Gets the current value and returns the label, {value} in it is replaced with the value text.
        ///     Runs on the game thread every frame, so it must be fast.
        ///     For per-player options it gets the value of the player who has the menu open.
        ///     Return null for the registered label, or pass null to remove the function.
        /// </param>
        public static void SetDisplayName<T>(ConfigEntry<T> entry, Func<T, string> getDisplayName)
        {
            SetNameText(entry, getDisplayName == null ? null : value => getDisplayName((T)value));
        }

        /// <summary>
        ///     Builds the value text of a registered option from its current value, for example "Off" instead of 0.
        ///     This only changes the text, not the value.
        /// </summary>
        /// <param name="entry">The config entry that was registered.</param>
        /// <param name="getValueText">
        ///     Gets the current value and returns the text shown on the right side of the row and for {value} in the label.
        ///     Runs on the game thread every frame, so it must be fast.
        ///     For per-player options it gets the value of the player who has the menu open.
        ///     Return null for the normal text, or pass null to remove the function.
        /// </param>
        public static void SetValueText<T>(ConfigEntry<T> entry, Func<T, string> getValueText)
        {
            SetValueText((ConfigEntryBase)entry, getValueText == null ? null : value => getValueText((T)value));
        }

        /// <summary>
        ///     Shows or hides a registered option, also while the menu is open.
        ///     This only hides the row, the setting keeps its value.
        ///     Tabs without any visible rows are hidden too.
        /// </summary>
        /// <param name="entry">The config entry that was registered.</param>
        /// <param name="visible">False hides the option. Options are visible until this is called.</param>
        public static void SetVisibility(ConfigEntryBase entry, bool visible)
        {
            UpdateRows(entry, row => row.Hidden = !visible);
        }

        /// <summary>
        ///     Shows or hides the value on the right side of a registered option, also while the menu is open.
        ///     The option can still be changed, and {value} in its label still shows the value.
        ///     The prompts for rebinding a key and editing a color are always shown.
        /// </summary>
        /// <param name="entry">The config entry that was registered.</param>
        /// <param name="visible">False hides the value. Values are visible until this is called.</param>
        public static void SetValueVisibility(ConfigEntryBase entry, bool visible)
        {
            UpdateRows(entry, row => row.ValueHidden = !visible);
        }

        /// <summary>
        ///     Returns false when the entry is not registered, like SetNameText and SetValueText below.
        /// </summary>
        internal static bool UpdateRows(ConfigEntryBase entry, Action<RegisteredConfig> update)
        {
            var rows = FindRows(entry);
            rows.ForEach(update);
            return rows.Count > 0;
        }

        internal static bool SetNameText(ConfigEntryBase entry, Func<object, string> getText)
        {
            var text = getText == null ? null : new RowText("Display name", getText);
            return UpdateRows(entry, row => row.NameText = text);
        }

        internal static bool SetValueText(ConfigEntryBase entry, Func<object, string> getText)
        {
            var text = getText == null ? null : new RowText("Value text", getText);
            return UpdateRows(entry, row => row.ValueText = text);
        }

        /// <summary>
        ///     The rows of a config entry, logs an error when there are none.
        /// </summary>
        private static List<RegisteredConfig> FindRows(ConfigEntryBase entry)
        {
            // Button rows have no entry, so null must not match them.
            var rows = RegisteredConfigs.Where(row => entry != null && row.GlobalEntry == entry).ToList();
            if (rows.Count == 0)
                LogError("Config entry " + (entry?.Definition.Key ?? "null") + " is not registered with SaS1ModOptions.");
            return rows;
        }

        /// <summary>
        ///     Registers a button row that is not tied to a config entry.
        ///     Accept or a left click runs <paramref name="activate" />.
        ///     The callbacks run on the game thread, <paramref name="label" />, <paramref name="value" /> and <paramref name="visible" /> every frame, so they must be fast.
        /// </summary>
        /// <param name="modName">Mod name shown in the top tab row.</param>
        /// <param name="category">Category shown in the second tab row. When null, the mod name is used.</param>
        /// <param name="label">Text shown on the left side of the row. Rows with the same order are sorted by the label they have when the menu opens.</param>
        /// <param name="value">Text shown on the right side of the row. Can be null.</param>
        /// <param name="activate">Called when the row is used. Can be null for a row that only shows text.</param>
        /// <param name="order">Ascending sort order within the mod.</param>
        /// <param name="description">Text shown below the menu while the row is selected.</param>
        /// <param name="visible">When it returns false the row is hidden, also while the menu is open. Null means always visible.</param>
        public static void RegisterAction(string modName, string category, Func<string> label, Func<string> value,
            Action activate, int order = 0, string description = null, Func<bool> visible = null)
        {
            if (label == null)
                throw new ArgumentNullException(nameof(label));

            RegisteredConfigs.Add(new RegisteredConfig(null, modName, category, null, order, false, null, null, false)
            {
                Action = new ActionRow(label, value, activate, description, visible)
            });
        }

        /// <summary>
        ///     The callbacks of a button row, see RegisterAction.
        /// </summary>
        internal sealed class ActionRow(
            Func<string> label,
            Func<string> value,
            Action activate,
            string description,
            Func<bool> visible)
        {
            public string Label => label() ?? "";
            public string Value => value?.Invoke() ?? "";
            public string Description => description ?? "";
            public bool Visible => visible?.Invoke() ?? true;

            public void Activate()
            {
                try
                {
                    activate?.Invoke();
                }
                catch (Exception ex)
                {
                    LogError("Action \"" + Label + "\" failed: " + ex);
                }
            }
        }

        /// <summary>
        ///     Text that a mod builds from the current value, see SetDisplayName and SetValueText.
        /// </summary>
        internal sealed class RowText(string kind, Func<object, string> getText)
        {
            private bool _failed;

            /// <summary>
            ///     Returns null when the row should show its normal text.
            /// </summary>
            public string Get(ConfigEntryBase entry)
            {
                try
                {
                    return getText(entry.BoxedValue);
                }
                catch (Exception ex)
                {
                    // This runs every frame, so only the first error is logged.
                    if (!_failed)
                        LogError(kind + " of \"" + entry.Definition.Key + "\" failed: " + ex);
                    _failed = true;
                    return null;
                }
            }
        }

        public sealed class RegisteredConfig(
            ConfigEntryBase entry,
            string modName,
            string category,
            string displayName,
            int order,
            bool perPlayer,
            string[] acceptableValues,
            Keybind keybind,
            bool showAsPercent)
        {
            private readonly Dictionary<int, ConfigEntryBase> _playerEntries = new();

            /// <summary>
            ///     Null for button rows.
            /// </summary>
            public ConfigEntryBase GlobalEntry { get; private set; } = entry;
            public string ModName { get; private set; } = modName;
            public string Category { get; private set; } = string.IsNullOrEmpty(category) ? modName : category;

            /// <summary>
            ///     The label from the registration, the menu shows NameText instead when a mod has set it.
            /// </summary>
            public string DisplayName => Action != null ? Action.Label : displayName;

            /// <summary>
            ///     Null when the mod did not change the text.
            /// </summary>
            internal RowText NameText { get; set; }
            internal RowText ValueText { get; set; }

            /// <summary>
            ///     Set by mods, see SetVisibility and SetValueVisibility.
            /// </summary>
            internal bool Hidden { get; set; }
            internal bool ValueHidden { get; set; }

            public int Order { get; private set; } = order;
            public bool IsPerPlayer { get; private set; } = perPlayer;
            public bool IsPercent { get; private set; } = showAsPercent;
            public string[] AcceptableValues { get; private set; } = acceptableValues;
            public Keybind Keybind { get; private set; } = keybind;
            public bool IsKeybind => Keybind != null;

            /// <summary>
            ///     Set when this row is a button without a config entry.
            /// </summary>
            internal ActionRow Action { get; set; }

            internal bool IsVisible => !Hidden && (Action == null || Action.Visible);

            /// <summary>
            ///     Limits for numbers changed in the menu, null means no limit.
            /// </summary>
            internal double? MinValue { get; set; }
            internal double? MaxValue { get; set; }

            /// <summary>
            ///     Keeps a number between MinValue and MaxValue.
            /// </summary>
            internal double Clamp(double value)
            {
                if (value < MinValue)
                    return MinValue.Value;
                return value > MaxValue ? MaxValue.Value : value;
            }

            public ConfigEntryBase GetEntryForPlayer(int playerId)
            {
                if (!IsPerPlayer)
                    return GlobalEntry;

                if (_playerEntries.TryGetValue(playerId, out var existing))
                    return existing;

                var playerKey = GlobalEntry.Definition.Key + "_P" + (playerId + 1);
                var playerEntry = BindLike(GlobalEntry.ConfigFile, GlobalEntry.SettingType,
                    GlobalEntry.Definition.Section, playerKey, GlobalEntry.BoxedValue, GlobalEntry.Description);
                _playerEntries[playerId] = playerEntry;
                return playerEntry;
            }

            private static ConfigEntryBase BindLike(ConfigFile file, Type type, string section, string key,
                object defaultValue, ConfigDescription description)
            {
                var methods = typeof(ConfigFile).GetMethods(BindingFlags.Public | BindingFlags.Instance);
                var bind = (from method in methods where method.Name == "Bind" && method.IsGenericMethodDefinition let parameters = method.GetParameters() where parameters.Length == 3 && parameters[0].ParameterType == typeof(ConfigDefinition) select method).FirstOrDefault();

                if (bind == null)
                    throw new MissingMethodException("ConfigFile.Bind", "ConfigDefinition, T, ConfigDescription");

                var typed = bind.MakeGenericMethod(type);
                try
                {
                    return (ConfigEntryBase)typed.Invoke(file,
                        [new ConfigDefinition(section, key), defaultValue, description]);
                }
                catch (TargetInvocationException ex)
                {
                    throw ex.InnerException ?? ex;
                }
            }
        }
    }
}
