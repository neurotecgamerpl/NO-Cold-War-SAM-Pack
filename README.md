# Cold War SAM Pack

A BepInEx mod for Nuclear Option. It adds 19 vehicles and stations to the mission editor, covering the S-75, SA-5 Gammon, S-300P, MIM-23 Hawk, and both Patriot variants. The plugin registers the units when the game builds its encyclopedia.

**AI disclosure.** AI tools assisted with development of the plugin, models, and documentation.

## Install version 1.0.0

1. Install BepInEx 5 x64 in your Nuclear Option game folder.
2. Download `Cold_War_SAM_Pack_1.0.0.zip` from the GitHub release. Close the game and merge the archive’s `BepInEx` folder into your game folder.
3. Start the game and open the mission editor. To verify that the plugin loaded, search `BepInEx/LogOutput.log` for `Cold War SAM Pack 1.0.0 loaded.`

The pack works without Blueprinter.

## Build from source

This release was compiled against the Nuclear Option **0.34.6** game assembly and **BepInEx 5.4.23.3**. The project reads the game, Unity and Mirage references from your local game installation. HarmonyX comes from the BepInEx core folder.
