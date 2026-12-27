# Building selected mods for Sea Power

Use PowerShell 7.2 or newer. Initialize submodules with
`git submodule update --init --recursive`. Install the .NET 10 SDK and
runtime, or a compatible newer SDK with the .NET 10 runtime for the
SP Internals generator. Use the main Sea Power installation with Harmony
and the Workshop copy of AnchorChain. Override the paths with `-MainDir`
and `-AnchorChainDll` if needed.

## Build for main today

```powershell
$packages = ./scripts/build-mods.ps1 -Mod UNREP,Amphibs,DeckTweaks
```

The command builds Release packages under a new
`artifacts/mod-builds/<run>/packages` folder. It returns that folder's path.
Use `-OutputDirectory` for a new folder of your choice. It never launches,
deploys to or changes the active game. A main-only build produces a single
plugin per mod and needs no branch selector.

## Add a beta

Keep Steam on main. Point the script at a second installation or a local
copy of the beta's complete `Sea Power_Data/Managed` folder. Do not mix
game DLLs from different builds. Keep snapshots outside Git.

```powershell
$packages = ./scripts/build-mods.ps1 -Mod UNREP,Amphibs,DeckTweaks,TRAM -BetaDir 'D:\Sea Power Beta'
```

The script reads the game version from `Sea Power_Data/globalgamemanagers`.
For a detached Managed folder, pass the actual beta version explicitly.

```powershell
$packages = ./scripts/build-mods.ps1 -Mod sp-controls,sp-internals -BetaDir 'D:\Snapshots\Beta\Managed' -BetaVersion $betaVersion
```

Each compile uses its own game references, restore files, generated bindings
and output directories. Use `#if SP_BETA` or `#if SP_MAIN` for API differences
in this build script. Keep the ordinary `dotnet build` path working when
neither symbol is set. `inputs.json` beside the build directories records
the game versions and hashes.

## What to distribute

- Distribute the individual mod folder. For example, `Amphibs/` contains
  `Amphibs.dll`, `Amphibs.Beta.dll`, `keel.ini` and one set of shared data.
  Preserve the folder layout. Both plugins find their INIs next to the DLL.
- Mods referencing Controls also produce `ControlsAndSettings/`. Distribute
  that separately. It contains `Controls.dll` and `beta/Controls.dll` so
  both keep their assembly name for dependency lookup.
- Controls embeds the SP Internals bindings generated for each game.
  Request `-Mod sp-internals` only if you also need standalone library
  files. The `SP.Internals/` folder is for consumers of that library.
  Include its matching rules when integrating it into a mod.
- TRAM is a data-only package. Its INIs are shared and it has no DLLs.
  Check content against both builds before releasing. Keel selects code,
  not alternate data files.
- Restore missing art with [the icon script](../scripts/mod-icons.md)
  before preparing a Workshop upload. Keep all packages, generated code
  and reference snapshots out of Git.

Dual packages require [Keel's GameVersions support](../external/SeaPowerKeel/docs/for-mod-authors.md#select-dlls-by-game-build).
Keel checks the SHA-256 of the installed `Seapower-Scripts.dll`. This
distinguishes builds with the same version label. Identical inputs are
rejected. An unknown game hash selects neither DLL, so rebuild the package
when Steam changes either game's scripts. The compatibility range in
`_info.ini` is for Sea Power's mod list. It does not control DLL selection.

For the combined Amphibs and Deck Tweaks item, use
[the bundle script](crimean-tom/workshop-bundle.md). Publishing is a
separate, explicit step.
