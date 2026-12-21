# Cold War SAM Pack

A BepInEx mod for Nuclear Option. It adds 28 vehicles and stations to the mission editor, covering the S-75, S-125, S-200, S-300P, MIM-23 Hawk, both Patriot variants, 9K35 Strela-10, AN/TPS-77, ADATS, ZSU-23-4 Shilka, 9K33 Osa, 9K37 Buk and 9S18. The plugin registers the units when the game builds its encyclopedia.

**AI disclosure.** AI tools assisted with development of the plugin, models, and documentation.

## Install v1.2.1 for Nuclear Option 0.35

1. Close Nuclear Option. Install BepInEx 5 x64 if needed. Blueprinter is optional.
2. Remove the standalone `CWSPPhysicsFix.dll` if you installed it. Its default folder is `BepInEx/plugins/CWSPPhysicsFix/`.
3. Extract the `BepInEx` folder from `Cold_War_SAM_Pack_v1.2.1_NO_0.35.zip` into the game directory. Replace the existing DLL. Keep one copy at `BepInEx/plugins/ColdWarSAMPack/S75GroundBattery.dll`. Remove any old copy under `BepInEx/plugins/S75GroundBattery/`.
4. Start a fresh mission. In multiplayer, use the same release on the host and all clients.

## What's new in v1.2.1

- **Aircraft and ship physics.** The game now handles its own aircraft updates. CWSP reads the existing value without scheduling another physics transition. This addresses a failure where duplicate aircraft joints could interrupt the shared physics update and prevent ship buoyancy from updating.
- **Volumetric clouds.** CWSP now copies the inputs from the two cloud passes separately. The game keeps its own render graph and camera textures. Cameras with clouds disabled keep native particle rendering.
- **Startup.** The optional smoke renderer loads separately. If the game exposes an unsupported rendering interface, CWSP falls back to native smoke rendering and the rest of the pack remains loaded.

The aircraft fix is built into the main plugin. Cold War Naval Pack requires no change for this update. See [release notes](RELEASE_NOTES.md) for log messages, test coverage and remaining checks.

## v1.2.0 changes since v1.1.2

### New in the mission editor

- **ZSU-23-4 Shilka** adds a radar-equipped, four-gun vehicle with an animated turret and dish.
- **9K33 Osa** adds a six-wheeled vehicle with twin launch banks, 9M33M rounds and an animated tracking radar.
- **9K37 Buk and 9S18** add a mobile launcher and a separate search radar. Each Buk engages one target at a time. Two launchers sharing the same 9S18 can still engage different targets.

### Updates to existing units and effects

- The S-300P now lists the **5V55R** in its inventory. Missions saved with the older round ID load its replacement. Tube covers and launch smoke now follow the cell that fired, including on multiplayer clients.
- Fixed duplicate or stale launch requests and cases where the S-300P could stop firing after a scan. Updated radar links in the mission editor and clarified the names of the S-200 and its support units.
- Reworked the P-35, SNR-75, PRV-17, SNR-125 and 5N62 models. The 76N6 Clam Shell mast now folds into its wreck when destroyed.
- Wind now carries launch smoke, dust and trails. Smoke blends with clouds and crossing stock effects, stays stable when the camera moves, and requires less extra rendering when flying through stock explosion smoke.

## Artwork sources

The 9K37 Buk and 9M38 use the supplied Buk-M1 and wp_sa-11 meshes and textures, with new modelling and finishing work. The 9S18 upper body was built from the supplied photo and model references. The source archive includes both packed Blender inputs. Check permission for the supplied assets before public redistribution.

<details>
<summary>Development builds leading to GitHub release 1.2.0</summary>

### Development build 1.4.1 · One target per Buk launcher

Each 9K37 can engage one target at a time. A second launcher can attack a different target, even when both receive contacts from the same 9S18. A canceled shot frees the launcher immediately. After launch it can choose a new target when the round retires or the original target is gone.

### Development build 1.4.0 · 9K37 Buk and 9S18

