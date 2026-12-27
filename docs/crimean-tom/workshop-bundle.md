# Crimean Tom Workshop bundle

Crimean Tom installs Amphibs and Deck Tweaks together. The Workshop listing
links to the standalone mods for details. Enable the bundle or the standalone
mods in Sea Power's Mod Manager. Install Controls & Settings. Single-build
packages work with AnchorChain and its preloader or Keel. Dual-build
packages require Keel. [Crimean Tom on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3838295187).

From a fresh checkout, run `./scripts/create-mod-icons.ps1 -Mod crimean-tom` to restore the Workshop thumbnail.

Use the release packages for both components as inputs. Their `_info.ini`
files must declare the same Sea Power version. For a release of one component,
use its new package and the other component's matching published package.

To build both components and package the bundle locally, use PowerShell 7.

```powershell
./scripts/publish-crimean-tom.ps1 -Build -BetaDir 'D:\Sea Power Beta'
```

Omit `-BetaDir` to build for main alone. For a standalone Managed folder,
also pass `-BetaVersion` with the version shown by that build of Sea Power.
See [building selected mods](../build-mods.md) for inputs and outputs.
The bundle combines the four DLLs and their hash rules in one folder.
Both components must target the same pair of builds. Controls remains
a separate Workshop item and the bundle script never uploads it.

With Sea Power running and the Game Bridge enabled, release a component and
refresh the bundle with one command:

```powershell
./scripts/publish-crimean-tom.ps1 -AmphibsPackage C:/Mods/Amphibs -DeckTweaksPackage C:/Mods/DeckTweaks -Update DeckTweaks -Publish
```

Use `-Update Amphibs` for Amphibs or `-Update Both` to release both. The script
previews each listing before submitting the updates. Use `-Preview` in place of
`-Publish` to review the release. Add `-AmphibsPreviews` or
`-DeckTweaksPreviews` to upload new gallery images to that component. Use
`-Update Bundle` to refresh only Crimean Tom. Run without `-Publish` or
`-Preview` to package locally under `artifacts/workshop/`.
