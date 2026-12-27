# Building and contributing

## Build

You need Windows, Valheim, BepInExPack Valheim, Jotunn and the .NET SDK 8 or later. Close the game and run `build.cmd`. It finds your Valheim folder, compiles `src/` against the game's own libraries and copies the DLL to `BepInEx/plugins/AirborneVikings`. No game files are in this repository, and none may be added.

## Rules that protect players' worlds

- **Never rename** a prefab (`LS_...`) or a saved key (`ls_...`). Valheim deletes pieces it no longer knows.
- Everything saved in a world must still load in the next version.
- Test on a copy of your world.

## Style

Comments in the code are in Danish for now, English is welcome. Texts shown to players go through the `ls_` tokens in `Plugin.cs`, in English and Danish.

By contributing you agree that your work is licensed under the GNU GPL version 3 or later, with the permission in `LICENSE-EXCEPTION.md`.

Much of the code is written with a generative AI (Anthropic Claude) and play-tested by the author.
