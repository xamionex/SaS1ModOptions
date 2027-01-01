using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using MapEdit;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using ProjectTower;
using ProjectTower.config;
using ProjectTower.gamestate;
using ProjectTower.hud;
using ProjectTower.menu.levels;
using ProjectTower.player;

namespace SaS1ModOptions
{
    /// <summary>
    ///     The Mod Options menu.
    ///     It is a plain MenuLevel that replaces the vanilla item list with a custom tabbed settings browser.
    ///     Draw and Update are fully overridden, but the alpha and transition handling mirrors MenuLevel.Update so the level fades in and out like vanilla.
    /// </summary>
    public class LevelModOptions : MenuLevel
    {
        private const float BasePanelHeight = 400f;
        private const float BaseTabHeight = 24f;
        private const float BaseItemHeight = 30f;
        private const float BaseFooterLine = 17f;
        private const int FooterLines = 2;
        private const int MaxTooltipLines = 2;

        // Small menu heights are raised until this many options fit.
        private const int MinVisibleRows = 3;

        // Replaced with the value text in labels.
        private const string ValueToken = "{value}";

        private List<SaS1ModOptions.RegisteredConfig> _allConfigs =
            [];

        private List<SaS1ModOptions.RegisteredConfig> _displayedConfigs =
            [];

        private List<string> _modTabs = [];
        private List<string> _catTabs = [];

        private int _currentModIndex;
        private int _currentCatIndex;
        private int _selectedIndex;
        private int _scrollIndex;
        private int _visibleRows = 8;
        private int _lastSelectedIndex = -1;
        private int _edgeNextMs;
        private bool _edgeScrolling;

        private enum TabFocus
        {
            Mods,
            Cats,
            List
        }

        private TabFocus _tabFocus = TabFocus.List;

        private int _currentPlayerId;

        // Step size used to change number and color options.
        private enum FineTuning
        {
            Finest,
            Fine,
            Rough
        }

        private FineTuning _fineTuning = FineTuning.Fine;

        // Step sizes in the order of FineTuning.
        // Percentages are shown without decimals, so they never change by less than 1 percent.
        // Whole numbers can not change by less than 1, so Finest and Fine are the same for them.
        private static readonly double[] DecimalSteps = [0.01, 0.05, 0.5];
        private static readonly double[] PercentSteps = [0.01, 0.05, 0.1];
        private static readonly double[] WholeNumberSteps = [1.0, 1.0, 10.0];
        private static readonly float[] ColorSteps = [1f, 5f, 10f];
        private static readonly float[] ColorAlphaSteps = [0.01f, 0.05f, 0.1f];

        private int _lastInputFrame = -1;
        private Vector2 _lastMousePos;
        private bool _switchHeld;
        private bool _shiftHeld;
        private bool _ctrlHeld;
        private bool _zHeld;
        private bool _xHeld;

        private SaS1ModOptions.RegisteredConfig _rebindingConfig;
        private Keybind.Capture _rebindCapture;

        private SaS1ModOptions.RegisteredConfig _colorEditConfig;
        private int _colorComponent;

        private Rectangle[] _modTabHitRects = [];
        private Rectangle[] _catTabHitRects = [];
        private readonly List<ItemHit> _itemHitRects = [];

        // Last-position memory is shared across instances so reopening the menu returns to the same mod, category and option.
        // Not stored as positions, because those change when mods hide rows.
        private static string _lastMod;
        private static readonly Dictionary<string, string> LastCatByMod = new();
        private static readonly Dictionary<string, SaS1ModOptions.RegisteredConfig> LastSelectedByCat = new();

        private struct ItemHit
        {
            public int Index;
            public Rectangle Rect;
        }

        public LevelModOptions()
        {
            item = [];
            hijackDraw = true;
            showParent = -1;
        }

        /// <summary>
        ///     Called before the level transition starts.
        ///     Rebuilds the tab and option lists from whatever mods registered before this point.
        /// </summary>
        public void Prepare(Player p, int parentLevel)
        {
            showParent = parentLevel;
            _currentPlayerId = p.ID;
            _rebindingConfig = null;
            _rebindCapture = null;
            _colorEditConfig = null;
            _colorComponent = 0;
            _fineTuning = FineTuning.Fine;
            _tabFocus = TabFocus.List;
            _lastInputFrame = -1;
            _switchHeld = false;
            _selectedIndex = 0;
            _scrollIndex = 0;
            _lastSelectedIndex = -1;
            _edgeNextMs = 0;
            _edgeScrolling = false;

            var keyboard = GlobalInputMgr.ks;
            _shiftHeld = IsShift(keyboard);
            _ctrlHeld = IsCtrl(keyboard);
            _zHeld = keyboard.IsKeyDown(Keys.Z);
            _xHeld = keyboard.IsKeyDown(Keys.X);

            _allConfigs = [.. SaS1ModOptions.RegisteredConfigs];
            _allConfigs.Sort(CompareConfigs);

            _modTabs = GetVisibleMods();

            _currentModIndex = SaS1ModOptions.RememberLastPosition.Value ? Math.Max(0, _modTabs.IndexOf(_lastMod)) : 0;

            _currentCatIndex = 0;
            RefreshDisplayedConfigs();

            if (!SaS1ModOptions.RememberLastPosition.Value || _modTabs.Count <= 0 ||
                _currentModIndex >= _modTabs.Count) return;
            if (!LastCatByMod.TryGetValue(_modTabs[_currentModIndex], out var lastCat) ||
                !_catTabs.Contains(lastCat)) return;

            _currentCatIndex = _catTabs.IndexOf(lastCat);
            RefreshDisplayedConfigs();
        }

        private static int CompareConfigs(SaS1ModOptions.RegisteredConfig a,
            SaS1ModOptions.RegisteredConfig b)
        {
            var result = string.Compare(a.ModName, b.ModName, StringComparison.OrdinalIgnoreCase);
            if (result != 0)
                return result;

            result = a.Order.CompareTo(b.Order);
            return result != 0 ? result : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        }

        private void RefreshDisplayedConfigs()
        {
            _lastSelectedIndex = -1;
            _edgeNextMs = 0;
            _edgeScrolling = false;
            if (_modTabs.Count == 0)
            {
                _catTabs.Clear();
                _displayedConfigs.Clear();
                _selectedIndex = 0;
                _scrollIndex = 0;
                return;
            }

            if (_currentModIndex < 0)
                _currentModIndex = 0;
            if (_currentModIndex >= _modTabs.Count)
                _currentModIndex = _modTabs.Count - 1;

            var mod = _modTabs[_currentModIndex];
            _catTabs = GetVisibleCategories(mod);

            if (_currentCatIndex < 0)
                _currentCatIndex = 0;
            if (_currentCatIndex >= _catTabs.Count)
                _currentCatIndex = 0;

            if (_catTabs.Count == 0)
            {
                _displayedConfigs.Clear();
                _selectedIndex = 0;
                _scrollIndex = 0;
                return;
            }

            var cat = _catTabs[_currentCatIndex];
            _displayedConfigs = [.. _allConfigs.Where(cfg => cfg.ModName == mod && cfg.Category == cat && cfg.IsVisible)];

            var selectedIndex = 0;
            if (SaS1ModOptions.RememberLastPosition.Value)
            {
                if (LastSelectedByCat.TryGetValue(mod + "/" + cat, out var last))
                    selectedIndex = Math.Max(0, _displayedConfigs.IndexOf(last));
            }

            _selectedIndex = selectedIndex;
            _scrollIndex = 0;
            _fineTuning = FineTuning.Fine;
        }

