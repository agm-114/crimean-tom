# Hotreload

Hotreload rebuilds the selected 3D unit when you save an asset in an enabled local Sea Power mod or edit an INI under `StreamingAssets/original`. Use the Encyclopedia for general model work or a disposable preview scenario for a specific aircraft and loadout. It requires Keel. [Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3848094519)

## Align aircraft stores

1. Put the aircraft INI in the `aircraft` folder of an enabled local mod. Open that copy in SP.ini. Keep Sea Power open beside it.
2. Load the [F-5E Ferry preview](pylon-preview.ini) and pause. The example uses the stock F-5E, so a local override can start as a copy of `original/aircraft/usaf_f-5e.ini`.
3. Edit the station coordinates in `[WeaponSystem1]` or change the mounted store in `[WeaponSystem1Ferry]`. Save. After a short debounce, the aircraft respawns with the same loadout. Check the model in Sea Power. Player.log also reports each mounted store and its actual aircraft-relative position.

To preview another aircraft, set `Type`, `SquadronReference` and `LoadoutVariant` in the scenario and set `[Hotreload] PreviewUnit` to the same aircraft INI name as `Type`. Only the selected unit of that class is rebuilt. Use a disposable scenario because the game replaces the unit, including its runtime orders and state.

## What reloads

Edits, additions, deletions and renames of INIs, OBJ models, MTL files and images trigger a refresh. Direct edits to vanilla INIs also trigger a refresh. Sea Power applies its usual mod order, so a higher-priority override can mask a vanilla edit. Local mod copies are preferable because game updates can replace stock files. INI changes invalidate the game's INI and modifier caches. Model, material and texture changes invalidate file-backed visual resources, and the displayed unit's spawn template is dropped before rebuilding. The file watcher coalesces editor saves and waits briefly for locked files.

The Encyclopedia supports aircraft, helicopters, vessels, submarines and land units. Steam Workshop directories and executable code are outside the watcher. Asset format support comes from the game's loaders. Weapon prefab internals and catalog-wide changes such as a newly added aircraft class can still require reopening the scene or restarting Sea Power.

## Verification

In 0.2.1, editing the stock F-5E INI directly moved its left Ferry tank to X = -0.1230. Restoring the original bytes triggered a second reload and returned the tank to -0.0340. The restored file matched its pre-test SHA-256.

On Sea Power 0.9.3-261116 with Keel 0.9.0, two saves in the F-5E Ferry preview triggered two reloads. The first moved the left wing tank to aircraft-relative X = -0.1200. The second returned it to -0.0340 and replaced the center 370-gallon tank with a 150-gallon tank. The right tank stayed at +0.0340. The log reported the mounted objects' transforms, and seapower-cli confirmed the selected aircraft still used Ferry. This run exercised aircraft INIs in a preview scenario. The earlier Workshop release verified Encyclopedia INI, OBJ and PNG reloads on the Sampan.

## Build and artwork

Build with `dotnet build src/Hotreload/Hotreload.csproj -c Release -p:DeployToGame=false`. Close Sea Power before deploying a rebuilt DLL. The mod retains the original plugin ID and Workshop item ID. Enable one copy in Keel.

The published thumbnail can be restored from the installed Workshop package. Its SHA-256 is `1EEAF078833966835E93B335E685CCF0889E0DA51267747EABC5917A7D338557`. The thumbnail crops the original photograph and adds a title. Photo by Bilovitskiy, 2022. Original JPEG SHA-256 `33FF684678F01BA8E5A7E6AAC9E552AF7FEDBA991D075FD10470067DF80777D1`. [Old TV3.jpg](https://commons.wikimedia.org/wiki/File:Old_TV3.jpg) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). From the repository root on the default Steam installation:

```powershell
Copy-Item 'C:/Program Files (x86)/Steam/steamapps/workshop/content/1286220/3848094519/thumbnail.jpg' src/Hotreload/thumbnail.jpg
```

See the [packaged changelog](../../src/Hotreload/CHANGELOG.md) for release history.
