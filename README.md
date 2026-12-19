# Cold War SAM Pack

A BepInEx mod for Nuclear Option. It adds 28 vehicles and stations to the mission editor, covering the S-75, S-125, S-200, S-300P, MIM-23 Hawk, both Patriot variants, 9K35 Strela-10, AN/TPS-77, ADATS, ZSU-23-4 Shilka, 9K33 Osa, 9K37 Buk and 9S18. The plugin registers the units when the game builds its encyclopedia.

**AI disclosure.** AI tools assisted with development of the plugin, models, and documentation.

## Install version 1.2.0 for Nuclear Option 0.35

1. Close Nuclear Option. Install BepInEx 5 x64 if needed.
2. When upgrading from an earlier release, replace the existing DLL. For earlier versions, remove the old `BepInEx/plugins/S75GroundBattery/S75GroundBattery.dll`. Keep only one copy of this plugin.
3. Extract the `BepInEx` folder from `Cold_War_SAM_Pack_v1.2.0_NO_0.35.zip` into the game folder. The installed file should be `BepInEx/plugins/ColdWarSAMPack/S75GroundBattery.dll`.
4. Start the game. Check `BepInEx/LogOutput.log` for `Cold War SAM Pack 1.2.0 loaded.`

Use 1.2.0 on the host and all clients. The pack works without Blueprinter.

## Changes since GitHub release 1.1.2

### New in the mission editor

- **ZSU-23-4 Shilka** adds a radar-equipped, four-gun vehicle with an animated turret and dish.
- **9K33 Osa** adds a six-wheeled vehicle with twin launch banks, 9M33M rounds and an animated tracking radar.
- **9K37 Buk and 9S18** add a mobile launcher and a separate search radar. Each Buk engages one target at a time. Two launchers sharing the same 9S18 can still engage different targets.

### Updates to existing units and effects

- The S-300P now lists the **5V55R** in its inventory. Missions saved with the older round ID load its replacement. Tube covers and launch smoke now follow the cell that fired, including on multiplayer clients.
- Fixed duplicate or stale launch requests and cases where the S-300P could stop firing after a scan. Updated radar links in the mission editor and clarified the names of the S-200 and its support units.
- Reworked the P-35, SNR-75, PRV-17, SNR-125 and 5N62 models. The 76N6 Clam Shell mast now folds into its wreck when destroyed.
- Wind now carries launch smoke, dust and trails. Smoke blends with clouds and crossing stock effects, stays stable when the camera moves, and requires less extra rendering when flying through stock explosion smoke.

## Build from source

The reference versions are Nuclear Option **0.35** and **BepInEx 5.4.23.3**. The project reads the game, Unity and Mirage references from your local game installation. HarmonyX comes from the BepInEx core folder.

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

For the Buk family, edit `tools/inputs/buk.blend` and `tools/inputs/radar.blend`. The latter contains the upper structure only. It shares the chassis from the former. Preserve named objects, origins and packed textures. Bake the meshes and run the geometry check before recompiling.

```sh
blender -b --factory-startup --python-exit-code 1 --python tools/buk_export.py
python tests/test_buk_mesh.py
```

The exporter uses Blender 4.3.2 and writes all three levels and the four local rack positions to `assets/buk-shapes.bin.gz`.

The `assets/` directory contains the twelve production resources for version 1.2.0. You can build the plugin directly from those files. To change the artwork, edit the Python generators in `tools/` and run the relevant command.

```sh
python -m pip install numpy scipy Pillow
python tools/models.py
python tools/surface_art.py
python tools/neva_paint.py
python tools/round_paint.py
python tools/shilka_paint.py
```

