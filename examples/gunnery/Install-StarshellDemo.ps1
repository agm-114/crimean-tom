param(
    [string]$SeaPowerDir = 'C:\Program Files (x86)\Steam\steamapps\common\Sea Power'
)
$ErrorActionPreference = 'Stop'
$assets = Join-Path $SeaPowerDir 'Sea Power_Data/StreamingAssets'
$source = Join-Path $assets 'original/vessels'
$demo = Join-Path $assets 'GunneryStarshellDemo'
if (Test-Path -LiteralPath $demo) { throw "Local demo mod already exists: $demo" }
$vessels = Join-Path $demo 'vessels'
$missions = Join-Path $demo 'missions/Gunnery'
$ship = Join-Path $vessels 'gunnery_demo_sovremenny.ini'
$variants = Join-Path $vessels 'gunnery_demo_sovremenny_variants.ini'
$mission = Join-Path $missions 'gunnery-starshell-demo.ini'
foreach ($path in $ship, $variants, $mission) {
    if (Test-Path -LiteralPath $path) { throw "Demo file already exists: $path" }
}
$template = [IO.File]::ReadAllText((Join-Path $source 'wp_em_sovremenny.ini'))
$magazine = [regex]'(?m)^Ammunition1=wp_cal_130mm(?=\r?$)'
if ($magazine.Matches($template).Count -ne 2) { throw 'Expected two stock 130 mm magazines.' }
New-Item -ItemType Directory -Force -Path $vessels, $missions | Out-Null
$testShip = $magazine.Replace($template, 'Ammunition1=wp_cal_130mm_ss')
# Expose only the forward AK-130, with one starshell in its magazine.
$testShip = $testShip.Replace('[WeaponSystem1]', '[UnusedForwardSAM]').Replace('[WeaponSystem9]', '[WeaponSystem1]')
$testShip = $testShip.Replace('NumberOfWeaponSystems=17', 'NumberOfWeaponSystems=1')
$testShip = $testShip.Replace('Ammunition1_Count=500', 'Ammunition1_Count=1')
[IO.File]::WriteAllText($ship, $testShip)
[IO.File]::Copy((Join-Path $source 'wp_em_sovremenny_variants.ini'), $variants)
[IO.File]::Copy((Join-Path $PSScriptRoot 'starshell-demo.ini'), $mission)
[IO.File]::Copy((Join-Path $PSScriptRoot '_info.ini'), (Join-Path $demo '_info.ini'))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'language_en') -Destination $demo -Recurse
