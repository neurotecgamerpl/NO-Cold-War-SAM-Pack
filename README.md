# Cold War SAM Pack

A BepInEx mod for Nuclear Option. It adds 19 vehicles and stations to the mission editor, covering the S-75, SA-5 Gammon, S-300P, MIM-23 Hawk, and both Patriot variants. The plugin registers the units when the game builds its encyclopedia.

**AI disclosure.** AI tools assisted with development of the plugin, models, and documentation.

## Install version 1.0.3

1. Install BepInEx 5 x64 in your Nuclear Option game folder.
2. Download `Cold_War_SAM_Pack_1.0.3.zip` from the GitHub release. Close the game and merge the archive’s `BepInEx` folder into your game folder.
3. Start the game and open the mission editor. To verify that the plugin loaded, search `BepInEx/LogOutput.log` for `Cold War SAM Pack 1.0.3 loaded.`

Upgrading from S-75 Ground Battery uses the same plugin path and unit IDs. The host and all clients should use the same release. The pack works without Blueprinter.

## Changes in 1.0.3

The models use metres in Unity. The encyclopedia and the loaded weapon slot use the launch mass. The game reduces the moving projectile’s mass as it consumes fuel. The mod corrects rounding on the final physics step of each motor phase.

| Game projectile | Length (m) | Body diameter (m) | Launch mass (kg) | Dry mass (kg) | Game yield (kg TNT) |
| --- | ---: | ---: | ---: | ---: | ---: |
| S-75 | 11.2 | 0.65 booster / 0.50 second stage | 2250 | 630 | 200 |
| SA-5 | 10.8 | 0.86 excluding boosters | 7100 | 1600 | 800 |
| 5V55K | 7.2 | 0.50 | 1500 | 575 | 130 |
| MIM-23 | 5.05 | 0.37 | 635 | 343 | 75 |
| PAC-1 | 5.8 | 0.41 | 914 | 400 | 90 |
| PAC-2 | 5.8 | 0.41 | 914 | 400 | 90 |

The S-75 loses a combined 1000 kg over the booster phase and retains 1250 kg at the start of its second stage. The SA-5 keeps the base-game donor’s split between phases. The visual effects use the stock PAB-250 and GPO-2P Auger entries respectively. If the installed game lacks a preset, the plugin logs a warning, uses the existing projectile effect and keeps the configured yield.

The Hawk spans 1.21 m across opposing fins. Both Patriots span 0.92 m. The other fin outlines follow the reference images. All four cells on each closed launcher fit the loaded model, including its fins and the end covers.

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

The `assets/` directory contains the four production resources for version 1.0.3. You can build the plugin directly from those files. To change the artwork, edit the Python generators in `tools/` and run the relevant command.

```sh
python -m pip install numpy scipy Pillow
python tools/models.py
python tools/surface_art.py
```

The original asset tools used Python with NumPy 2.3.5, SciPy 1.17.0 and Pillow 13.0.0. The model generator writes the three mesh detail levels to `assets/`. The paint generator writes the texture atlas there. Rebuild the plugin to embed updated assets.

## Player guides

The [six English mission-editor sheets](docs/Guides_EN) show the unit names and in-game setup for each system. The [Polish guide](docs/Instrukcja_PL.txt) covers installation, version history and troubleshooting.

## Publishing a GitHub release

Commit the extracted repository contents with this README in the repository root. In **Releases**, create the tag `v1.0.3` on that commit. Attach the installable `Cold_War_SAM_Pack_1.0.3.zip` as a release asset. GitHub generates the source archives from the tagged commit.