The mission editor has two new entries, **9K37 Buk** and **9S18 (Buk)**. The Buk carries four 9M38 models and works on its own. An allied 9S18 within 1 km adds an optional source of game contacts. The 9S18 inherits the stock radar vehicle's game profile. The launcher uses the pack’s 500 m supply rule, ammunition display and launch warning.

Both vehicles share a single textured chassis and use three levels of detail. The 9K37 model measures 9.96 × 3.25 × 3.80 m with a flat rack. The 9S18 model measures 9.96 × 3.25 × 9.02 m. Its deployed height is a visual estimate from the supplied side elevation, scaled to the requested length. The 9S18 has a fixed raised assembly and a rotating antenna.

| 9M38 game setting | Value |
| --- | --- |
| Length, body diameter, span | 5.55 m, 0.40 m, 0.86 m |
| Starting and empty mass | 690 kg and 350 kg |
| Game blast yield | 70 kg TNT equivalent |
| Powered phase | 15 s |
| Speed keyframe | Mach 3 at 10 s |
| Turn limit | 18 G |
| Maximum engagement range | 35 km |

The game log should include `Registered 9K37 Buk, 9S18 (Buk) and 9M38.` The three new keys are `cwsp_Buk`, `cwsp_BukRadar` and `cwsp_BukRound`. Older catalogue keys are unchanged. Offline checks cover the compiled DLL, embedded model dimensions, winding, inventory state and game event callbacks. Flight, rendering and multiplayer still need a live session in Nuclear Option 0.35.

### Development build 1.3.12 · Flying through stock explosion smoke

The two auxiliary transparency draws now use a camera-local stencil. Only pixels covered by CWSP particles or ribbons can contribute. A screen-filling stock explosion still draws normally in the game camera. The stencil is cleared for every smoke view, and includes soft edges and additive flames. The off-screen raster regression compares eight screen-filling particle layers with the 1.3.11 result, including during weather rendering.

### Development build 1.3.11 · Foreground smoke rendering errors

Unity 0.35 rejected the second draw of a native renderer list in 1.3.10. This could produce two errors per frame and leave a dark outline around overlapping effects. The plume and clear-air samples now each receive a fresh renderer list with identical camera, filter and depth settings. Each pair is consumed once. The foreground-list regression exercises the compiled DLL across two cameras, and the raster test checks that a rejected second draw would leave a visible error outside the smoke silhouette.

### Development build 1.3.10 · Overlapping stock and CWSP smoke

The final blend now follows the game's transparent pass. Native transparent fragments in front of CWSP smoke are drawn into both smoke samples using a private, read-only depth target. Rear fragments remain visible through the translucent part of the mod smoke. The same operation is applied to pre-cloud effects before the weather is sampled. Main game cameras also take this path when weather quality skips cloud rendering.

Extra transparent draws run while mod smoke is visible on a supported camera. The depth at each pixel represents the nearest contributing CWSP surface. A native trail between several overlapping CWSP plumes is therefore an approximation.

### Development build 1.3.9 · Smoke flicker during camera movement

The four smoke and weather blending passes now draw their full-screen triangle in view space and restore the camera matrices after each draw. In 1.3.8, converting that triangle to world coordinates could clip it at the near plane as the camera moved. Run `python tests/test_smoke_camera.py` to check clip coverage and sampling for moving cameras.

### Development build 1.3.8 · Register the cloud-aware smoke renderer

In 1.3.7, HarmonyX treated a rendering helper named `Prepare` as a patch initialization callback. It ran before any camera frame existed and interrupted plugin initialization. This left visible trails on the normal pre-cloud layer. The renamed helper runs only while recording the smoke passes. The game log reports `Cold War SAM Pack 1.3.8 loaded.` after patch installation completes.

The smoke hook regression test now installs both patch classes through HarmonyX on the 0.35 game methods and checks their registered transpilers.

### Development build 1.3.7 · Camera rendering when smoke appears

