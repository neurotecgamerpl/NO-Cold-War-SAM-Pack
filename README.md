# Cold War SAM Pack

A BepInEx mod for Nuclear Option. It adds 19 vehicles and stations to the mission editor, covering the S-75, SA-5 Gammon, S-300P, MIM-23 Hawk, and both Patriot variants. The plugin registers the units when the game builds its encyclopedia.

**AI disclosure.** AI tools assisted with development of the plugin, models, and documentation.

## Install version 1.0.1

1. Install BepInEx 5 x64 in your Nuclear Option game folder.
2. Download `Cold_War_SAM_Pack_1.0.1.zip` from the GitHub release. Close the game and merge the archive’s `BepInEx` folder into your game folder.
3. Start the game and open the mission editor. To verify that the plugin loaded, search `BepInEx/LogOutput.log` for `Cold War SAM Pack 1.0.1 loaded.`

Upgrading from S-75 Ground Battery uses the same plugin path and unit IDs. The host and all clients should use the same release. The pack works without Blueprinter.

## Changes since 1.0.0

- All six pack missiles use the game's networked self-destruct effect after a confirmed miss.
- Both Patriot launchers, the AN/MPQ-53 and the three Hawk radars sit farther back on the HLT bed. The MPQ-53 support rods meet the panel mounts.
- The SA-5 sits 26 cm closer to its rail and gains speed 2.5% faster in its second stage until the existing game speed cap. The SA-5 and S-75 have recessed exhaust geometry. The S-75 also has a second-stage exhaust light.
- The MPQ-53 refreshes its sector every 1.5 seconds of game time. Rotating radar search updates now follow one full visual revolution.

## Build from source

This release was compiled against the Nuclear Option **0.34.6** game assembly and **BepInEx 5.4.23.3**. The project reads the game, Unity and Mirage references from your local game installation. HarmonyX comes from the BepInEx core folder.

On Windows, install the .NET 8 SDK or a newer SDK that supports .NET Standard 2.1. From PowerShell in the repository root, set the path to the folder containing the game executable and run the build.

```powershell
$env:NUCLEAR_OPTION_DIR = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
dotnet build .\ColdWarSAM.csproj -c Release
```

The output is `bin/Release/S75GroundBattery.dll`. Close Nuclear Option and copy the DLL to `BepInEx/plugins/S75GroundBattery/` inside the game folder, replacing the previous copy. Models and paint are embedded at compile time.

If your game uses a different data folder name, pass `-p:GameManagedDir="FULL_PATH_TO_MANAGED"` to the build. For a nonstandard BepInEx location, set `BepInExCoreDir` the same way.

With Python 3 and Mono’s C# compiler, you can build the same plugin from the same project references and resources.

```sh
python3 tools/build.py --game-dir "/path/to/Nuclear Option"
```

## Edit models or paint

The `assets/` directory contains the four production resources for version 1.0.1. You can build the plugin directly from those files. To change the artwork, edit the Python generators in `tools/` and run the relevant command.

```sh
python -m pip install numpy scipy Pillow
python tools/models.py
python tools/surface_art.py
```

The original asset tools used Python with NumPy 2.3.5, SciPy 1.17.0 and Pillow 13.0.0. The model generator writes the three mesh detail levels to `assets/`. The paint generator writes the texture atlas there. Rebuild the plugin to embed updated assets.

## Player guides

The [six English mission-editor sheets](docs/Guides_EN) show the unit names and in-game setup for each system.