        // Mods and categories without visible rows get no tab.
        private List<string> GetVisibleMods()
        {
            return [.. _allConfigs.Where(cfg => cfg.IsVisible).Select(cfg => cfg.ModName).Distinct()];
        }

        private List<string> GetVisibleCategories(string mod)
        {
            return [.. _allConfigs.Where(cfg => cfg.ModName == mod && cfg.IsVisible).Select(cfg => cfg.Category).Distinct()];
        }

        /// <summary>
        ///     Applies tabs that appeared or disappeared while the menu is open, keeping the same mod and category selected.
        ///     Returns false when the selected one is gone, its neighbor is shown then.
        /// </summary>
        private bool RefreshVisibleTabs()
        {
            var mods = GetVisibleMods();
            if (!mods.SequenceEqual(_modTabs))
            {
                var index = _modTabs.Count > 0 ? mods.IndexOf(_modTabs[_currentModIndex]) : -1;
                _modTabs = mods;
                _modTabHitRects = [];
                _currentModIndex = index >= 0 ? index : Clamp(_currentModIndex, 0, Math.Max(0, mods.Count - 1));
                if (index < 0)
                {
                    _lastMod = mods.ElementAtOrDefault(_currentModIndex);
                    ShowNeighborTab(0);
                    return false;
                }
            }

            if (_modTabs.Count == 0)
                return false;

            var cats = GetVisibleCategories(_modTabs[_currentModIndex]);
            if (cats.SequenceEqual(_catTabs))
                return true;

            var catIndex = cats.IndexOf(_catTabs[_currentCatIndex]);
            if (catIndex < 0)
            {
                ShowNeighborTab(Math.Min(_currentCatIndex, cats.Count - 1));
                return false;
            }

            _catTabs = cats;
            _catTabHitRects = [];
            _currentCatIndex = catIndex;
            if (_tabFocus == TabFocus.Cats && cats.Count <= 1)
                _tabFocus = TabFocus.List;
            return true;
        }

        private void ShowNeighborTab(int category)
        {
            // The recorded rects belong to the old tabs and rows, the next Draw records them again.
            _catTabHitRects = [];
            _itemHitRects.Clear();
            _currentCatIndex = category;
            RefreshDisplayedConfigs();
            RememberCategory();
            if (_tabFocus == TabFocus.Cats && _catTabs.Count <= 1)
                _tabFocus = TabFocus.List;
        }

        /// <summary>
        ///     Applies rows that were shown or hidden while the menu is open, keeping the same row selected.
        /// </summary>
        private void RefreshVisibleRows()
        {
            if (!RefreshVisibleTabs())
                return;

            var mod = _modTabs[_currentModIndex];
            var cat = _catTabs[_currentCatIndex];
            List<SaS1ModOptions.RegisteredConfig> rows =
                [.. _allConfigs.Where(cfg => cfg.ModName == mod && cfg.Category == cat && cfg.IsVisible)];
            if (rows.SequenceEqual(_displayedConfigs))
                return;

            var selected = _selectedIndex < _displayedConfigs.Count ? _displayedConfigs[_selectedIndex] : null;
            _displayedConfigs = rows;
            // The recorded rects belong to the old rows, the next Draw records them again.
            _itemHitRects.Clear();
            var index = rows.IndexOf(selected);
            SetSelected(index >= 0 ? index : _selectedIndex);
            EnsureVisible();
        }

        private void SwitchMod(int direction, bool lastCategory = false)
        {
            if (_modTabs.Count == 0)
                return;

            _currentModIndex = (_currentModIndex + direction + _modTabs.Count) % _modTabs.Count;
            _lastMod = _modTabs[_currentModIndex];
            _currentCatIndex = 0;
            RefreshDisplayedConfigs();

            if (lastCategory && _catTabs.Count > 1)
            {
                _currentCatIndex = _catTabs.Count - 1;
                RefreshDisplayedConfigs();
            }

            RememberCategory();
            EnsureVisible();
        }

        private void CycleCategories(int direction)
        {
            if (_catTabs.Count > 1)
            {
                var next = _currentCatIndex + direction;
                if (next < 0 || next >= _catTabs.Count)
                {
                    // Wrapping left lands on the last category of the previous mod.
                    SwitchMod(direction, next < 0);
                    return;
                }

                _currentCatIndex = next;
                RememberCategory();
                RefreshDisplayedConfigs();
                EnsureVisible();
                return;
            }

            SwitchMod(direction, direction < 0);
        }

        private void SwitchTab(int direction)
        {
            var hasCategories = _catTabs.Count > 1;

            if (_tabFocus == TabFocus.Mods)
                SwitchMod(direction, direction < 0);
            else if (hasCategories)
                CycleCategories(direction);
            else
                SwitchMod(direction, direction < 0);

            MenuSound.PlaySelect();
        }

        private void RememberCategory()
        {
            if (_modTabs.Count > 0 && _currentModIndex >= 0 && _currentModIndex < _modTabs.Count)
                LastCatByMod[_modTabs[_currentModIndex]] = _catTabs.ElementAtOrDefault(_currentCatIndex);
        }

        private ConfigEntryBase GetActiveEntry(SaS1ModOptions.RegisteredConfig config)
        {
            return config.GetEntryForPlayer(_currentPlayerId);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min)
                return min;
            return value > max ? max : value;
        }

        public override void Update(Player p, int id)
        {
            if (p.menuMgr.curLev == id)
            {
                if (showParent > -1)
                    p.menuMgr.menuLevel[showParent].alpha = 1f;

                switch (p.menuMgr.transMode)
                {
                    case 0:
                        alpha = 1f;
                        break;
                    case 1:
                    case 3:
                        alpha = 1f - p.menuMgr.transFrame;
                        break;
                    case 2:
                    case 4:
                        alpha = p.menuMgr.transFrame;
                        return;
                    default:
                        return;
                }
            }
            else
            {
                alpha = 0f;
                return;
            }

            if (HUD.IsDialogActive(p))
                return;

            // Game updates normally call a menu once per frame, but several inventory paths can
            // call the same menu manager twice. Only act on the first call of each frame.
            if (MenuClock.Frame == _lastInputFrame)
                return;
            _lastInputFrame = MenuClock.Frame;

            if (_rebindCapture != null)
            {
                HandleRebindCapture(p);
                return;
            }

            if (p.menuMgr.transMode != 0)
                return;

            _currentPlayerId = p.ID;

            HandleInput(p);
        }