Version 1.3.6 could repeatedly interrupt the 3D view on the first visible plume. The camera projection helper requested `cameraColorTargetHandle` while the render graph was being recorded. On Windows this could pass a null handle to `IsHandleYFlipped`. The plugin now computes the projection with the off-screen target specified explicitly.

The camera records its own cloud composite directly. Smoke samples use the dimensions reported for the current depth target and an explicit off-screen projection. Unsupported targets use the standard pre-cloud particle draw. If the optional cloud blend fails during recording or drawing, or its last pass never runs, the plugin logs the fallback once and uses the game's smoke layer for the rest of the session. In that mode, clouds can obscure foreground smoke. Both paths use the original 1.3.2 particles.

### Development build 1.3.6 · Soft smoke against volumetric clouds

The camera renders the native cloud background at its original scene depth. For visible CWSP smoke it also samples the weather to the plume, using the original particle and ribbon geometry. The original sprite alpha, fade and tint control the final blend. Additive flame contributes light without cutting a hole in the cloud. The 1.3.2 artwork, emission and 9M33M half-size setting carry over.

For overlapping smoke at different distances in one pixel, the cloud lighting uses the nearest contributing smoke sample. The extra weather and compositing passes run on supported game cameras with a visible plume and active volumetric weather. Other cameras keep the ordinary pre-cloud draw.

Run `python tests/check_smoke_raster.py` with NumPy, EGL and OpenGL ES 3 to render low-opacity overlapping puffs against a contrasting cloud and water. The fixture checks the entire silhouette, opaque-surface occlusion and viewing a cloud-crossing trail from both ends.

### Development build 1.3.5 · Original smoke with volumetric cloud depth

The trail, launch cloud, ground dust, connecting ribbon, motor flame and lighting use the 1.3.2 artwork and emission settings. The 9M33M trail and launch puff retain their half-size setting.

The cloud renderer reads the depth of the denser smoke from its own depth buffer. Smoke in front of a cloud remains visible, and the intervening cloud increasingly obscures smoke farther away. The very thin fringe uses the game's pre-cloud composition. The depth geometry is invisible in the scene colour pass.

Run `python tests/check_smoke_raster.py` on Linux with NumPy, EGL and OpenGL ES 3 to check soft edges and cloud-depth ordering from two camera directions in a synthetic scene.

### Development build 1.3.4 · Soft exhaust and local illumination

The pack draws eight filtered, continuous-alpha billows derived from 3-D optical density. An overlapping young core forms the narrow fresh trail. The older wake spreads in the wind. Puff illumination falls off from a burning exhaust, including for the short-lived launch and dust layers. An HDR flame core supplies the bright source for cameras with bloom.

For game cameras with volumetric weather, the two stock cloud passes sample a private copy of resolved camera depth. Small geometric volumes provide the distance to the denser smoke, including the motor and connecting ribbon. These volumes are drawn into a depth-only attachment. The visible particles use a separate transparent material. Very thin fringes at a cloud boundary use the native pre-cloud compositing approximation. If the stock copy or depth shader is unavailable the plugin logs the fallback to that pass.


### Development build 1.3.3 · Cloud depth and exhaust lighting

The cloud renderer in 0.35 samples camera depth. The mod now adds smoke coverage to that depth with the opaque scene. Each puff uses three view-facing sections at different distances. Their coverage and soft internal shading are baked from four three-dimensional density fields. The short ribbon and flame core also write coverage at their own depth. At a cloud boundary this lets weather accumulate along the visible path to each covered sample.

A moving warm point light illuminates the nearby smoke, terrain and deck. It also registers with the game's volumetric cloud lights. The game's graphics settings control cloud lighting quality. The motor light is released at burnout or despawn, while old smoke continues to drift. On systems with only generic URP materials, the fallback uses a simpler fade. The fine coverage pattern can be visible close up.



### Development build 1.3.2 · Smoke rendering and Osa articulation

CWSP uses its original 1.2.0 smoke material on Nuclear Option 0.35's pre-cloud transparency layer. The 9M33M keeps its half-width trail and launch puff.