The original asset tools used Python with NumPy 2.3.5, SciPy 1.17.0 and Pillow 13.0.0. The model generator writes the three mesh detail levels to `assets/`. The paint generators write the shared surface atlas, round atlas, S-125 livery and Shilka exterior atlas there. Rebuild the plugin to embed updated assets.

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
mcs -out:TubeMouthsTests.exe src/TubeMouths.cs tests/TubeMouthsTests.cs
mono TubeMouthsTests.exe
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
mcs -r:System.Xml -out:PackTests.exe tests/PackTests.cs
MONO_PATH="$NUCLEAR_OPTION_DIR/NuclearOption_Data/Managed:$NUCLEAR_OPTION_DIR/BepInEx/core" mono PackTests.exe
```

The optional smoke check uses the production C# trail methods with standalone substitutes for Unity vectors, particles and time. It checks the trail on a curved path at 15, 30, 60 and 144 frames per second, including the 30 m cap, world rebasing, teleports, old particles, width and lifetime. Install Mono and make `mcs` and `mono` available on the command path.

```sh
python tests/check_smoke.py
```

## Optional integration tests

The compatibility tests use the real HarmonyX runtime and small stand-ins for the game, registry and optional plugin. They exercise plugin load order, a partial installation, session changes, a failed status lookup, cleanup and restoration of CWSP behaviour. The second test inspects metadata in a local copy of CNO-EVIL without loading the plugin. Set `CNO_DLL` to its path. Run from the project root after building.

```sh
core="$NUCLEAR_OPTION_DIR/BepInEx/core"
mcs -out:SmokeRenderRecoveryTests.exe src/SmokeRenderRecovery.cs tests/SmokeRenderRecoveryTests.cs
mono SmokeRenderRecoveryTests.exe
managed="$NUCLEAR_OPTION_DIR/NuclearOption_Data/Managed"
mcs -r:"$core/0Harmony.dll" -r:"$managed/Unity.RenderPipelines.Core.Runtime.dll" -r:"$managed/UnityEngine.CoreModule.dll" -r:"$managed/netstandard.dll" -out:SmokeForegroundListTests.exe tests/SmokeForegroundListTests.cs
MONO_PATH="$managed:$core" mono SmokeForegroundListTests.exe bin/Release/S75GroundBattery.dll
mcs -r:"$core/0Harmony.dll" -r:"$core/Mono.Cecil.dll" -out:SmokeCloudHookTests.exe tests/SmokeCloudHookTests.cs
MONO_PATH="$NUCLEAR_OPTION_DIR/NuclearOption_Data/Managed:$core" mono SmokeCloudHookTests.exe
mcs -r:"$core/0Harmony.dll" -out:CnoBridgeTests.exe src/CatalogKeys.cs src/CnoBridge.cs src/GameRadarLink.cs src/SpawnOrientation.cs src/LaunchWarning.cs src/Salvos.cs src/StationRequest.cs src/GameTargets.cs src/FixedFinStartup.cs tests/CnoBridgeTests.cs
MONO_PATH="$core" mono CnoBridgeTests.exe
mcs -r:"$core/0Harmony.dll" -main:BukTargetTests -out:BukTargetTests.exe src/CatalogKeys.cs src/CnoBridge.cs src/GameRadarLink.cs src/SpawnOrientation.cs src/LaunchWarning.cs src/Salvos.cs src/StationRequest.cs src/GameTargets.cs src/FixedFinStartup.cs tests/CnoBridgeTests.cs tests/BukTargetTests.cs
MONO_PATH="$core" mono BukTargetTests.exe
mcs -r:"$core/Mono.Cecil.dll" -out:OptionalPluginContract.exe tests/OptionalPluginContract.cs
MONO_PATH="$core" mono OptionalPluginContract.exe bin/Release/S75GroundBattery.dll "$CNO_DLL" "$NUCLEAR_OPTION_DIR/NuclearOption_Data/Managed/Assembly-CSharp.dll" "$core"
```

The packaged release uses the 0.35 game and Unity assemblies, including Mirage 159.8.1. The runtime dependencies come from Nuclear Option and BepInEx.

## Player guides

The [English model views](docs/Guides_EN) include [9K37 Buk](docs/Guides_EN/9K37_Buk.jpg), [9S18](docs/Guides_EN/9S18_Buk.jpg), [ADATS](docs/Guides_EN/ADATS.png), [AN/TPS-77](docs/Guides_EN/AN_TPS-77.png), [9K35](docs/Guides_EN/9K35_Strela-10.png), [PAC-1](docs/Guides_EN/PAC-1_Patriot.png) and [PAC-2](docs/Guides_EN/PAC-2_Patriot.png).

The [S-200 sheet](docs/Guides_EN/S-200.png) uses the historical name SA-5 Gammon in its artwork.