        private void HandleInput(Player p)
        {
            if (_allConfigs.Count == 0)
            {
                if (p.keyBCancel)
                    Close(p);
                return;
            }

            if (_colorEditConfig != null)
            {
                HandleColorEditInput(p);
                return;
            }

            RefreshVisibleRows();

            if (HandleMouseInput(p))
                return;

            var switchKey = SaS1ModOptions.SwitchModKeyBind;
            if (switchKey != null && _modTabs.Count > 1)
            {
                var held = switchKey.Held(GlobalInputMgr.ks, GetPlayerGamePad(p));
                switch (held)
                {
                    case true when !_switchHeld:
                        _switchHeld = true;
                        SwitchMod(1);
                        MenuSound.PlaySelect();
                        return;
                    case false:
                        _switchHeld = false;
                        break;
                }
            }

            var keyboard = GlobalInputMgr.ks;
            var shift = IsShift(keyboard);
            var ctrl = IsCtrl(keyboard);
            var shiftPressed = shift && !_shiftHeld;
            var ctrlPressed = ctrl && !_ctrlHeld;
            _shiftHeld = shift;
            _ctrlHeld = ctrl;

            if ((shiftPressed || ctrlPressed) && _modTabs.Count > 1)
            {
                SwitchMod(shiftPressed ? -1 : 1);
                MenuSound.PlaySelect();
                return;
            }

            if ((p.keyStatsLeft || p.keyStatsRight) && _modTabs.Count > 1)
            {
                SwitchMod(p.keyStatsRight ? 1 : -1);
                MenuSound.PlaySelect();
                return;
            }

            var z = keyboard.IsKeyDown(Keys.Z);
            var x = keyboard.IsKeyDown(Keys.X);
            var zPressed = z && !_zHeld;
            var xPressed = x && !_xHeld;
            _zHeld = z;
            _xHeld = x;

            if (zPressed || xPressed)
            {
                SwitchTab(xPressed ? 1 : -1);
                return;
            }

            if (p.keyCatLeft || p.keyCatRight)
            {
                SwitchTab(p.keyCatRight ? 1 : -1);
                return;
            }

            if (p.keyUp || p.keyDown)
            {
                var up = p.keyUp;
                switch (_tabFocus)
                {
                    case TabFocus.Mods:
                        if (up)
                        {
                            if (!SaS1ModOptions.WrapUp.Value || _displayedConfigs.Count == 0)
                                return;

                            _tabFocus = TabFocus.List;
                            SetSelected(_displayedConfigs.Count - 1);
                        }
                        else
                        {
                            _tabFocus = _catTabs.Count > 1 ? TabFocus.Cats : TabFocus.List;
                        }

                        MenuSound.PlaySelect();
                        EnsureVisible();
                        return;

                    case TabFocus.Cats:
                        _tabFocus = up ? TabFocus.Mods : TabFocus.List;
                        MenuSound.PlaySelect();
                        return;

                    case TabFocus.List:
                        if (_displayedConfigs.Count == 0)
                            return;

                        if (up && _selectedIndex == 0)
                        {
                            _tabFocus = _catTabs.Count > 1 ? TabFocus.Cats : TabFocus.Mods;
                            MenuSound.PlaySelect();
                            return;
                        }

                        break;
                }

                if (_displayedConfigs.Count == 0)
                    return;

                if (up)
                {
                    if (_selectedIndex > 0)
                        SetSelected(_selectedIndex - 1);
                    else if (SaS1ModOptions.WrapUp.Value)
                        SetSelected(_displayedConfigs.Count - 1);
                    else
                        return;
                }
                else
                {
                    if (_selectedIndex < _displayedConfigs.Count - 1)
                        SetSelected(_selectedIndex + 1);
                    else if (SaS1ModOptions.WrapDown.Value)
                        SetSelected(0);
                    else
                        return;
                }

                _fineTuning = FineTuning.Fine;
                MenuSound.PlaySelect();
                EnsureVisible();
                return;
            }

            if (p.keyBCancel)
            {
                Close(p);
                return;
            }

            if (_displayedConfigs.Count == 0)
                return;

            var config = _displayedConfigs[_selectedIndex];

            if (config.Action != null)
            {
                if (p.keyAccept)
                    RunAction(config);
                return;
            }

            // Backspace and the controller X button both raise keyXInfo.
            // Keyboard Tab also raises it, but that case was consumed by the tab handling above.
            if (p.keyXInfo)
            {
                ResetOption(config);
                MenuSound.PlaySelect();
                return;
            }

            if (config.IsKeybind)
            {
                if (p.keyAccept)
                {
                    BeginRebind(p, config);
                    return;
                }

                if (p.keyYToggle)
                {
                    config.Keybind.ToggleEnabled();
                    MenuSound.PlaySelect();
                    return;
                }
            }

            if (p.keyAccept)
            {
                if (config.IsKeybind)
                    return;

                if (IsColorConfig(config))
                {
                    BeginColorEdit(config);
                    return;
                }

                if (IsBool(config) || IsEnumOrList(config))
                {
                    ChangeValue(config, true, _fineTuning);
                    return;
                }

                CycleFineTuning();
                MenuSound.PlaySelect();
                return;
            }

            if (!p.keyLeft && !p.keyRight) return;
            
            if (config.IsKeybind)
                return;

            if (IsColorConfig(config))
            {
                BeginColorEdit(config);
                return;
            }

            ChangeValue(config, p.keyRight, _fineTuning);
        }

        private bool HandleMouseInput(Player p)
        {
            if (p.ID != GameStateManager.mainPlayerIdx)
                return false;

            var mouse = MouseMgr.mLoc;
            var moved = mouse != _lastMousePos;
            _lastMousePos = mouse;

            var leftClick = MouseMgr.isClick;
            var rightClick = MouseMgr.isRightClick;

            if (MouseMgr.isScrollUp > 0f || MouseMgr.isScrollDown > 0f)
            {
                var up = MouseMgr.isScrollUp > 0f;
                MouseMgr.isScrollUp = 0f;
                MouseMgr.isScrollDown = 0f;

                if (_displayedConfigs.Count > 0)
                {
                    var rows = Math.Max(1, _visibleRows);
                    var maxScroll = Math.Max(0, _displayedConfigs.Count - rows);
                    _scrollIndex = Clamp(_scrollIndex + (up ? 1 : -1), 0, maxScroll);
                    _tabFocus = TabFocus.List;
                    _fineTuning = FineTuning.Fine;
                    _edgeNextMs = unchecked(Environment.TickCount + 140);
                }

                return true;
            }

            if (!MouseMgr.isActive)
                return false;

            if (leftClick && _modTabHitRects != null)
            {
                for (var t = 0; t < _modTabHitRects.Length && t < _modTabs.Count; t++)
                {
                    if (!PointInRect(mouse, _modTabHitRects[t]))
                        continue;

                    MouseMgr.isClick = false;
                    if (t != _currentModIndex)
                    {
                        _currentModIndex = t;
                        _lastMod = _modTabs[t];
                        _currentCatIndex = 0;
                        RefreshDisplayedConfigs();
                        RememberCategory();
                        MenuSound.PlaySelect();
                    }

                    _tabFocus = TabFocus.Mods;
                    EnsureVisible();
                    return true;
                }
            }

            if (leftClick && _catTabHitRects != null)
            {
                for (var t = 0; t < _catTabHitRects.Length && t < _catTabs.Count; t++)
                {
                    if (!PointInRect(mouse, _catTabHitRects[t]))
                        continue;

                    MouseMgr.isClick = false;
                    if (t != _currentCatIndex)
                    {
                        _currentCatIndex = t;
                        RememberCategory();
                        RefreshDisplayedConfigs();
                        MenuSound.PlaySelect();
                    }

                    _tabFocus = TabFocus.Cats;
                    EnsureVisible();
                    return true;
                }
            }

            if (moved && !leftClick && !rightClick)
            {
                if (_catTabHitRects != null && _catTabs.Count > 1)
                {
                    for (var t = 0; t < _catTabHitRects.Length && t < _catTabs.Count; t++)
                    {
                        if (!PointInRect(mouse, _catTabHitRects[t])) continue;
                        
                        _tabFocus = TabFocus.Cats;
                        return false;
                    }
                }

                if (_modTabHitRects != null)
                {
                    for (var t = 0; t < _modTabHitRects.Length && t < _modTabs.Count; t++)
                    {
                        if (!PointInRect(mouse, _modTabHitRects[t])) continue;
                        
                        _tabFocus = TabFocus.Mods;
                        return false;
                    }
                }
            }

            foreach (var hit in _itemHitRects.Where(hit => PointInRect(mouse, hit.Rect)))
            {
                var hoverMoved = moved || _edgeScrolling;
                switch (hoverMoved)
                {
                    case true when hit.Index != _selectedIndex:
                        SetSelected(hit.Index);
                        _tabFocus = TabFocus.List;
                        MenuSound.PlaySelect();
                        break;
                    case true:
                        _tabFocus = TabFocus.List;
                        break;
                }

                switch (leftClick)
                {
                    case false when !rightClick:
                        return false;
                    case true:
                        MouseMgr.isClick = false;
                        break;
                }

                if (rightClick)
                    MouseMgr.isRightClick = false;

                if (hit.Index != _selectedIndex)
                {
                    SetSelected(hit.Index);
                    _tabFocus = TabFocus.List;
                }

                if (_displayedConfigs.Count == 0)
                    return true;

                var config = _displayedConfigs[_selectedIndex];
                if (config.Action != null)
                {
                    if (leftClick)
                        RunAction(config);
                }
                else if (config.IsKeybind)
                {
                    if (leftClick)
                    {
                        BeginRebind(p, config);
                    }
                    else
                    {
                        config.Keybind.ResetToDefault();
                        MenuSound.PlaySelect();
                    }
                }
                else if (IsColorConfig(config))
                {
                    BeginColorEdit(config);
                }
                else
                {
                    ChangeValue(config, leftClick, _fineTuning);
                }

                EnsureVisible();
                return true;
            }

            return false;
        }