The Osa's two launcher banks turn with the turret and keep their original 25-degree elevation. The six launch transforms stay attached to the banks. The front radar head follows the game's target elevation on its own pivot. Both the Osa vehicle and its 9M33M now register the anti-missile role used by the stock AI to score hostile missiles.

### Development build 1.3.1 · Original 9K33 Osa vehicle model

The hull, turret, paired containers, six treaded wheels and open radar reflector are newly modelled from the visual references. The vehicle has its own UV layout, olive paint and gloss map. The original CWNP projectile is included with its own artwork.

To regenerate the Osa assets from this source release, run `python tools/osa_art.py` with NumPy and Pillow. The vehicle geometry and paint are generated in `tools/osa_vehicle.py`. The generator reads the bundled CWNP projectile from `tools/inputs/9M33M.cwn2.gz`.

### Development build 1.3.0 · Osa and cloud rendering

The mission editor includes the six-wheel 9K33 Osa with its own radar and six 9M33M cells. The missile uses the CWNP 1.0.7 artwork and game motor settings under a CWSP catalogue ID, so the land unit can be used on its own or alongside CWNP. Its flight trail and launch puff use half the standard visual scale.

Flight smoke, dust and the thin connecting ribbon use the stock cloud-compatible trail material when available, with the game's pre-cloud transparency pass as the fallback.

### Development build 1.2.0 · Nuclear Option 0.35

Built from 1.1.29 against the 0.35 game assemblies. The plugin uses Unity 6 rigidbody properties, reads the supply unit from the updated rearmer component, and clears the cloned missile definition’s cached mass separately from its catalogue mass. The Shilka multiplayer patch discovers the generated Mirage receiver by name and parameter types.

### Development build 1.1.29 · Clam Shell mast collapse and Shilka radar cue

When a 76N6 Clam Shell is destroyed, the mast and lifting arms fall on separate hinges. The wreck continues from the same point in the animation. An idle Shilka turns its turret towards an airborne contact reported by its own radar or a friendly radar within 5 km of the vehicle. The gun station takes control when the game assigns a target. Gun range is 2.5 km.

### Development build 1.1.28 · 5N62 centre assembly

Rebuilt the centre of the 5N62 head from the supplied model and photographs. The long faceted partition extends beyond a shallow shelf with clipped corners. A canted instrument case sits on one side, with a round barrel and a lower rectangular horn on the other. The deployed neutral model measures 9.00 m long, 11.80 m wide and 9.47 m high. The centre projects 1.74 m farther forward than in version 1.1.26.

### Development build 1.1.27 · Radar model corrections

The PRV-17 reflector carries its feed arm on two lugs at the side rim. A tapered triangular lattice reaches inward to the original focal point. The 5N62 head has two outward-facing hoods, a shaped centre partition and a deeper curved lower shelf. The SNR-125 was remodelled from visual study of a reference GLB. The trailer runs across the reflector frontage, the upper reflector is mounted diagonally, and the long lower arm extends over the front of the service deck. The deployed artwork keeps its previous 7.598 m height. It spans 5.810 m across the drawbar axis and 5.147 m fore to aft of the antenna.

### Development build 1.1.26 · PRV-17, SNR-125 and 5N62 models

The PRV-17 reflector is 4 m wide and 10 m tall. It has a solid centre, perforated end panels, rear bracing and a feed centred 3.5 m ahead of the vertex. The SNR-125 has a short four-wheel trailer, a ladder and a perforated service platform. Its deployed envelope measures 5.116 m long, 4.354 m wide and 7.598 m high. The 5N62 has asymmetric reflectors, rear latticework and an access gallery above the cabin. It measures 9 m long, 11.8 m wide and 9.5 m high in the neutral pose. Its azimuth animation turns at 15 degrees per second.

### Development build 1.1.25 · SNR-75 and P-35 models

