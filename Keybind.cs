using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Microsoft.Xna.Framework.Input;

namespace SaS1ModOptions
{
    /// <summary>
    ///     A rebindable input combo.
    ///     Holds an optional keyboard combo (modifier key plus key) and an optional gamepad combo (modifier button plus button). Either device may be left unbound.
    ///     Evaluation is stateless, the caller is responsible for edge detection and throttling.
    ///     Persisted to a string config entry as KbMod|KbKey|PadMod|PadButton|Enabled.
    ///     Keyboard parts are Keys names, gamepad parts are the negative button codes used by
    ///     Salt and Sanctuary InputProfile.
    ///     None or 0 means unset.
    /// </summary>
    public sealed class Keybind
    {
        public const int PadA = -14;
        public const int PadB = -15;
        public const int PadX = -16;
        public const int PadY = -17;
        public const int PadLb = -20;
        public const int PadRb = -18;
        public const int PadLt = -21;
        public const int PadRt = -19;
        public const int PadLs = -28;
        public const int PadRs = -29;
        public const int PadStart = -22;
        public const int PadBack = -23;
        public const int PadDLeft = -10;
        public const int PadDRight = -11;
        public const int PadDUp = -12;
        public const int PadDDown = -13;

        private const Keys KeyNone = (Keys)0;

        public static readonly int[] PadCodes =
        [
            PadRs, PadLs, PadLb, PadRb, PadLt, PadRt, PadStart, PadBack,
            PadA, PadB, PadX, PadY, PadDLeft, PadDRight, PadDUp, PadDDown
        ];

        public Keys KbMod;
        public Keys KbKey;
        public int PadMod;
        public int PadButton;
        public bool Enabled = true;

        private string _lastRaw;

        public Keybind(ConfigEntry<string> cfg)
        {
            Config = cfg;
            SyncFromConfig();
        }

        public ConfigEntry<string> Config { get; }

        private void SyncFromConfig()
        {
            if (Config == null)
                return;

            var raw = Config.Value;
            if (raw == _lastRaw)
                return;

            Parse(raw);
            _lastRaw = raw;
        }

        private void Parse(string s)
        {
            KbMod = KeyNone;
            KbKey = KeyNone;
            PadMod = 0;
            PadButton = 0;
            Enabled = true;
            if (string.IsNullOrEmpty(s))
                return;

            var parts = s.Split('|');
            if (parts.Length >= 1)
                KbMod = ParseKey(parts[0]);
            if (parts.Length >= 2)
                KbKey = ParseKey(parts[1]);
            if (parts.Length >= 3)
                int.TryParse(parts[2], out PadMod);
            if (parts.Length >= 4)
                int.TryParse(parts[3], out PadButton);
            if (parts.Length >= 5)
                Enabled = parts[4] != "0";
        }

        private static Keys ParseKey(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "None" || s == "0")
                return KeyNone;

            try
            {
                return (Keys)Enum.Parse(typeof(Keys), s);
            }
            catch
            {
                return KeyNone;
            }
        }

        private static string KeyToStr(Keys k)
        {
            return k == KeyNone ? "None" : k.ToString();
        }

        public string Serialize()
        {
            return KeyToStr(KbMod) + "|" + KeyToStr(KbKey) + "|" + PadMod + "|" + PadButton + "|" +
                   (Enabled ? "1" : "0");
        }

        public void ToggleEnabled()
        {
            SyncFromConfig();
            Enabled = !Enabled;
            Save();
        }

        public void Save()
        {
            if (Config == null)
                return;

            var s = Serialize();
            Config.Value = s;
            _lastRaw = s;
            Config.ConfigFile.Save();
        }

        public void ResetToDefault()
        {
            if (Config == null)
                return;

            Parse(Config.DefaultValue as string);
            Save();
        }

        public bool HeldKeyboard(KeyboardState ks)
        {
            SyncFromConfig();
            if (!Enabled || KbKey == KeyNone || !ks.IsKeyDown(KbKey))
                return false;

            return KbMod == KeyNone || IsModDown(ks, KbMod);
        }

        public bool HeldGamepad(GamePadState gp)
        {
            SyncFromConfig();
            if (!Enabled || PadButton == 0 || !IsPadDown(gp, PadButton))
                return false;

            return PadMod == 0 || IsPadDown(gp, PadMod);
        }

        public bool Held(KeyboardState ks, GamePadState gp)
        {
            return HeldKeyboard(ks) || HeldGamepad(gp);
        }