        private static bool PointInRect(Vector2 point, Rectangle rect)
        {
            return point.X > rect.X && point.X < rect.Right && point.Y > rect.Y && point.Y < rect.Bottom;
        }

        // A player without a controller gets none, and Player 1 gets none while sharing a controller with the co-op player, because the game gives a shared controller to the co-op player.
        private static GamePadState GetPlayerGamePad(Player p)
        {
            var index = p.gamepadIdx;
            if (index is < 0 or > 3 ||
                GameStateManager.IsGamepadUsedByCoopPlayer(p.ID == GameStateManager.mainPlayerIdx ? 0 : 1, index))
                return default;

            return GamePad.GetState((PlayerIndex)index);
        }

        private void SetSelected(int index)
        {
            if (_displayedConfigs.Count == 0)
            {
                _selectedIndex = 0;
                return;
            }

            _selectedIndex = Clamp(index, 0, _displayedConfigs.Count - 1);

            if (_modTabs.Count > 0 && _currentModIndex < _modTabs.Count &&
                _catTabs.Count > 0 && _currentCatIndex < _catTabs.Count)
            {
                LastSelectedByCat[_modTabs[_currentModIndex] + "/" + _catTabs[_currentCatIndex]] =
                    _displayedConfigs[_selectedIndex];
            }
        }

        private void EnsureVisible()
        {
            if (_displayedConfigs.Count == 0)
            {
                _scrollIndex = 0;
                return;
            }

            var rows = Math.Max(1, _visibleRows);
            if (_selectedIndex < _scrollIndex)
                _scrollIndex = _selectedIndex;
            if (_selectedIndex >= _scrollIndex + rows)
                _scrollIndex = _selectedIndex - rows + 1;

            var maxScroll = Math.Max(0, _displayedConfigs.Count - rows);
            _scrollIndex = Clamp(_scrollIndex, 0, maxScroll);
        }

        private void Close(Player p)
        {
            // In game, PlayerInv.Update already plays the cancel sound for keyBCancel while the inventory menu is open, so only the main menu path needs an explicit sound.
            if (GameStateManager.gameState != 1)
                MenuSound.PlayCancel();

            var parent = showParent;
            if (parent >= 0 && parent < p.menuMgr.menuLevel.Length)
                p.menuMgr.DoLevelTrans(parent);
        }

        private static void RunAction(SaS1ModOptions.RegisteredConfig config)
        {
            MenuSound.PlayAccept();
            config.Action.Activate();
        }

        private void BeginRebind(Player p, SaS1ModOptions.RegisteredConfig config)
        {
            _rebindingConfig = config;
            _rebindCapture = new Keybind.Capture(GlobalInputMgr.ks, GetPlayerGamePad(p));
            MenuSound.PlayAccept();
        }

        private void HandleRebindCapture(Player p)
        {
            var keyboard = GlobalInputMgr.ks;
            _shiftHeld = IsShift(keyboard);
            _ctrlHeld = IsCtrl(keyboard);
            _zHeld = keyboard.IsKeyDown(Keys.Z);
            _xHeld = keyboard.IsKeyDown(Keys.X);

            if (keyboard.IsKeyDown(Keys.Escape))
            {
                EndRebind();
                if (GameStateManager.gameState != 1)
                    MenuSound.PlayCancel();
                return;
            }

            if (!_rebindCapture.Poll(keyboard, GetPlayerGamePad(p), _rebindingConfig.Keybind)) return;
            
            _rebindingConfig.Keybind.Save();
            EndRebind();
            MenuSound.PlayAccept();
        }

        private void EndRebind()
        {
            _rebindingConfig = null;
            _rebindCapture = null;
        }

        private void BeginColorEdit(SaS1ModOptions.RegisteredConfig config)
        {
            _colorEditConfig = config;
            _colorComponent = 0;
            _fineTuning = FineTuning.Fine;
            MenuSound.PlayAccept();
        }

        private void HandleColorEditInput(Player p)
        {
            var config = _colorEditConfig;
            if (config == null)
                return;

            if (p.keyBCancel)
            {
                _colorEditConfig = null;
                if (GameStateManager.gameState != 1)
                    MenuSound.PlayCancel();
                return;
            }

            if (p.keyAccept || p.keyYToggle)
            {
                CycleFineTuning();
                MenuSound.PlaySelect();
                return;
            }

            if (p.keyLeft || p.keyRight)
            {
                _colorComponent = (_colorComponent + (p.keyRight ? 1 : 3)) % 4;
                MenuSound.PlaySelect();
                return;
            }

            if (p.keyUp || p.keyDown)
            {
                AdjustColor(config, p.keyUp, _fineTuning);
                MenuSound.PlaySelect();
                return;
            }

            if (p.ID != GameStateManager.mainPlayerIdx || !MouseMgr.isActive)
                return;

            var wheelUp = MouseMgr.isScrollUp > 0f;
            var wheelDown = MouseMgr.isScrollDown > 0f;
            if (wheelUp || wheelDown)
            {
                MouseMgr.isScrollUp = 0f;
                MouseMgr.isScrollDown = 0f;
                AdjustColor(config, wheelDown, _fineTuning);
                MenuSound.PlaySelect();
                return;
            }

            var leftClick = MouseMgr.isClick;
            var rightClick = MouseMgr.isRightClick;
            if (!leftClick && !rightClick)
                return;

            MouseMgr.isClick = false;
            MouseMgr.isRightClick = false;

            if (!TryGetSelectedRowRect(out var row) || !PointInRect(MouseMgr.mLoc, row))
                return;

            AdjustColor(config, leftClick, _fineTuning);
            MenuSound.PlaySelect();
        }

