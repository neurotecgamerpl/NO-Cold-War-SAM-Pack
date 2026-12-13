# Cold War SAM Pack

A BepInEx mod for Nuclear Option. It adds 24 vehicles and stations to the mission editor, covering the S-75, S-125, SA-5 Gammon, S-300P, MIM-23 Hawk, both Patriot variants, 9K35 Strela-10, AN/TPS-77 and ADATS. The plugin registers the units when the game builds its encyclopedia.

**AI disclosure.** AI tools assisted with development of the plugin, models, and documentation.

## Install version 1.1.1

1. Close Nuclear Option. Install BepInEx 5 x64 if needed.
2. When upgrading from 1.1.0, replace the existing DLL. For earlier versions, remove the old `BepInEx/plugins/S75GroundBattery/S75GroundBattery.dll`. Keep only one copy of this plugin.
3. Extract the `BepInEx` folder from `Cold_War_SAM_Pack_1.1.1.zip` into the game folder. The installed file should be `BepInEx/plugins/ColdWarSAMPack/S75GroundBattery.dll`.
4. Start the game. Check `BepInEx/LogOutput.log` for `Cold War SAM Pack 1.1.1 loaded.`

Use 1.1.1 on the host and all clients. The pack works without Blueprinter.

## Version 1.1.1

-Missile flight optimizations.
-Added S-125, Strela-10, ADATS.
-Improved textures.

The build uses Nuclear Option 0.34.6 references and a compile-only Mirage substitute. The game supplies Mirage at runtime. Offline tests check both prefabs with moving objects, native frames and pooled reuse. These tests do not establish the in-game hit rate or multiplayer behaviour.

## Build from source

The reference versions are Nuclear Option **0.34.6** and **BepInEx 5.4.23.3**. The project reads the game, Unity and Mirage references from your local game installation. HarmonyX comes from the BepInEx core folder.

On Windows, install the .NET 8 SDK or a newer SDK that supports .NET Standard 2.1. From PowerShell in the repository root, set the path to the folder containing the game executable and run the build.

```powershell
$env:NUCLEAR_OPTION_DIR = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
dotnet build .\ColdWarSAM.csproj -c Release
```

The output is `bin/Release/S75GroundBattery.dll`. Close Nuclear Option and copy the DLL to `BepInEx/plugins/ColdWarSAMPack/` inside the game folder. Remove the old plugin DLL before upgrading. Models, paint and audio are embedded at compile time.

If your game uses a different data folder name, pass `-p:GameManagedDir="FULL_PATH_TO_MANAGED"` to the build. For a nonstandard BepInEx location, set `BepInExCoreDir` the same way.

With Python 3 and Mono’s C# compiler, you can build the same plugin from the same project references and resources.

```sh
python3 tools/build.py --game-dir "/path/to/Nuclear Option"
```

## Edit models or paint

The `assets/` directory contains the seven production resources for version 1.1.1. You can build the plugin directly from those files. To change the artwork, edit the Python generators in `tools/` and run the relevant command.

```sh
python -m pip install numpy scipy Pillow
python tools/models.py
python tools/surface_art.py
python tools/neva_paint.py
python tools/round_paint.py
```

The original asset tools used Python with NumPy 2.3.5, SciPy 1.17.0 and Pillow 13.0.0. The model generator writes the three mesh detail levels to `assets/`. The paint generators write the shared surface atlas, round atlas and separate S-125 livery there. Rebuild the plugin to embed updated assets.

The project embeds `assets/Strela_Gyro.wav` directly. Keep the 44-byte PCM header, one channel, 44.1 kHz and 16-bit samples when editing it. If the sample length changes, update the headless fallback duration in src/GyroSound.cs and the matching audio tests.

Check packaged geometry, open tubes, material ranges and audio from the project root. The optional surface scan checks co-oriented coplanar triangle interiors in each mesh and ten assembled poses. Perspective and depth precision in the game can still cause flicker.

```sh
python -m unittest discover -s tests -v
python tests/check_surfaces.py
```

Run the game catalogue, inventory, audio and paint tests independently of Unity with Mono. The last check reads the compiled plugin, so build it first. It also needs UnityEngine.CoreModule.dll on the Mono search path. Set NUCLEAR_OPTION_DIR to the game directory for the command below.

```sh
mcs -out:CatalogKeysTests.exe src/CatalogKeys.cs tests/CatalogKeysTests.cs
mono CatalogKeysTests.exe
mcs -out:ArcTrackTests.exe src/ArcTrack.cs tests/ArcTrackTests.cs
mono ArcTrackTests.exe
mcs -out:MapArcTests.exe src/CatalogKeys.cs tests/SmokeVectors.cs src/ArcTrack.cs src/MapArc.cs tests/MapArcTests.cs
mono MapArcTests.exe
mcs -out:GameTimelineTests.exe src/GameTimeline.cs tests/GameTimelineTests.cs
mono GameTimelineTests.exe
mcs -out:PartyTests.exe src/CatalogKeys.cs src/PartyList.cs src/AdatsParty.cs src/AdatsContact.cs tests/PartyTests.cs
mono PartyTests.exe
mcs -out:AdatsStatsTests.exe src/AdatsStats.cs tests/AdatsStatsTests.cs
mono AdatsStatsTests.exe
mcs -out:AdatsContactTests.exe src/CatalogKeys.cs src/AdatsContact.cs tests/AdatsContactTests.cs
mono AdatsContactTests.exe
mcs -out:StrelaLoadTests.exe src/StrelaLoad.cs tests/StrelaLoadTests.cs
mono StrelaLoadTests.exe
mcs -out:SpinCueTests.exe src/SpinCue.cs tests/SpinCueTests.cs
mono SpinCueTests.exe
mcs -out:ChassisPaintTests.exe src/ChassisPaint.cs tests/ChassisPaintTests.cs
mono ChassisPaintTests.exe
mcs -out:StrelaAudioTests.exe src/StrelaAudio.cs tests/StrelaAudioTests.cs
mono StrelaAudioTests.exe
mcs -out:DisplayPoseTests.exe src/DisplayPose.cs tests/SmokeVectors.cs tests/DisplayPoseTests.cs
mono DisplayPoseTests.exe
mcs -out:PackTests.exe tests/PackTests.cs
MONO_PATH="$NUCLEAR_OPTION_DIR/NuclearOption_Data/Managed" mono PackTests.exe
```

The optional smoke check uses the production C# trail methods with standalone substitutes for Unity vectors, particles and time. It checks the trail on a curved path at 15, 30, 60 and 144 frames per second, including the 30 m cap, world rebasing, teleports, old particles, width and lifetime. Install Mono and make `mcs` and `mono` available on the command path.

```sh
python tests/check_smoke.py
```

## Player guides

The [ten English mission-editor sheets](docs/Guides_EN) include [ADATS](docs/Guides_EN/ADATS.png), [AN/TPS-77](docs/Guides_EN/AN_TPS-77.png), [9K35](docs/Guides_EN/9K35_Strela-10.png), [PAC-1](docs/Guides_EN/PAC-1_Patriot.png) and [PAC-2](docs/Guides_EN/PAC-2_Patriot.png).