Rebuilt the deployed SNR-75 from the photo references, with a four-wheel carriage, opening in each side stabiliser, cabin, open access platform, three perforated reflectors and the upright channel. The reference OBJ and all three neutral-pose game meshes measure 5.801 m along the trailer, 8.298 m across the head and 7.352 m high, assuming one OBJ unit per metre. Both P-35 feeds extend 0.293 m farther forward. Its new deployed envelope is 10.293 m long, 10.000 m wide and 11.000 m high.

### Development build 1.1.24 · P-35 model

Rebuilt the P-35 trailer, cabin and asymmetric pair of openwork reflectors from visual references. The deployed neutral-pose model measures 10 m long, 10 m wide and 11 m high at all three detail levels. The cabin and both screens rotate together above the fixed four-wheel trailer. The support link is measured from the fire-control station. In the S-200 group, PRV-17 must be within 1,000 m of 5N62.

### Development build 1.1.23 · Mission-editor radar links

Each launcher links to its fire-control station within 1,000 m. Each battery search or support radar, including PRV-17, links to the fire-control station within 1,000 m. Both limits include exactly 1,000 m.

SNR-125, 5N62 and HPIR require an active friendly search radar. They accept search contacts from the game and from the pack. PRV-17 provides support only.

76N6 Clam Shell shares its native search contacts and retains its Flap Lid confirmation bonus. The nominal game range is 70 km for 1 m² RCS. The dish turns at 20 rpm, with a three-second scan interval in both modes.

The ammunition supply radius for the battery launchers is 500 m. The friendly radar link for Shilka is 5 km. The earlier illustrated guides predate these battery-link changes.

### Development build 1.1.22 · Shilka rate of fire

Each of the four Shilka guns fires at 850 rounds per minute, for a combined cyclic rate of 3,400 rounds per minute.

### Development build 1.1.21 · Shilka turret cheeks

The front of the Shilka turret now has flat cheek faces, clipped outer corners and side plates set inside the main turret silhouette at all three detail levels.

### Development build 1.1.20 · Shilka exterior

The Shilka exterior was revised against both supplied references. The upper hull, wheel spacing, front turret fairings, access hatches, antenna yoke and four barrel jackets have new geometry. All three detail levels use an original olive paint atlas.

### Development build 1.1.19 · Shilka exterior and incoming missiles

The Shilka has a new hull, turret, four-barrel cradle and two-piece radar mount at all three detail levels. The model includes six road wheels per side, separate track shoes on the closer models, a framed driver's hatch, rear engine grilles and a recessed olive radar face. The four gun muzzles follow the animated cradle.

The Shilka uses Nuclear Option's anti-missile role and the pack's existing incoming-missile filter. Eligible hostile missiles have a game target assigned to the Shilka or its faction. A friendly radar unit within 5 km can serve multiple Shilkas. Its stock game controller distributes different detected contacts. When contacts run out, the remaining stations wait. On losing the link, the vehicle resumes local selection.

### Development build 1.1.18 · Shilka and radar updates

The ZSU-23-4 Shilka is available in the mission editor. Its four guns use the 23mm Emplacement from the game, with 500 rounds per barrel and a 2.5 km gun range. The onboard radar has a nominal range of 12 km for a 1 m² contact. Its dish turns at 4 rpm during search and faces the current turret target.

ADATS now has a nominal radar range of 20 km for a 1 m² contact. Its missile range remains 10 km. Each SNR-75 tracks one contact at a time. PAR, P-35, P-12, P-15, 36D6 and 76N6 omit the system suffix in the editor.

The log entry “Registered ZSU-23-4 Shilka” identifies the gun donor. If the required game prefab is missing, the log names it and the rest of the pack loads.

### Development build 1.1.17 · Editor names and minimum target height

The S-200 appears under its new name in the mission editor, map and inventory. Dedicated radars show their system in parentheses. P-12 and P-15 use the S-75 label. AN/TPS-77 is a shared search radar. Existing mission identifiers are preserved.

| Launcher | Minimum target height above the surface |
|---|---:|
| S-300P | 25 m |
| PAC-1 and PAC-2 | 30 m |
| S-75 | 100 m |
| S-200 | 300 m |
| S-125 | 100 m |
| MIM-23 Hawk | 60 m |
| 9K35 and ADATS | 0 m |

