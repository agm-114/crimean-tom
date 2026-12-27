# Sea Power mods

This repository contains independent Sea Power mods. Each module owns its DLL and deployment folder.

The [Crimean Tom Workshop bundle](docs/crimean-tom/workshop-bundle.md) packages Amphibs and Deck Tweaks together.

| Module | Source | Documentation |
|---|---|---|
| Crimean Tom | [CrimeanTom.SeaPower](src/CrimeanTom.SeaPower) | [Campaign and scenario generation](docs/crimean-tom/README.md) |
| Deck Tweaks | [DeckTweaks](src/DeckTweaks) | [Aircraft preparation](docs/deck-tweaks/README.md) |
| Boat Ops | [BoatOps](src/BoatOps) | [Wet-deck operations](docs/boat-ops/README.md) |
| Amphibs | [Amphibs](src/Amphibs) | [Amphibious vehicles](docs/amphibs/README.md) |
| Airdrop | [Airdrop](src/Airdrop) | [Aircraft cargo drops](docs/airdrop/README.md) |
| Deckpark | [Deckpark](src/Deckpark) | [Ground units on ships](docs/deckpark/README.md) |
| Spacewar | [Spacewar](src/Spacewar) | [Satellites and orbits](docs/spacewar/README.md) |
| UNREP | [SEARATS/sp-unrep](https://github.com/SEARATS/sp-unrep) | [Supplies tab](external/sp-unrep/docs/unrep/README.md) |
| Sea Power CLI | [Game bridge](src/SeaPower.GameBridge), [CLI](src/SeaPower.Cli) | [UI and simulator inspection](docs/seapower-cli/README.md) |
| Loading Profiler | [Profiler](src/SeaPower.LoadingProfiler), [bootstrap](src/SeaPower.LoadingProfiler.Bootstrap) | [Startup and scenario timings](docs/loading-profiler/README.md) |
| Hotreload | [Hotreload](src/Hotreload) | [Preview models, pylons and loadouts while editing](docs/hotreload/README.md) |
| Quickload | [Quickload](src/Quickload) | [Early main menu and startup loading](docs/quickload/README.md) |

Read [AGENTS.md](AGENTS.md) and the relevant module's docs before changing it. Campaign design and refactoring suggestions do not apply to Deck Tweaks.

## Controls & Settings

Shared controls, settings, and their runtime DLL live in
[SEARATS/sp-controls](https://github.com/SEARATS/sp-controls), pinned here at
`external/sp-controls`. Its filtered history preserves the UI and settings work
from this repository.

Initialize dependencies before building a fresh checkout.

```powershell
git submodule update --init --recursive
```

See the [library guide](external/sp-controls/README.md) for standalone builds,
source packages, runtime dependencies, and the original commit map.

## SeaRats repositories

The workspace pins every SeaRats repository as a submodule. The existing Keel and
Flotilla pins use the organization remotes.

| Repository | Checkout |
| --- | --- |
| RatsSeaPowerKeel | `external/SeaPowerKeel` |
| SeaPowerFlotilla | `external/SeaPowerFlotilla` |
| binaries | `external/binaries` |
| sp-controls | `external/sp-controls` |
| sp-ini | `tools/sp-ini` |
| sp-internals | `external/sp-internals` |
| sp-unrep | `external/sp-unrep` |
| .github | `external/searats-github` |
| crash-reports | `external/crash-reports` |

The public submodules initialize with the command above. The organization
profile and crash reports repositories are private. If you have access,
initialize them explicitly.

```powershell
git submodule update --init --checkout external/searats-github external/crash-reports
```

## Build and deploy

The standalone [Nuclear Option scenario editor](docs/nuclear-option-editor/README.md) lives in `tools/` and has its own solution. Global substitutions update placed units, factory products and reserves, with separate source and output missions.

The projects use the repository's .NET 10 SDK. Mods target `netstandard2.1` for Sea Power; the standalone CLI targets `net10.0` without game dependencies. Run commands from the repository root. Build all modules without deploying:

```powershell
dotnet build CrimeanTom.slnx -p:DeployToGame=false
```

Shared compiler settings and installation defaults live in `src/Directory.Build.props`.

For [main and beta Workshop packages](docs/build-mods.md), select the mods
you want to rebuild. This command leaves Steam on the current branch.

```powershell
./scripts/build-mods.ps1 -Mod UNREP,Amphibs,DeckTweaks -BetaDir 'D:\Sea Power Beta'
```

Omit `-BetaDir` for a main-only package. Controls is packaged separately
when required. UNREP development now happens in
[SEARATS/sp-unrep](https://github.com/SEARATS/sp-unrep), pinned under
`external/sp-unrep`. Its [commit map](external/sp-unrep/docs/commit-map.txt)
connects the two histories.

The default paths expect the Steam installation of Sea Power and the Workshop installation of AnchorChain. Override the `SeaPowerDir` or `AnchorChainDll` MSBuild properties if needed.

On Windows, mod builds deploy by default, including a plain solution build. Close Sea Power before building, or use `-p:DeployToGame=false` for a compile-only build. The CLI remains a standalone tool and is not copied into the game. Deployment does not launch the game or change Mod Manager selections. See each module's docs for its destination. Use the [Sea Power testing workflow](.agents/skills/sea-power-testing/SKILL.md) when runtime verification is needed.

## Browse the installed game code

```powershell
./scripts/decompile-game.ps1
./scripts/decompile-game.ps1 -Assemblies Seapower-Scripts,Noesis.NoesisGUI
./scripts/decompile-game.ps1 -AllManaged
```

Requires `ilspycmd`, installed with `dotnet tool install --global ilspycmd`.
The default exports the complete `Seapower-Scripts`, `Assets`, `Libraries` and
`Plugins` assemblies as C# projects. `-AllManaged` also exports managed engine
and third-party dependencies. Native engine code is not C# and is not decompiled.
Override `-GameDirectory` or set `SEA_POWER_DIR` for another installation.

Output lives under ignored `decompiled/game/<assembly>/<hash>/`, with folders by
namespace. Each export records its source SHA-256 and ILSpy version. Unchanged
exports are skipped; updates get separate directories, preserving older results.
Search with `rg -n 'WaitForLoadingDone' decompiled/game/Seapower-Scripts`.
Generated code is an approximation for local inspection, not source to publish
or a guarantee that the generated project will build. The script does not launch
or modify the game.

## Contributing to AnchorChain

[external/AnchorChain](external/AnchorChain) is a Git submodule pointing to the upstream source. Initialize it after cloning this repository:

```powershell
git submodule update --init --recursive
```

Make fixes on a branch inside that submodule and commit them there. Push to upstream if you have access, or to your fork for a pull request. After the commit is available remotely, stage `external/AnchorChain` in this repository to record the new revision.

The mods build against the installed Workshop DLL. To test a locally built AnchorChain, override `AnchorChainDll` and install the matching DLL in the game separately.
