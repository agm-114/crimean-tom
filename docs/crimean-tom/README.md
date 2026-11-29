# Crimean Tom

## 0.3.5 unreleased

- Campaign offer selection, completion rewards and Task Force Builder hooks use generated Sea Power bindings.
- The mod embeds bindings generated from the pinned sp-internals submodule.
  Verified by Release build and offline member resolution against Sea Power `0.9.3-261116`.

## 0.3.4 unreleased

- Targets Sea Power `0.9.3-261116`. Fixes a startup failure when the campaign
  mission generator has overloads for missions with and without assigned groups.
- Removes the old submarine contact patch. The game now checks task-force
  relationships itself.
- The roster now includes numbered squadrons that inherit their nation's
  settings from `[Default]`. Checked the three affected stock aircraft and
  a roster with an explicit squadron override.
- Verified that Keel starts Operations with both Euromod packs enabled.

## 0.3.2 unreleased

- Uses the renamed `Controls`, `Settings`, and `UI` projects and namespaces.


## 0.3.1 unreleased

- Builds shared UI from the pinned `SEARATS/sp-controls` submodule.
- Initialize dependencies with `git submodule update --init --recursive`
  before building this checkout.
- Verification passed for the migrated Release solution build.

Crimean Tom manages a mercenary operations campaign between Sea Power battles.
It generates complete standalone missions, imports their results and manages the
player's persistent task force. It has no campaign server, companion process,
background simulation, live unit streaming or custom strategic map.

The module includes native commander and fleet setup, coalition-aware unit
selection, generated scenarios, campaign contracts, salvage, a ship market,
group assignments and readiness management. Standalone scenarios offer more
families and variants than the campaign currently uses. F8 opens the campaign
autoresolve diagnostic.

## Documentation

- [Development guide](development-guide.md): architecture, runtime flow, verification and known limitations.
- [Fleet generation](fleet-generation.md): force construction and implemented scenario variants.
- [Naval contracts](mercenary-naval-contracts.md): mission-family design catalog.
- [Scenario and campaign plan](scenario-and-campaign-generation-plan.md): generation requirements and acceptance checklist.
- [Sea Power mission tools](sea-power-mission-tools.md): native format and mission-editor capabilities used by this module.
- [Refactoring backlog](refactoring/README.md): candidates to validate before implementing.

## Build and deploy

Run from the repository root. Build without touching the game:

```powershell
dotnet build src/CrimeanTom.SeaPower/CrimeanTom.SeaPower.csproj -p:DeployToGame=false
```

Build and deploy this module on Windows:

```powershell
dotnet build src/CrimeanTom.SeaPower/CrimeanTom.SeaPower.csproj -p:DeployToGame=true
```

Crimean Tom also deploys by default when `DeployToGame` is omitted. Its DLL goes
to `Sea Power_Data/StreamingAssets/CrimeanTomOperations`; campaign content goes
to `Sea Power_Data/StreamingAssets/user/campaigns/crimean-tom-operations`.
See the [repository README](../../README.md) for shared prerequisites and
AnchorChain setup.

Shared compiler settings and game installation defaults live in
`src/Directory.Build.props`. The campaign project derives its source assets from
`CampaignContentDirectory`; deployment paths remain separate. When changing the
release version, update both the project `Version` and `Plugin.cs`'s `ACPlugin`
attribute, currently `0.3.5`.

Unit metadata used in scenario generation retains repeated INI sections in order.
A duplicate key replaces its earlier value within that section; lookups use the
first matching section that contains the key. Each aircraft definition is parsed
once per carrier package. The roster and combat-profile readers have different
inheritance and header rules and remain separate.

The retired server-simulation implementation remains on
`codex/archive-server-simulation-2026-09-04`.