### Development build 1.1.16 · S-300P station refresh

Nuclear Option refreshes the S-300P station's selection when its linked detector finishes a scan. Previously, a request that returned without spawning a round could also refresh the selection inside the same physics update and clear it.

### Development build 1.1.15 · 5V55R speed and Flap Lid contacts

The 5V55R uses three times the previous stock motor thrust setting with the existing Mach 5.5 speed cap. The game applies the motor in the direction the projectile faces. The host's existing 5V55R end-of-flight log entry now includes peakMach, the highest speed sampled during that flight.

Flap Lid accepts up to six distinct contacts. When an S-300P launcher reassesses its selection after a shot, it also reads the contacts its linked Flap Lid currently reports. Previously the game's temporary list could already have been cleared at the end of the scan. Each vehicle carries four rounds.

### Development build 1.1.14 · 5V55R movement in Nuclear Option

The 5V55R uses a 25 G limit in Nuclear Option. Its fixed fins use the game's deployed state on every locally simulated spawn. The changed prefab carries no folding animations from the stock model.

During powered flight the stock motor and physics now determine acceleration up to the existing speed cap. The previous pack code could add speed along the current path immediately after the game processed a turn. In this version the speed reached before burnout can differ. The existing post-burn speed adjustment still applies.

### Development build 1.1.13 · S-300P station events and 5V55R artwork

Nuclear Option refreshes its selection in the same frame as a station event. In 1.1.12 the S-300P duplicate-event check rejected every candidate during that refresh. The check now runs when the station receives a fire request. The game can keep its next selection, and a duplicate callback still spends no ammunition.

The 5V55R model and nozzle now inherit the unit's rotation. The observed map icon reads the heading from that same unit. Previously the rendered nose followed the direction of travel, so it could point away from the icon during a turn.

### Development build 1.1.12 · S-300P object lifetime and tube effects

The S-300P now leaves 5V55R object retirement to Nuclear Option. Previously, a pack component could destroy a round on a missed-target report even though this launcher never reserved that round. The spawn adapter also resolves the game's assigned object ID before initialization and preserves it when the prefab writes a placeholder. The host log records the game callback on detonation under CWSP | 5V55R | end=.

Launch smoke and tube covers now use the same cell. The host reads the firing cell directly from the game. Clients match the replicated shot to the rack and update their covers from the station ammo count.

Mission wind now carries the near and far smoke trails, tube puffs, launcher exhaust clouds and ground dust. Clouds already in the scene respond when the wind changes.

### Development build 1.1.11 · S-300P launcher pose

The S-300P's four cells now share a parked pose tilted 4 degrees from vertical toward the contact selected by the game's turret. They stay attached to the truck's rear hinge. A moving truck folds the rack along its bed. Firing uses the same deployed pose as the artwork. The 5V55R prefab also keeps the game's VLSBooster when its stock donor supplies one.

### Development build 1.1.10 · S-300P inventory and Clam Shell

5V55R replaces 5V55K in the S-300P inventory and uses the existing PAC-1 flight preset. Its game range is 85 km. The round keeps the same model, paint, dimensions, mass and speed settings. Old mission IDs load the new round. The existing radar dependencies carry forward.

The 76N6 Clam Shell turns freely at 20 rpm, completing one revolution every three seconds. The antenna no longer follows Flap Lid. The rebuilt trailer, telescopic mast, service platforms and reflector appear in all three levels of detail. The antenna tip sits 39 m above ground.

### Development build 1.1.9 · Game targets and S-300P launch events

The 5V55K now uses the same Nuclear Option seeker startup and radar callback as the S-75. Both resolve the unit ID selected by the game. The 5V55K keeps its own catalogue values and post-burn speed profile. S-300P launchers now reserve a pending game event locally. A completed launch no longer reserves that contact for every launcher in the faction. Contact loss still cancels the station request.

