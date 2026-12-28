# Slipstream

A mod kit for Friction, built as a BepInEx 5 plugin (`FrictionModKit.dll`). Press **F1** in game to open the menu.

- Offline movement multipliers: speed, jump, gravity, air control, dash power, dash cooldown, turn friction.
- Fix: boosters launch loose objects in offline modes instead of throwing a null reference.
- Modded matches earn no XP or achievements, and score uploads stay off afterwards. Once every gameplay mod is off, **Save progress again** in the menu turns both back on without a restart.
- Movement changes never apply in online rooms.
- The main menu shows an animated "modded with Slipstream" label.

Settings are stored in `BepInEx/config/friction.modkit.cfg`.

## Mod pack

`FrictionModPack.dll` adds 16 mods to the **Mods** tab. All except the map border are off by default. They work in offline modes only, for the first player; the map border covers every local player.
Keys below are positions on a US keyboard; the menu shows the letter on your own layout.

| Mod | Key |
|---|---|
| Wall jump, double jump | Jump in the air |
| Fly (noclip) | V, then move, Space up, Left Shift down |
| Grappling hook | Hold E |
| Slow motion | Hold Q |
| Rewind (last 10 seconds) | Hold R |
| Checkpoints | F5 save, F6 load |
| Bouncy landings, giant / tiny player | Always on while enabled |
| Bouncy ball gun | B |
| Shockwave | F |
| Map border | On by default, still earns XP |
| Rainbow player, rainbow trail, speedometer, disco lights | Cosmetic, still earns XP |

The map border follows the arena wall, or the first mountain crest on maps without one. Players who end up under the terrain return to the last safe spot.

### Menu songs

The **Songs** tab controls music in the main menu. It plays every mp3, ogg and wav file in `BepInEx/songs` in random order.
Three original songs are included; `tools/make_songs.py` renders them (needs numpy and ffmpeg).

Keys and options are stored in `BepInEx/config/friction.modpack.cfg`.

## Install

1. Extract [BepInEx 5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) into the Friction folder, next to `Friction.exe`.
2. Extract the Slipstream zip from the [latest release](https://github.com/Cat-things/slipstream/releases/latest) into the same folder.
3. Start the game and press **F1**.

To uninstall, delete `FrictionModKit.dll` and `FrictionModPack.dll` from `BepInEx/plugins`. The mod pack is optional; the kit works without it.

## Build and test

    dotnet build pack -c Release    # builds the kit too
    pwsh run-selftest.ps1    # drives the real game and checks behaviour
    pwsh run-selftest.ps1 -Suite pack
    pwsh run-selftest.ps1 -Suite extras    # menu label, songs and map border
    pwsh run-inputtest.ps1   # sends real key presses and clicks; takes over the mouse briefly

The scripts assume the game path set in `Directory.Build.props`. Both launch the game and close it afterwards.

## Adding to the menu from another plugin

Reference `FrictionModKit.dll` and add `[BepInDependency("friction.modkit")]` to the plugin class.

    ModMenu.AddSection("My mod", () => myToggle = GUILayout.Toggle(myToggle, " Do the thing"));

Call `ScoreGuard.MarkModded()` whenever the mod changes offline gameplay.

## License

MIT, see [LICENSE](LICENSE). Slipstream is an unofficial fan project and is not affiliated with the developers of Friction.
