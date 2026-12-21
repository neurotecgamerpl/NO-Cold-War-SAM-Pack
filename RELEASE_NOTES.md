# Cold War SAM Pack v1.2.1

For Nuclear Option 0.35 with BepInEx 5 x64.

## Fixes

- Integrated the aircraft physics hotfix into CWSP. The mod now uses the aircraft’s existing altitude value. This avoids repeated physics transitions that could leave duplicate joints on aircraft and disrupt ship buoyancy.
- Replaced the fixed argument list used for volumetric clouds. The smoke renderer now takes a copy of the inputs for each pass and preserves the original camera textures. This removes the failing injection in `CloudPass.RecordRenderGraph`.
- Isolated the optional cloud renderer from the rest of the plugin. Unsupported rendering layouts fall back to the game’s particle draw. Cameras without a cloud pass keep their normal smoke.
- Preserved the existing 28 editor entries, model and sound resources, and plugin identifier.

## Updating

Close the game and remove the separate `CWSPPhysicsFix.dll`. Extract `BepInEx` from the release ZIP into the game directory, replacing the old CWSP DLL. Keep one copy of `BepInEx/plugins/ColdWarSAMPack/S75GroundBattery.dll`. Use the same version on the host and clients, then start a new mission.

## Checking the installation

In `BepInEx/LogOutput.log`, look for `Cold War SAM Pack 1.2.1 loaded.` and `CWSP physics | built-in aircraft refresh guard active`.

| Message | Meaning |
| --- | --- |
| `CWSP clouds \| smoke composite active` | Optional cloud rendering hooks were installed. |
| `CWSP clouds \| native rendering active` | The game is drawing smoke with its normal particle renderer. The warning includes the reason. |
| `CWSP smoke: native rendering for the rest of this session` | The optional renderer stopped after a runtime error. The main plugin remains loaded. |

## Validation

The release builds with .NET 8 and BepInEx 5.4.23.3. Offline tests covered the compiled aircraft guard, two available Nuclear Option 0.35 builds, a simulated change to the cloud method signature, repeated camera cycles, and fallback to native rendering. The source package includes the tests. Game and BepInEx libraries are local build dependencies and are excluded from both downloads.

A full Unity session with CWSP and CWNP together remains to be verified. For a regression check, run the same mission for at least 40 minutes, change camera distance around AI aircraft, and check ship buoyancy. Check smoke with clouds enabled and disabled. If a problem recurs, save both `Player.log` and `BepInEx/LogOutput.log` from that session before restarting the game.