ADATS can select a hostile missile whose assigned destination is the vehicle or another friendly unit. 9K35 also accepts ALM-C450, ALND and other hostile missiles registered by the game as cruise missiles or carrying a turbine component. S-75 and SNR-75 accept aircraft and exclude weaponpack's R6 Longsword. Selection and firing use the same category checks.

The S-300P catalogue log includes `seeker=shared S-75`.

### Development build 1.1.8 · Archived 5V55K profile

The 5V55K now loads its Cold War SAM Pack 1.0.5 Revision 9 profile, including the original post-burn speed behaviour and startup callbacks. Version 1.1.7 selected the S-75 Ground Battery 1.6.1 profile by default. Launch requests still use the 1.1.7 checks.

When the catalogue loads, the log prints `CWSP | S-300P | profile=CWSP 1.0.5 Rev9`. Existing configurations select Revision 9 automatically. To restore your previous profile selection, set `UseRevision9 = false` under `[Compatibility]` in `BepInEx/config/no.ground.s75battery.cfg` and restart the game.

### Development build 1.1.7 · S-300P launch requests

Version 1.1.6 could reject S-300P launch requests even when Flap Lid had published the selected contact. Nuclear Option can turn off per-frame updates on a working detector while its scan task continues. CWSP now checks the game’s detector status and current contact list. This also covers other launchers that use the same check.

An offline regression reproduced the rejection on 1.1.6. The updated tests cover sleeping sensors, actual loss of contact and duplicate requests across all nine launcher variants.

### Development build 1.1.6 · Launcher events and S-300P startup

All nine CWSP launcher variants check that a pending game event still refers to the current selection and observation. Clearing a projectile's target ID cannot by itself authorize a duplicate start while its game object is still active.

The S-300P spawn adapter resolves the 5V55K's assigned network ID when its local Unity reference is missing or stale. It preserves the position supplied for that object when native initialization writes a placeholder over it. The host logs requested and assigned IDs under `CWSP | 5V55K | spawned=`.

The regression tests cover contact loss, reacquisition and spawn callback order using game doubles. Live flight and multiplayer require a game session.

### Development build 1.1.5 · S-75 duplicate launch fix

The S-75 cancels a station request if the turret selection has changed or the linked SNR-75 no longer lists the contact in its current scan. A live S-75 keeps its reservation across a cleared game target ID, preventing duplicate launches for that contact. The host now logs each new S-75 projectile with its launcher, requested target and assigned target under `CWSP | S-75 | spawned=`.

### Development build 1.1.4 · S-75 Ground Battery 1.6.1 compatibility

- The S-300P now defaults to the S-75 Ground Battery 1.6.1 profile.
  The original Unity Start and Update callbacks manage the 5V55K entry.
  When the pack releases this entry, Nuclear Option keeps control of the
  game object. Other units and catalogue values are unchanged.
- The archived plugin used Nuclear Option's built-in game logic. The four
  shared callbacks we checked already matched in CWSP 1.1.3 for this unit.
  CNO-EVIL still takes priority for the features it handles when active.
- In `BepInEx/LogOutput.log`, check for "`CWSP | S-300P | profile=S75 1.6.1`".
  A separate line with "`CWSP | CNO-EVIL`" shows the active integration.
  The old S-75 Ground Battery DLL and CWSP have the same plugin ID.
  Keep only one installed.
- To return to the previous profile, close the game. In `[Compatibility]`
  in `BepInEx/config/no.ground.s75battery.cfg`, set `GroundBattery161` to
  false. `LegacyS300P` then selects 1.1.3 (true) or 1.1.2 (false).
  Restart the game. All peers should use the same build and settings.

The new profile was checked offline against the archived 1.6.1 DLL.
The compiled Start and Update methods matched, as did 37 symbolic paths
through the four shared callbacks with CNO-EVIL inactive. These checks do
not establish in-game outcomes or multiplayer behaviour.

### Development build 1.1.3 · S-300P compatibility profile