        private static bool IsModDown(KeyboardState ks, Keys mod)
        {
            return mod switch
            {
                Keys.LeftControl or Keys.RightControl => ks.IsKeyDown(Keys.LeftControl) || ks.IsKeyDown(Keys.RightControl),
                Keys.LeftShift or Keys.RightShift => ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift),
                Keys.LeftAlt or Keys.RightAlt => ks.IsKeyDown(Keys.LeftAlt) || ks.IsKeyDown(Keys.RightAlt),
                _ => ks.IsKeyDown(mod)
            };
        }

        public static bool IsPadDown(GamePadState gp, int code)
        {
            return code switch
            {
                PadA => gp.Buttons.A == ButtonState.Pressed,
                PadB => gp.Buttons.B == ButtonState.Pressed,
                PadX => gp.Buttons.X == ButtonState.Pressed,
                PadY => gp.Buttons.Y == ButtonState.Pressed,
                PadLb => gp.Buttons.LeftShoulder == ButtonState.Pressed,
                PadRb => gp.Buttons.RightShoulder == ButtonState.Pressed,
                PadLt => gp.Triggers.Left > 0.5f,
                PadRt => gp.Triggers.Right > 0.5f,
                PadLs => gp.Buttons.LeftStick == ButtonState.Pressed,
                PadRs => gp.Buttons.RightStick == ButtonState.Pressed,
                PadStart => gp.Buttons.Start == ButtonState.Pressed,
                PadBack => gp.Buttons.Back == ButtonState.Pressed,
                PadDLeft => gp.DPad.Left == ButtonState.Pressed,
                PadDRight => gp.DPad.Right == ButtonState.Pressed,
                PadDUp => gp.DPad.Up == ButtonState.Pressed,
                PadDDown => gp.DPad.Down == ButtonState.Pressed,
                _ => false
            };
        }

        public string DisplayString()
        {
            SyncFromConfig();

            string keyboard = null;
            if (KbKey != KeyNone)
                keyboard = KbMod == KeyNone ? KeyName(KbKey) : KeyName(KbMod) + "+" + KeyName(KbKey);

            string pad = null;
            if (PadButton != 0)
                pad = PadMod == 0 ? PadName(PadButton) : PadName(PadMod) + "+" + PadName(PadButton);

            string combo;
            if (keyboard != null && pad != null)
                combo = keyboard + " / " + pad;
            else if (keyboard != null)
                combo = keyboard;
            else if (pad != null)
                combo = pad;
            else
                combo = "Unbound";

            return Enabled ? combo : combo + " [off]";
        }

        public static string KeyName(Keys k)
        {
            return k switch
            {
                Keys.LeftControl or Keys.RightControl => "Ctrl",
                Keys.LeftShift or Keys.RightShift => "Shift",
                Keys.LeftAlt or Keys.RightAlt => "Alt",
                _ => k.ToString()
            };
        }

        public static string PadName(int code)
        {
            return code switch
            {
                PadA => "A",
                PadB => "B",
                PadX => "X",
                PadY => "Y",
                PadLb => "LB",
                PadRb => "RB",
                PadLt => "LT",
                PadRt => "RT",
                PadLs => "LS",
                PadRs => "RS",
                PadStart => "Start",
                PadBack => "Back",
                PadDLeft => "DLeft",
                PadDRight => "DRight",
                PadDUp => "DUp",
                PadDDown => "DDown",
                _ => "?"
            };
        }

        /// <summary>
        ///     Stateful capture of a key or button combo across frames.
        ///     Inputs held when capture starts are ignored until released.
        ///     The combo is committed only once all capture inputs are released, so holding a key waits for the rest of the combo instead of binding at once.
        ///     The first input becomes the modifier and the last input becomes the key.
        /// </summary>
        public sealed class Capture
        {
            private readonly HashSet<Keys> _ignoreKb;
            private readonly HashSet<int> _ignorePad;
            private readonly List<Keys> _seqKb = [];
            private readonly HashSet<Keys> _seenKb = [];
            private readonly List<int> _seqPad = [];
            private readonly HashSet<int> _seenPad = [];

            public Capture(KeyboardState ks, GamePadState gp)
            {
                _ignoreKb = [];
                var keys = ks.GetPressedKeys();
                foreach (var key in keys)
                    _ignoreKb.Add(key);

                _ignorePad = SnapshotPad(gp);
            }

            public bool Poll(KeyboardState ks, GamePadState gp, Keybind target)
            {
                _ignoreKb.RemoveWhere(k => !ks.IsKeyDown(k));
                _ignorePad.RemoveWhere(c => !IsPadDown(gp, c));

                var anyHeld = false;

                var keys = ks.GetPressedKeys();
                foreach (var k in keys)
                {
                    if (_ignoreKb.Contains(k))
                        continue;

                    anyHeld = true;
                    if (_seenKb.Add(k))
                        _seqKb.Add(k);
                }

                foreach (var c in PadCodes)
                {
                    if (!IsPadDown(gp, c) || _ignorePad.Contains(c))
                        continue;

                    anyHeld = true;
                    if (_seenPad.Add(c))
                        _seqPad.Add(c);
                }

                if ((_seqKb.Count == 0 && _seqPad.Count == 0) || anyHeld)
                    return false;

                if (_seqKb.Count > 0)
                {
                    target.KbMod = KeyNone;
                    target.KbKey = _seqKb[_seqKb.Count - 1];
                    if (_seqKb.Count >= 2)
                    {
                        var modifier = KeyNone;
                        var key = KeyNone;
                        foreach (var seqKey in _seqKb)
                        {
                            if (IsKbModifier(seqKey))
                                modifier = seqKey;
                            else
                                key = seqKey;
                        }

                        if (modifier != KeyNone && key != KeyNone)
                        {
                            target.KbMod = modifier;
                            target.KbKey = key;
                        }
                        else
                        {
                            target.KbMod = _seqKb[0];
                            target.KbKey = _seqKb[_seqKb.Count - 1];
                        }
                    }
                }

                if (_seqPad.Count <= 0) return true;
                target.PadMod = _seqPad.Count >= 2 ? _seqPad[0] : 0;
                target.PadButton = _seqPad[_seqPad.Count - 1];

                return true;
            }
        }

        private static HashSet<int> SnapshotPad(GamePadState gp)
        {
            HashSet<int> set = [];
            foreach (var padCode in PadCodes)
            {
                if (IsPadDown(gp, padCode))
                    set.Add(padCode);
            }

            return set;
        }

        private static bool IsKbModifier(Keys k)
        {
            return k is Keys.LeftControl or Keys.RightControl or Keys.LeftShift or Keys.RightShift or Keys.LeftAlt or Keys.RightAlt;
        }
    }
}