        private void CycleFineTuning()
        {
            _fineTuning = _fineTuning == FineTuning.Rough ? FineTuning.Finest : _fineTuning + 1;
        }

        private void AdjustColor(SaS1ModOptions.RegisteredConfig config, bool increase, FineTuning tuning)
        {
            var entry = GetActiveEntry(config);
            if (!TryParseColor(entry.BoxedValue as string, out var r, out var g, out var b, out var a))
                return;

            var direction = increase ? 1f : -1f;
            var step = direction * ColorSteps[(int)tuning];
            switch (_colorComponent)
            {
                case 0:
                    r = ClampFloat(r + step, 0f, 255f);
                    break;
                case 1:
                    g = ClampFloat(g + step, 0f, 255f);
                    break;
                case 2:
                    b = ClampFloat(b + step, 0f, 255f);
                    break;
                default:
                    a = ClampFloat(a + direction * ColorAlphaSteps[(int)tuning], 0f, 1f);
                    break;
            }

            entry.BoxedValue = FormatColor(r, g, b, a);
            entry.ConfigFile.Save();
        }

        private static bool TryParseColor(string text, out float r, out float g, out float b, out float a)
        {
            r = 0f;
            g = 0f;
            b = 0f;
            a = 1f;

            if (string.IsNullOrWhiteSpace(text))
                return false;

            var parts = text.Split(',');
            if (parts.Length != 4)
                return false;

            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out r) ||
                !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out g) ||
                !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out b) ||
                !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out a))
                return false;

            return r is >= 0f and <= 255f && g is >= 0f and <= 255f &&
                   b is >= 0f and <= 255f && a is >= 0f and <= 1f;
        }

        private static string FormatColor(float r, float g, float b, float a)
        {
            r = ClampFloat(r, 0f, 255f);
            g = ClampFloat(g, 0f, 255f);
            b = ClampFloat(b, 0f, 255f);
            a = ClampFloat(a, 0f, 1f);

            return Math.Round(r, MidpointRounding.AwayFromZero)
                       .ToString("0", CultureInfo.InvariantCulture) + "," +
                   Math.Round(g, MidpointRounding.AwayFromZero)
                       .ToString("0", CultureInfo.InvariantCulture) + "," +
                   Math.Round(b, MidpointRounding.AwayFromZero)
                       .ToString("0", CultureInfo.InvariantCulture) + "," +
                   a.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private bool IsColorConfig(SaS1ModOptions.RegisteredConfig config)
        {
            if (config == null || config.IsKeybind || config.Action != null)
                return false;

            var entry = GetActiveEntry(config);
            if (entry.SettingType != typeof(string))
                return false;
            if (config.AcceptableValues is { Length: > 0 })
                return false;

            return TryParseColor(entry.BoxedValue as string, out _, out _, out _, out _);
        }

        private static float ClampFloat(float value, float min, float max)
        {
            if (value < min)
                return min;
            return value > max ? max : value;
        }

        private bool TryGetSelectedRowRect(out Rectangle rect)
        {
            foreach (var hit in _itemHitRects)
            {
                if (hit.Index != _selectedIndex)
                    continue;

                rect = hit.Rect;
                return true;
            }

            rect = default;
            return false;
        }

        private void ResetOption(SaS1ModOptions.RegisteredConfig config)
        {
            if (config.IsKeybind)
            {
                config.Keybind.ResetToDefault();
                return;
            }

            var entry = GetActiveEntry(config);
            entry.BoxedValue = config.GlobalEntry.DefaultValue;
            entry.ConfigFile.Save();
            _fineTuning = FineTuning.Fine;
        }

        private void ChangeValue(SaS1ModOptions.RegisteredConfig config, bool increase, FineTuning tuning)
        {
            var entry = GetActiveEntry(config);

            if (entry.SettingType == typeof(bool))
            {
                entry.BoxedValue = !(bool)entry.BoxedValue;
            }
            else if (entry.SettingType.IsEnum)
            {
                CycleEnum(entry, increase);
            }
            else if (entry.SettingType == typeof(string))
            {
                if (!CycleString(config, entry, increase))
                    return;
            }
            else if (IsNumeric(entry.SettingType))
            {
                StepNumber(config, entry, increase, tuning);
            }
            else
            {
                return;
            }

            entry.ConfigFile.Save();
            MenuSound.PlaySelect();
        }

        private static bool IsNumeric(Type type)
        {
            return type == typeof(int) || type == typeof(long) || type == typeof(short) ||
                   type == typeof(byte) || type == typeof(uint) || type == typeof(ulong) ||
                   type == typeof(ushort) || type == typeof(sbyte) || type == typeof(float) ||
                   type == typeof(double) || type == typeof(decimal);
        }

        private static void CycleEnum(ConfigEntryBase entry, bool forward)
        {
            var values = Enum.GetValues(entry.SettingType);
            if (values.Length == 0)
                return;

            var index = Array.IndexOf(values, entry.BoxedValue);
            if (index < 0)
                index = 0;
            else
                index = forward ? (index + 1) % values.Length : (index - 1 + values.Length) % values.Length;

            entry.BoxedValue = values.GetValue(index);
        }

        private static bool CycleString(SaS1ModOptions.RegisteredConfig config, ConfigEntryBase entry,
            bool forward)
        {
            var values = config.AcceptableValues;
            if (values == null || values.Length == 0)
                return false;

            var current = entry.BoxedValue as string;
            var index = Array.IndexOf(values, current);
            if (index < 0)
                index = 0;
            else
                index = forward ? (index + 1) % values.Length : (index - 1 + values.Length) % values.Length;

            entry.BoxedValue = values[index];
            return true;
        }

        private static void StepNumber(SaS1ModOptions.RegisteredConfig config, ConfigEntryBase entry,
            bool increase, FineTuning tuning)
        {
            double current;
            try
            {
                current = Convert.ToDouble(entry.BoxedValue, CultureInfo.InvariantCulture);
            }
            catch
            {
                return;
            }

            var step = GetStep(entry.SettingType, config, tuning);
            // Rounding keeps the error of repeated steps from adding up, for example to 0.9999999 instead of 1.
            var next = Math.Round(current + step * (increase ? 1.0 : -1.0), 2);

            if (TryGetRange(entry, out var min, out var max))
            {
                if (next < min)
                    next = min;
                if (next > max)
                    next = max;
            }

            next = config.Clamp(next);

            object value;
            try
            {
                value = Convert.ChangeType(next, entry.SettingType, CultureInfo.InvariantCulture);
            }
            catch
            {
                return;
            }

            entry.BoxedValue = value;
        }

        private static double GetStep(Type type, SaS1ModOptions.RegisteredConfig config, FineTuning tuning)
        {
            if (type != typeof(float) && type != typeof(double) && type != typeof(decimal))
                return WholeNumberSteps[(int)tuning];
            return (config.IsPercent ? PercentSteps : DecimalSteps)[(int)tuning];
        }

        private static bool TryGetRange(ConfigEntryBase entry, out double min, out double max)
        {
            min = 0.0;
            max = 0.0;

            var acceptable = entry.Description.AcceptableValues;
            if (acceptable == null)
                return false;

            var type = acceptable.GetType();
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(AcceptableValueRange<>))
                return false;

            try
            {
                var minProperty = type.GetProperty("MinValue");
                var maxProperty = type.GetProperty("MaxValue");
                if (minProperty == null || maxProperty == null)
                    return false;

                min = Convert.ToDouble(minProperty.GetValue(acceptable, null), CultureInfo.InvariantCulture);
                max = Convert.ToDouble(maxProperty.GetValue(acceptable, null), CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool IsBool(SaS1ModOptions.RegisteredConfig config)
        {
            return GetActiveEntry(config).SettingType == typeof(bool);
        }

        private bool IsEnumOrList(SaS1ModOptions.RegisteredConfig config)
        {
            var entry = GetActiveEntry(config);
            if (entry.SettingType.IsEnum)
                return true;

            return entry.SettingType == typeof(string) && config.AcceptableValues != null &&
                   config.AcceptableValues.Length > 0;
        }

        private bool IsNumericConfig(SaS1ModOptions.RegisteredConfig config)
        {
            if (config == null || config.IsKeybind || config.Action != null || IsBool(config) || IsEnumOrList(config) ||
                IsColorConfig(config))
                return false;

            return IsNumeric(GetActiveEntry(config).SettingType);
        }

        /// <summary>
        ///     Label of a row, with {value} replaced by the value text.
        /// </summary>
        private string FormatName(SaS1ModOptions.RegisteredConfig config)
        {
            if (config.Action != null)
                return config.Action.Label;

            var entry = GetActiveEntry(config);
            var name = config.NameText?.Get(entry) ?? config.DisplayName ?? "";
            return name.Contains(ValueToken)
                ? name.Replace(ValueToken, config.ValueText?.Get(entry) ?? FormatPlainValue(config, entry))
                : name;
        }

        private string FormatValue(SaS1ModOptions.RegisteredConfig config)
        {
            if (config.Action != null)
                return config.Action.Value;

            if (config.IsKeybind && _rebindingConfig == config)
                return "Press input... (Esc cancels)";

            var entry = GetActiveEntry(config);
            if (_colorEditConfig == config && IsColorConfig(config))
            {
                var parts = FormatPlainValue(config, entry).Split(',');
                parts[_colorComponent] = "[" + parts[_colorComponent] + "]";
                return string.Join(",", parts);
            }

            if (config.ValueHidden)
                return "";

            var customText = config.ValueText?.Get(entry);
            if (customText != null)
                return customText;

            if (entry.SettingType == typeof(string) && config.AcceptableValues != null &&
                config.AcceptableValues.Length > 0)
            {
                var current = entry.BoxedValue as string;
                var index = Array.IndexOf(config.AcceptableValues, current);
                var position = index >= 0 ? index + 1 : 1;
                return (current ?? "None") + " (" + position + "/" + config.AcceptableValues.Length + ")";
            }

            return FormatPlainValue(config, entry);
        }

        /// <summary>
        ///     The value without the list position or the markers shown while editing.
        /// </summary>
        private string FormatPlainValue(SaS1ModOptions.RegisteredConfig config, ConfigEntryBase entry)
        {
            if (config.IsKeybind)
                return config.Keybind.DisplayString();

            if (IsColorConfig(config) &&
                TryParseColor(entry.BoxedValue as string, out var r, out var g, out var b, out var a))
            {
                var red = Math.Round(r).ToString("0", CultureInfo.InvariantCulture);
                var green = Math.Round(g).ToString("0", CultureInfo.InvariantCulture);
                var blue = Math.Round(b).ToString("0", CultureInfo.InvariantCulture);
                var alpha = a.ToString("0.##", CultureInfo.InvariantCulture);
                return red + "," + green + "," + blue + "," + alpha;
            }

            if (entry.SettingType == typeof(bool))
                return (bool)entry.BoxedValue ? "On" : "Off";

            if (entry.SettingType == typeof(float))
            {
                var value = Convert.ToSingle(entry.BoxedValue, CultureInfo.InvariantCulture);
                return config.IsPercent
                    ? Math.Round(value * 100f).ToString(CultureInfo.InvariantCulture) + "%"
                    : value.ToString("F2", CultureInfo.InvariantCulture);
            }

            if (entry.SettingType == typeof(double) || entry.SettingType == typeof(decimal))
            {
                var value = Convert.ToDouble(entry.BoxedValue, CultureInfo.InvariantCulture);
                return config.IsPercent
                    ? Math.Round(value * 100.0).ToString(CultureInfo.InvariantCulture) + "%"
                    : value.ToString("F2", CultureInfo.InvariantCulture);
            }

            var boxed = entry.BoxedValue;
            return boxed == null ? "None" : boxed.ToString();
        }

        public override void Draw(Player p, float scale, Rectangle dRect)
        {
            if (alpha <= 0f)
                return;

            var panel = GetPanelRect(dRect, p, out var s);
            var pad = Math.Max(4, (int)(8f * s));

            var inner = new Rectangle(panel.X + pad, panel.Y + pad, panel.Width - pad * 2,
                panel.Height - pad * 2);
            if (inner.Width < 40 || inner.Height < 40)
                return;

            var description = SelectedDescription();
            var tooltipLineHeight = Math.Max(10, (int)(BaseFooterLine * s));
            var tooltipLines = WrapText(description, 0.40f * s, panel.Width - 20f * s, p, MaxTooltipLines);
            var tooltipHeight = tooltipLines.Length == 0 ? 0 : tooltipLines.Length * tooltipLineHeight + (int)(22f * s);
            var tooltipGap = Math.Max(4, (int)(8f * s));
            var tooltipOverflow = panel.Bottom + tooltipGap + tooltipHeight - (int)ScrollManager.screenSize.Y;
            if (tooltipOverflow > 0)
            {
                var shift = Math.Min(tooltipOverflow, Math.Max(0, panel.Y - 8));
                panel.Y -= shift;
                inner.Y -= shift;
            }

            SpriteTools.sprite.Draw(Game1.nullTex, panel,
                new Color(0.02f, 0.02f, 0.03f, 0.94f * alpha));
            InterfaceRender.DrawRect(panel, alpha, 1);

            var tabHeight = Math.Max(14, (int)(BaseTabHeight * s));
            var gap = Math.Max(1, (int)(3f * s));
            var y = inner.Y;

            if (_modTabs.Count == 0)
            {
                DrawText("No settings registered.", new Vector2(inner.Center.X, inner.Center.Y),
                    new Color(0.8f, 0.8f, 0.8f, alpha), 0.55f * s, 1, inner.Width, p);
                return;
            }

            PrepareTabHitRects();

            DrawTabs(_modTabs, _currentModIndex, _tabFocus == TabFocus.Mods, inner, ref y, tabHeight,
                s, p, _modTabHitRects);

            if (_catTabs.Count > 1)
            {
                y += gap;
                DrawTabs(_catTabs, _currentCatIndex, _tabFocus == TabFocus.Cats, inner, ref y,
                    tabHeight, s, p, _catTabHitRects);
            }

            y += gap;

            var keyboard = IsKeyboardActive(p);
            var footerHeight = Math.Max(30, (int)((BaseFooterLine * FooterLines + 6f) * s));
            var footerTop = inner.Bottom - footerHeight;
            var listTop = y;
            var listBottom = footerTop - gap;
            var listHeight = Math.Max(0, listBottom - listTop);
            var rowHeight = Math.Max(14, (int)(BaseItemHeight * s));
            _visibleRows = Math.Max(1, listHeight / rowHeight);

            if (_selectedIndex != _lastSelectedIndex)
            {
                _lastSelectedIndex = _selectedIndex;
                EnsureVisible();
            }

            var maxScroll = Math.Max(0, _displayedConfigs.Count - _visibleRows);
            _scrollIndex = Clamp(_scrollIndex, 0, maxScroll);

            _edgeScrolling = false;
            if (MouseMgr.isActive && _rebindCapture == null && _colorEditConfig == null
                && _displayedConfigs.Count > _visibleRows)
            {
                var mouse = MouseMgr.mLoc;
                if (mouse.X > inner.X && mouse.X < inner.Right)
                {
                    var band = Math.Max(16, rowHeight * 3 / 2);
                    var dir = 0;
                    if (mouse.Y >= listTop && mouse.Y <= listTop + band)
                        dir = -1;
                    else if (mouse.Y >= listBottom - band && mouse.Y <= listBottom)
                        dir = 1;

                    if (dir != 0)
                    {
                        _edgeScrolling = true;
                        var now = Environment.TickCount;
                        if (unchecked(now - _edgeNextMs) >= 0)
                        {
                            _scrollIndex = Clamp(_scrollIndex + dir, 0, maxScroll);
                            _edgeNextMs = unchecked(now + 140);
                        }
                    }
                }
            }
            if (!_edgeScrolling)
                _edgeNextMs = 0;

            _itemHitRects.Clear();
            var listWidth = inner.Width;
            var showScrollbar = _displayedConfigs.Count > _visibleRows;
            if (showScrollbar)
                listWidth -= Math.Max(3, (int)(5f * s));

            for (var i = _scrollIndex; i < _displayedConfigs.Count && i < _scrollIndex + _visibleRows; i++)
            {
                var rowY = listTop + (i - _scrollIndex) * rowHeight;
                var row = new Rectangle(inner.X, rowY, listWidth, rowHeight);
                _itemHitRects.Add(new ItemHit { Index = i, Rect = row });

                var isSelected = i == _selectedIndex;
                if (isSelected)
                {
                    SpriteTools.sprite.Draw(Game1.nullTex, row,
                        new Color(0.95f, 0.85f, 0.55f, 0.16f * alpha));
                    if (_tabFocus == TabFocus.List)
                        InterfaceRender.DrawRect(row, 0.8f * alpha, 1);
                }

                var config = _displayedConfigs[i];
                var color = isSelected
                    ? new Color(1f, 0.9f, 0.4f, alpha)
                    : new Color(0.88f, 0.88f, 0.88f, alpha);

                // Without a value the label can use the whole row.
                var value = FormatValue(config);
                var valueWidth = config.ValueHidden && value.Length == 0 ? 0 : (int)(listWidth * 0.42f);
                var nameWidth = listWidth - valueWidth - (int)(16f * s);
                var size = 0.55f * s;
                var textY = row.Y + row.Height * 0.5f;

                DrawText(FormatName(config), new Vector2(row.X + 8f * s, textY), color, size, 0,
                    nameWidth, p);
                if (value.Length > 0)
                    DrawText(value, new Vector2(row.Right - 8f * s, textY), color, size, 2, valueWidth, p);
            }

            if (showScrollbar && _displayedConfigs.Count > 0)
            {
                var trackX = inner.Right - Math.Max(2, (int)(3f * s));
                var trackHeight = listHeight;
                var thumbHeight = Math.Max((int)(8f * s),
                    trackHeight * _visibleRows / _displayedConfigs.Count);
                var remaining = Math.Max(1, _displayedConfigs.Count - _visibleRows);
                var thumbY = listTop + (trackHeight - thumbHeight) * _scrollIndex / remaining;
                SpriteTools.sprite.Draw(Game1.nullTex, new Rectangle(trackX, thumbY, 2, thumbHeight),
                    new Color(1f, 1f, 1f, 0.35f * alpha));
            }

            DrawFooter(inner, footerTop, s, p, keyboard);
            DrawTooltip(panel, tooltipLines, tooltipLineHeight, s, p);
        }

        private string SelectedDescription()
        {
            if (_colorEditConfig != null)
            {
                return "Color format R,G,B,A. R, G and B are 0 to 255. A is 0 to 1.";
            }
            if (_displayedConfigs.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _displayedConfigs.Count)
            {
                return string.Empty;
            }
            var config = _displayedConfigs[_selectedIndex];
            if (config.Action != null)
            {
                return config.Action.Description;
            }
            var entry = GetActiveEntry(config);
            return entry?.Description?.Description ?? string.Empty;
        }

        private void DrawTooltip(Rectangle panel, string[] lines, int lineHeight, float s, Player p)
        {
            if (lines.Length == 0)
            {
                return;
            }
            var pad = (int)(10f * s);
            var height = lines.Length * lineHeight + (int)(22f * s);
            var y = panel.Bottom + (int)(8f * s);
            var bottom = (int)ScrollManager.screenSize.Y - 8;
            if (y + height > bottom)
            {
                y = Math.Max(8, bottom - height);
            }
            var box = new Rectangle(panel.X, y, panel.Width, height);
            SpriteTools.sprite.Draw(Game1.nullTex, box, new Color(0f, 0f, 0f, 0.82f * alpha));
            InterfaceRender.DrawRect(box, alpha * 0.9f, 1);
            for (var i = 0; i < lines.Length; i++)
            {
                DrawText(lines[i], new Vector2(box.X + pad, y + (int)(18f * s) + i * lineHeight),
                    new Color(0.92f, 0.9f, 0.82f, alpha), 0.40f * s, 0, box.Width - pad * 2, p);
            }
        }

        /// <summary>
        ///     The panel and the scale of its text and spacing.
        ///     The width and height options only change the panel.
        /// </summary>
        private Rectangle GetPanelRect(Rectangle dRect, Player p, out float s)
        {
            if (dRect is { Width: > 0, Height: > 0 })
            {
                s = Math.Max(0.5f, dRect.Height / BasePanelHeight);
                return dRect;
            }

            var hd = ScrollManager.GetHdFactor();
            var defaultHeight = 600f * hd;
            s = Math.Max(0.5f, Math.Min(defaultHeight, ScrollManager.screenSize.Y - 40f) / BasePanelHeight);

            var width = Math.Min(760f * hd * SaS1ModOptions.MenuWidth.Value, ScrollManager.screenSize.X - 40f);
            // The description is drawn below the panel and needs its own space.
            var maxHeight = ScrollManager.screenSize.Y - 16f - (BaseFooterLine * MaxTooltipLines + 22f + 8f) * s;
            var height = Math.Min(maxHeight,
                Math.Max(defaultHeight * SaS1ModOptions.MenuHeight.Value, GetMinHeight(width, s, p)));

            var x = (int)((ScrollManager.screenSize.X - width) / 2f);
            var y = (int)((ScrollManager.screenSize.Y - height) / 2f);
            return new Rectangle(x, y, (int)width, (int)height);
        }

        /// <summary>
        ///     Panel height that leaves room for a few options.
        ///     Uses the mod with the most tab rows so the menu does not change size when switching mods.
        /// </summary>
        private float GetMinHeight(float width, float s, Player p)
        {
            var innerWidth = width - 16f * s;
            var tabRows = CountTabRows(_modTabs, innerWidth, s, p) + _allConfigs.GroupBy(config => config.ModName)
                .Select(mod => mod.Select(config => config.Category).Distinct().ToList())
                .Where(cats => cats.Count > 1)
                .Select(cats => CountTabRows(cats, innerWidth, s, p))
                .DefaultIfEmpty(0).Max();

            // The padding is 8 on both sides, and there are 3 gaps of 3 between the tabs, the list and the footer.
            return (16f + 9f + tabRows * BaseTabHeight + MinVisibleRows * BaseItemHeight +
                    BaseFooterLine * FooterLines + 6f) * s + tabRows;
        }

        /// <summary>
        ///     Number of rows that DrawTabs needs.
        /// </summary>
        private static int CountTabRows(List<string> tabs, float innerWidth, float s, Player p)
        {
            var rows = 1;
            var x = 0f;
            foreach (var tab in tabs)
            {
                var width = MeasureTab(tab, s, p);
                if (x + width > innerWidth && x > 0f)
                {
                    x = 0f;
                    rows++;
                }

                x += width + 2f * s;
            }

            return rows;
        }

        private static float MeasureTab(string tab, float s, Player p)
        {
            return Measure(tab, 0.5f * s, p) + 16f * s;
        }

        private void PrepareTabHitRects()
        {
            if (_modTabHitRects.Length != _modTabs.Count)
                _modTabHitRects = new Rectangle[_modTabs.Count];
            if (_catTabHitRects.Length != _catTabs.Count)
                _catTabHitRects = new Rectangle[_catTabs.Count];
        }

        private void DrawTabs(List<string> tabs, int selectedIndex, bool focused, Rectangle inner,
            ref int y, int tabHeight, float s, Player p, Rectangle[] hitRects)
        {
            if (tabs.Count == 0)
                return;

            var fontSize = 0.5f * s;
            float x = inner.X;

            for (var t = 0; t < tabs.Count; t++)
            {
                var width = MeasureTab(tabs[t], s, p);
                if (x + width > inner.Right && x > inner.X)
                {
                    x = inner.X;
                    y += tabHeight + 1;
                }

                var rect = new Rectangle((int)x, y, (int)width, tabHeight);
                if (t < hitRects.Length)
                    hitRects[t] = rect;

                var isSelected = t == selectedIndex;
                var color = isSelected
                    ? new Color(1f, 0.9f, 0.4f, alpha)
                    : new Color(0.65f, 0.65f, 0.65f, alpha);

                if (isSelected)
                {
                    SpriteTools.sprite.Draw(Game1.nullTex, rect,
                        new Color(1f, 0.9f, 0.4f, 0.12f * alpha));
                    SpriteTools.sprite.Draw(Game1.nullTex,
                        new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1),
                        new Color(1f, 0.9f, 0.4f, 0.8f * alpha));
                }

                if (focused && isSelected)
                    InterfaceRender.DrawRect(rect, 0.6f * alpha, 1);

                DrawText(tabs[t], new Vector2(rect.Center.X, rect.Center.Y), color,
                    fontSize, 1, rect.Width - 4, p);

                x += width + 2f * s;
            }

            y += tabHeight;
        }

        private void DrawFooter(Rectangle inner, int footerTop, float s, Player p, bool keyboard)
        {
            var line = BaseFooterLine * s;
            var size = 0.45f * s;
            var y = footerTop + line * 0.7f;
            var left = inner.X + 4f * s;
            var width = inner.Width - 8f * s;

            var selectedConfig = _displayedConfigs.Count > 0 && _selectedIndex >= 0 &&
                                 _selectedIndex < _displayedConfigs.Count
                ? _displayedConfigs[_selectedIndex]
                : null;

            string controls1;
            string controls2;
            var tuningHint = "Fine Tuning (" + _fineTuning + ")";
            if (_colorEditConfig != null)
            {
                controls1 = keyboard
                    ? "Editing color   |   Left/Right: Channel   |   Up/Down: Value"
                    : "Editing color   |   [dpad]: Channel / Value";
                controls2 = keyboard
                    ? "Enter: " + tuningHint + "   |   Esc: Done"
                    : "[a] : " + tuningHint + "   |   [b] : Done";
            }
            else
            {
                controls1 = keyboard
                    ? "Shift/Ctrl: Mod Tabs   |   Tab/Z/X: Tabs"
                    : "[lt]  [rt]: Mod Tabs   |   [lb]  [rb]: Tabs";

                if (IsNumericConfig(selectedConfig))
                {
                    controls2 = keyboard
                        ? "Enter: " + tuningHint + "   |   Backspace: Reset   |   Esc: Back"
                        : "[a] : " + tuningHint + "   |   [x] : Reset   |   [b] : Back";
                }
                else if (selectedConfig?.Action != null)
                {
                    controls2 = keyboard
                        ? "Enter: Select   |   Esc: Back"
                        : "[a] : Select   |   [b] : Back";
                }
                else
                {
                    controls2 = keyboard
                        ? "Enter: Change   |   Backspace: Reset   |   Esc: Back"
                        : "[a] : Change   |   [x] : Reset   |   [b] : Back";
                }
            }

            // Tab switching uses the hardcoded shoulder and trigger buttons, so draw those glyphs
            // statically. Resolving them through the player's keybinds (replaceIcons = 6) can show
            // an unrelated button after a remap.
            DrawText(controls1, new Vector2(left, y),
                new Color(0.68f, 0.68f, 0.68f, alpha), size, 0, width, p, 0);
            y += line;

            DrawText(controls2, new Vector2(left, y),
                new Color(0.68f, 0.68f, 0.68f, alpha), size, 0, width, p,
                keyboard ? 1 : 6);
        }

        private static string[] WrapText(string text, float size, float maxWidth, Player p, int maxLines)
        {
            if (string.IsNullOrEmpty(text) || maxLines <= 0 || maxWidth <= 0f)
                return [];

            var words = text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                return [];

            List<string> lines = [];
            var current = "";
            var i = 0;
            var overflow = false;

            while (i < words.Length)
            {
                if (lines.Count == maxLines)
                {
                    overflow = true;
                    break;
                }

                var candidate = current.Length == 0 ? words[i] : current + " " + words[i];
                if (current.Length == 0 || Measure(candidate, size, p) <= maxWidth)
                {
                    current = candidate;
                    i++;
                }
                else
                {
                    lines.Add(current);
                    current = "";
                }
            }

            if (current.Length > 0)
            {
                if (lines.Count < maxLines)
                    lines.Add(current);
                else
                    overflow = true;
            }

            if (i < words.Length)
                overflow = true;

            if (overflow && lines.Count > 0)
                lines[lines.Count - 1] += "...";

            return [.. lines];
        }

        private static bool IsKeyboardActive(Player p)
        {
            if (p == null || p.ID < 0 || InputMgr.inputProfile == null ||
                p.ID >= InputMgr.inputProfile.Length || InputMgr.inputProfile[p.ID] == null)
                return false;

            return InputMgr.inputProfile[p.ID].keyMouseEnable;
        }

        private static bool IsShift(KeyboardState keyboard)
        {
            return keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
        }

        private static bool IsCtrl(KeyboardState keyboard)
        {
            return keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        }

        private static float Measure(string text, float size, Player p)
        {
            return Text.GetStringSpace(new StringBuilder(text), size * 0.8f, p, 1);
        }

        private static void DrawText(string text, Vector2 position, Color color, float size, int align,
            float maxLength, Player p, int replaceIcons = 1)
        {
            Text.DrawText(new StringBuilder(text ?? ""), position, color, size, align, maxLength, p,
                replaceIcons);
        }
    }
}
