# SaS1ModOptions

Note: AI was used for writing some of the code in this mod

Adds an in-game options menu for other Salt and Sanctuary mods. It does nothing by itself.

The menu is reachable from the main menu, the pause menu and the options menu. It lists the
settings that other mods register, groups them into mod and category tabs, and edits them with
keyboard, mouse or gamepad. Keybinds are captured inside the menu.

This mod is part of the Salt and Sacrifice mod port for Salt and Sanctuary. It requires
[SaltedBepInEx](https://github.com/xamionex/SaltedBepInEx).

## Features

- Mod tabs and category tabs, with paging when the labels do not fit.
- Bool, number, list, color and keybind rows.
- Minimum and maximum values for numbers, through `minValue` and `maxValue` of `SaS1ModOptions.RegisterConfig`.
- Button rows, so mods can add actions with `SaS1ModOptions.RegisterAction`.
- Labels and value texts that change with the value, see [Changing labels](#changing-labels).
- Per-player settings stored as `_P1` and `_P2` entries.
- Settings live in `BepInEx/config/amione.SaS1ModOptions.cfg`.
- Other mods can register settings through `SaS1ModOptionsApi` without a hard reference.

## Install

1. Install SaltedBepInEx and check that the game starts through `run_bepinex.sh`.
2. Copy `amione.SaS1ModOptions.dll` into `BepInEx/plugins/SaS1ModOptions/`.
3. Start the game and open "Mods" in the main menu, pause menu or options menu.

## Controls

- Up and Down, or D-pad and left stick: move through the list.
- Left and Right: change a value, or switch category tabs when the category row is focused.
- Enter and Space, or A: accept. On a keybind row this starts capture. On a color row this opens
  the channel editor. Left and Right also open the color editor.
- Backspace, or X: reset the selected entry.
- Escape, or B: cancel capture or leave the menu.
- Tab, LB and RB: switch the focused tab.
- Shift, Ctrl, LT and RT: switch mod tabs.
- Color rows: Left and Right select R, G, B or A. Up and Down change the selected channel. Escape
  or B closes the editor. The mouse wheel and left or right click change the active channel.
- Number and color rows: Enter, Space or A switches Fine Tuning between Finest, Fine and Rough,
  which sets how much each press changes the value.
- Mouse hover selects, left click accepts, right click decreases, and the wheel scrolls.
- Wrapping left from the first category of a mod lands on the last category of the previous mod,
  including when that mod has no category tabs.

## Config

- `WrapDown` and `WrapUp`: wrap past the first and last row.
- `RememberLastPosition`: reopen on the last mod, category and row.
- `SwitchModKey`: optional extra key or button that switches to the next mod tab.
- `MenuWidth` and `MenuHeight`: size of the full screen main menu panel. The text keeps its size.

Keybinds use `KbMod|KbKey|PadMod|PadButton|Enabled`. `None` or `0` means unset.

Color strings use `R,G,B,A` with R, G and B in 0-255 and A in 0-1. A string with four numeric
parts in those ranges is edited as a color row.

## Changing labels

Write `{value}` in a label to show the current value there. It uses the same text as the right side of the row.

```csharp
SaS1ModOptions.SaS1ModOptions.RegisterConfig(Kills, "My Mod", "Enemies", "{value} kills needed to spawn minions", 1, minValue: 0);
```

Use `{{value}}` in `$"..."` strings.

Use `SetDisplayName` and `SetValueText` after registering to build the texts with your own code:

```csharp
SaS1ModOptions.SaS1ModOptions.SetDisplayName(Kills, kills => kills == 0
    ? "Kills needed to spawn minions (off)"
    : "{value} kills needed to spawn minions");
SaS1ModOptions.SaS1ModOptions.SetValueText(Kills, kills => kills == 0 ? "Off" : null);
```

- Return null to show the normal text.
- `SetDisplayName(Kills, "New label")` changes the label without a function.
- The functions run every frame while the row is visible, so they must be fast.
- Rows are sorted by the label they were registered with, so they do not move when the label changes.
- `SaS1ModOptionsApi` has both methods for mods without a reference. There the functions get the value as `object`.

`SetDisplayName` and `SetValueText` need Mod Options 1.5.0. Older versions show `{value}` as plain text.
To still load with an older version, call them in their own method and catch the error:

```csharp
try { SetLabels(); }
catch (MissingMethodException) { }

[MethodImpl(MethodImplOptions.NoInlining)]
private static void SetLabels()
{
    SaS1ModOptions.SaS1ModOptions.SetValueText(Kills, kills => kills == 0 ? "Off" : null);
}
```

## Hiding settings and values

Use `SetVisibility` and `SetValueVisibility` after registering to hide an option or only its value. Pass `true` to show it again:

```csharp
SaS1ModOptions.SaS1ModOptions.SetVisibility(Kills, false);
SaS1ModOptions.SaS1ModOptions.SetValueVisibility(Kills, false);
```

Both also work while the menu is open, so one setting can show or hide another:

```csharp
SaS1ModOptions.SaS1ModOptions.SetVisibility(Kills, SpawnMinions.Value);
SpawnMinions.SettingChanged += (_, _) => SaS1ModOptions.SaS1ModOptions.SetVisibility(Kills, SpawnMinions.Value);
```

- A hidden option keeps its value.
- Categories and mods without any visible options are hidden too.
- With a hidden value the option can still be changed, and `{value}` in the label still shows it.
- The prompts for rebinding a key and editing a color are always shown.
- `SaS1ModOptionsApi` has both methods for mods without a reference.

`SetVisibility` and `SetValueVisibility` need Mod Options 1.7.0. To still load with an older version, call them the same way as `SetLabels` above.

## Build

The `lib/` folder must contain the game and BepInEx assemblies and is ignored by git.

    mkdir -p lib
    GAME="/path/to/Salt and Sanctuary"
    cp "$GAME/Salt.exe" "$GAME/FNA.dll" "$GAME/Steamworks.NET.dll" lib/
    cp "$GAME/BepInEx/core/"*.dll lib/
    dotnet build -c Release

The release is written to `SaS1ModOptions.zip`.