- Added an optional earlier CWSP profile for S-300P. Version 1.1.4
  retains it as a fallback.

</details>

## 1.1.2 · Optional CNO-EVIL support

- CWSP detects active CNO-EVIL callbacks independently. CNO-EVIL is
  optional and installed separately. The bridge was checked against
  the metadata of CNO-EVIL 1.1.6.
- The host log includes a limited sample of 5V55K events for comparison.

## 1.1.1 · Smoother transition to the standard flight path

- PAC-1 and PAC-2 keep their opening arc on long flights. The arc fades
  out earlier, leaving the final part of the flight to Nuclear Option.
- The 40 km threshold now applies throughout the flight. Once the map
  distance drops to 40 km, the extra arc stays off for the rest of that
  flight, even if the aircraft moves away again.


## 1.1.0 · New plugin folder and unit IDs

- The plugin folder changed from S75GroundBattery to ColdWarSAMPack.
  The DLL is still named S75GroundBattery.dll.
- All 33 vehicle, station and projectile IDs now use the `cwsp_` prefix.
  The game still recognizes `S75Pack_` and `s75pack_` in saved missions.
  Display names in the editor are unchanged.
- Both Patriot variants received a gentler finish to the arc. Version
  1.1.1 builds on this change.


## 1.0.5 · New units and updates through Revision 9

- 9K35 Strela-10 and 9M37 joined the pack. The vehicle carries 12 rounds.
  Updates improved launcher animation and spin-up audio, removed duplicate
  launch sounds and fixed smoke moving with the model.
- AN/TPS-77 joined the editor on an HLT chassis. AN/MPQ-53 stations now
  operate independently, with sector assignments and grouping removed.
- ADATS arrived with its own radar and 16 MIM-146 rounds. Groups of up to
  five vehicles within 2 km of each other share in-game contacts and
  reduce duplicate assignments. Empty tubes remain visible until reload.
- PAC-1 and PAC-2 gained a distance-based flight arc. Updates reduced
  abrupt speed loss on the 5V55K and revised the MIM-23 Hawk's acceleration
  and smoke trail.
- Visual updates refined the S-125 and SNR-125 models and corrected
  projectiles appearing to fly backwards. HLT and MSV equipment retains
  its weathering without the stray stripes and patches.


## 1.0.4 · S-125 and SNR-125

The stationary S-125 launcher and SNR-125 station joined the mission editor.
Both models have three levels of detail. The launcher shows the remaining
ammunition as the count changes.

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

The `assets/` directory contains the twelve production resources for version 1.2.1. You can build the plugin directly from those files. To change the artwork, edit the Python generators in `tools/` and run the relevant command.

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

The physics test isolates the compiled aircraft refresh guard. The cloud tests install and remove the rendering hooks, simulate camera changes, and check fallback rendering. Run the tests on a local copy of the game libraries.

The compatibility tests use the real HarmonyX runtime and small stand-ins for the game, registry and optional plugin. They exercise plugin load order, a partial installation, session changes, a failed status lookup, cleanup and restoration of CWSP behaviour. The second test inspects metadata in a local copy of CNO-EVIL without loading the plugin. Set `CNO_DLL` to its path. Run from the project root after building.

```sh
core="$NUCLEAR_OPTION_DIR/BepInEx/core"
mcs -out:SmokeRenderRecoveryTests.exe src/SmokeRenderRecovery.cs tests/SmokeRenderRecoveryTests.cs
mono SmokeRenderRecoveryTests.exe
managed="$NUCLEAR_OPTION_DIR/NuclearOption_Data/Managed"
mcs -r:"$core/0Harmony.dll" -r:"$managed/Assembly-CSharp.dll" -r:"$managed/Mirage.dll" -r:"$managed/UnityEngine.CoreModule.dll" -r:"$managed/netstandard.dll" -out:PhysicsRefreshTests.exe tests/PhysicsRefreshTests.cs
MONO_PATH="$managed:$core" mono PhysicsRefreshTests.exe bin/Release/S75GroundBattery.dll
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
