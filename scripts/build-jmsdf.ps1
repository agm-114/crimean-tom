[CmdletBinding()]
param(
    [string]$GameDirectory = $env:SEA_POWER_DIR,
    [string]$AssetZip
)

$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../external/jmsdf'))
if (-not $GameDirectory) {
    $steam = (Get-ItemProperty 'HKCU:/Software/Valve/Steam').SteamPath
    $libraries = Select-String -LiteralPath (Join-Path $steam 'steamapps/libraryfolders.vdf') -Pattern '"path"\s+"([^"]+)"'
    $GameDirectory = $libraries | ForEach-Object {
        Join-Path ($_.Matches[0].Groups[1].Value.Replace('\\','\')) 'steamapps/common/Sea Power'
    } | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'Sea Power.exe') } | Select-Object -First 1
}
if (-not $GameDirectory -or -not (Test-Path -LiteralPath (Join-Path $GameDirectory 'Sea Power.exe'))) {
    throw 'Pass -GameDirectory with the path to the installed Sea Power game.'
}
$destination = [IO.Path]::GetFullPath((Join-Path $GameDirectory 'Sea Power_Data/StreamingAssets/JMSDF Carriers (beta)(modified)'))
if (-not (Test-Path -LiteralPath (Join-Path $source '_info.ini') -PathType Leaf)) {
    throw 'Initialize the private submodule with git submodule update --init --checkout -- external/jmsdf.'
}
if ($destination.Equals($source, [StringComparison]::OrdinalIgnoreCase) -or
    $destination.StartsWith($source + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a game installation outside the source checkout.'
}
if ($AssetZip) {
    & python (Join-Path $source 'scripts/restore_assets.py') $AssetZip
    if ($LASTEXITCODE) { throw 'Could not restore JMSDF assets.' }
}
$shipModels = Join-Path $source 'assets/models/ships'
foreach ($ship in Get-ChildItem -LiteralPath $shipModels -Directory) {
    if (-not (Test-Path -LiteralPath (Join-Path $ship.FullName ($ship.Name + '.obj')) -PathType Leaf)) {
        throw "Missing $($ship.Name).obj. Supply the carrier ZIP with -AssetZip."
    }
}
if (-not (Get-ChildItem (Join-Path $source 'assets') -File -Recurse -Filter '*.png' | Select-Object -First 1)) {
    throw 'Missing textures. Supply the carrier ZIP with -AssetZip.'
}
& robocopy $source $destination '*.ini' '*.obj' '*.png' /S /XJ /XD .git scripts /R:1 /W:1 /NP /NFL /NDL /NJH /NJS
if ($LASTEXITCODE -ge 8) { throw "Copy failed with robocopy exit code $LASTEXITCODE." }
Write-Output "Built JMSDF Carriers in $destination"
exit 0
