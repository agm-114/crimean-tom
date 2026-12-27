#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$Mod,
    [string]$MainDir = $env:SEA_POWER_DIR,
    [string]$BetaDir,
    [string]$MainVersion,
    [string]$BetaVersion,
    [string]$AnchorChainDll,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$MainDir) { $MainDir = 'C:\Program Files (x86)\Steam\steamapps\common\Sea Power' }

function Get-GameInput([string]$Branch, [string]$Path, [string]$Version) {
    $directory = (Resolve-Path -LiteralPath $Path).Path
    $managed = Join-Path $directory 'Sea Power_Data/Managed'
    if (Test-Path -LiteralPath "$directory/Seapower-Scripts.dll") { $managed = $directory }
    $scripts = Join-Path $managed 'Seapower-Scripts.dll'
    if (!(Test-Path -LiteralPath $scripts -PathType Leaf)) {
        throw "Missing $scripts. Pass a $Branch installation or its Managed directory."
    }
    $settings = Join-Path (Split-Path $managed) 'globalgamemanagers'
    if (!$Version -and (Test-Path -LiteralPath $settings -PathType Leaf)) {
        $data = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($settings))
        $found = @([regex]::Matches($data, '\b\d+\.\d+\.\d+-\d{6}\b') | ForEach-Object Value | Sort-Object -Unique)
        if ($found.Count -eq 1) { $Version = $found[0] }
    }
    if ($Version -notmatch '^\d+\.\d+\.\d+(-[a-z0-9.-]+)?$') {
        throw "Supply -$($Branch)Version for this build, e.g. 0.9.3-261116. Managed-only snapshots need an explicit version."
    }
    [pscustomobject]@{
        Branch = $Branch
        Managed = $managed
        Version = $Version
        Hash = (Get-FileHash -LiteralPath $scripts -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

$main = Get-GameInput main $MainDir $MainVersion
$inputs = @($main)
if ($PSBoundParameters.ContainsKey('BetaDir')) {
    $beta = Get-GameInput beta $BetaDir $BetaVersion
    if ($main.Hash -eq $beta.Hash) { throw 'Main and beta have identical Seapower-Scripts.dll hashes. Keel cannot distinguish them.' }
    $inputs += $beta
} elseif ($BetaVersion) { throw 'Specify -BetaDir with -BetaVersion.' }

# Controls embeds SP Internals. An explicit standalone bindings build is a library, not a third DLL in each mod.
$projects = [ordered]@{}
$names = @($Mod -split ',' | ForEach-Object { $_.Trim() })
foreach ($name in $names) {
    switch ($name) {
        { $_ -in 'Controls','sp-controls','ControlsAndSettings' } {
            $projects.Controls = "$root/external/sp-controls/src/Controls/Controls.csproj"
        }
        { $_ -in 'SpInternals','sp-internals','SP.Internals' } {
            $projects.SpInternals = "$root/external/sp-internals/src/SpInternals/SpInternals.csproj"
        }
        'UNREP' { $projects.UNREP = "$root/external/sp-unrep/src/UNREP/UNREP.csproj" }
        'TRAM' { continue } # Shared INIs only.
        default {
            if ($name -notmatch '^[A-Za-z][\w.]*$' -or !(Test-Path -LiteralPath "$root/src/$name/_info.ini")) {
                throw "Unknown mod '$name'. Specify mod project names such as Amphibs, DeckTweaks or UNREP."
            }
            $file = Get-Item -LiteralPath "$root/src/$name/$name.csproj"
            $projects[$file.BaseName] = $file.FullName
        }
    }
}
foreach ($project in @($projects.Values)) {
    if (!(Test-Path -LiteralPath $project -PathType Leaf)) { throw "Missing $project. Initialize Git submodules recursively." }
    if (Select-String -LiteralPath $project -Pattern 'Controls\.csproj|\$\(ControlsProject\)' -Quiet) {
        $projects.Controls = "$root/external/sp-controls/src/Controls/Controls.csproj"
    }
}

# Never invoke deployment targets. A clean per-run tree isolates restore, generated bindings and Workshop staging.
$run = Join-Path $root "artifacts/mod-builds/$([guid]::NewGuid().ToString('N'))"
if (!$OutputDirectory) { $OutputDirectory = "$run/packages" }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw "Choose a new output directory: $OutputDirectory" }
New-Item -ItemType Directory -Path $run | Out-Null
$sdk = Get-Content -LiteralPath "$root/global.json" -Raw | ConvertFrom-Json
$sdk.sdk.rollForward = 'major'
$sdk | ConvertTo-Json | Set-Content -LiteralPath "$run/global.json"
$gameRoot = Split-Path (Split-Path $main.Managed)
if ($AnchorChainDll) { $AnchorChainDll = (Resolve-Path -LiteralPath $AnchorChainDll).Path }

function Build-Projects($Game, [string[]]$Names, [string]$Group) {
    if (!$Names.Count) { return }
    $build = "$run/$($Game.Branch)"
    $sln = "$build/$Group.slnx"
    $lines = foreach ($name in $Names) {
        $relative = [IO.Path]::GetRelativePath($build, $projects[$name])
        '  <Project Path="' + [Security.SecurityElement]::Escape($relative) + '" />'
    }
    @('<Solution>') + $lines + '</Solution>' | Set-Content -LiteralPath $sln
    $options = @(
        'build', $sln, '-c', 'Release', '--artifacts-path', "$build/$Group", '-m:1', '-warnaserror:MSB3245',
        '-p:DeployToGame=false', "-p:SeaPowerDir=$gameRoot", "-p:GameManaged=$($Game.Managed)",
        "-p:SeaPowerBranch=$($Game.Branch)", "-p:SeaPowerScriptsSha256=$($Game.Hash)",
        "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/ModBuild.targets",
        "-p:SeaPowerOutputIndex=$build", '-p:ShouldUnsetParentConfigurationAndPlatform=false'
    )
    if ($AnchorChainDll) { $options += "-p:AnchorChainDll=$AnchorChainDll" }
    & dotnet @options | Out-Host
    if ($LASTEXITCODE) { throw "$Group build failed for $($Game.Branch). No packages published." }
}

Push-Location -LiteralPath $run
try {
    foreach ($game in $inputs) {
        Write-Host "Building $($game.Branch) $($game.Version) against $($game.Managed)"
        New-Item -ItemType Directory -Path "$run/$($game.Branch)" | Out-Null
        Build-Projects $game @($projects.Keys | Where-Object { $_ -ne 'SpInternals' }) 'plugins'
        # The standalone and embedded generators both have the project name Generate.
        if ($projects.Contains('SpInternals')) { Build-Projects $game @('SpInternals') 'bindings' }
        if ((Get-FileHash -LiteralPath "$($game.Managed)/Seapower-Scripts.dll").Hash -ne $game.Hash) {
            throw "Game files changed during the $($game.Branch) build. Rebuild against a stable snapshot."
        }
    }
} finally { Pop-Location }

function Copy-ModContent([string]$Name, [string]$Source, [string]$Destination, [string]$Bin) {
    if ($Name -eq 'SpInternals') { return }
    if ($Name -eq 'Controls') {
        $Source = "$run/main/controls"
    }
    $files = @('_info.ini')
    foreach ($item in 'thumbnail.jpg','CHANGELOG.md','unit_extensions','language_en','missions') {
        if (Test-Path -LiteralPath "$Source/$item") { $files += $item }
    }
    $files += switch ($Name) {
        'Controls' { 'README.md' }
        'Amphibs' { 'amphibious-variants.ini' }
        'BoatOps' { 'boat-ops.ini' }
        'Deckpark' { 'deckpark.ini' }
        'Airdrop' { 'airdrop.ini' }
        'Spacewar' { 'spacewar.ini' }
        'UNREP' {
            'supplies.ini','supplies.yml'
            Copy-Item -LiteralPath "$Source/scenarios" -Destination "$Destination/missions" -Recurse
            if (Test-Path -LiteralPath "$Source/MNO-LICENSE.txt") {
                Copy-Item -LiteralPath "$Source/MNO-LICENSE.txt" -Destination $Destination
            }
            Copy-Item -LiteralPath "$Source/Rigging/Vertrep/LICENSE" -Destination "$Destination/VERTREP-LICENSE.txt"
            Copy-Item -LiteralPath "$Bin/YamlDotNet.dll" -Destination $Destination
        }
        'Quickload' {
            Copy-Item -LiteralPath "$Bin/Quickload.Prefetch.dll" -Destination $Destination
            if (Test-Path "$Source/CacheBundles") { 'CacheBundles' }
        }
    }
    foreach ($item in $files) {
        if ($item) { Copy-Item -LiteralPath "$Source/$item" -Destination $Destination -Recurse }
    }
    $moduleName = $Name -creplace '([a-z])([A-Z])', '$1-$2'
    $notes = Join-Path (Split-Path (Split-Path $Source)) "docs/$($moduleName.ToLowerInvariant())/changelog.md"
    if (Test-Path -LiteralPath $notes) { Copy-Item -LiteralPath $notes -Destination "$Destination/CHANGELOG.md" }
}

function Set-GameCompatibility([string]$Path, [switch]$DataOnly) {
    $info = [IO.File]::ReadAllText($Path)
    $versions = @($inputs.Version | Sort-Object { [version]($_.Split('-')[0]) } -Unique)
    $rule = "ExactVersion=$($versions[0])"
    if ($versions.Count -gt 1) {
        $rule = "GreaterThanEqualToVersion=$($versions[0])" + [Environment]::NewLine + "LessThanEqualToVersion=$($versions[-1])"
    }
    $pattern = '(?im)^ExactVersion[ \t]*=[^\r\n]+'
    if ([regex]::Matches($info, $pattern).Count -ne 1) { throw "Expected one ExactVersion in $Path" }
    $info = $info -replace $pattern, $rule
    if ($inputs.Count -eq 2 -and !$DataOnly) {
        $info = $info -replace '(?im)^(Description=[^\r\n]*)', '$1\n\nThis dual-build package requires Keel for game build selection.'
    }
    [IO.File]::WriteAllText($Path, $info)
}

if ('TRAM' -in $names) {
    $tram = "$run/staging/TRAM"
    New-Item -ItemType Directory -Path $tram | Out-Null
    Copy-ModContent 'TRAM' "$root/content/workshop/tram" $tram
    Set-GameCompatibility "$tram/_info.ini" -DataOnly
}
foreach ($name in $projects.Keys) {
    $folder = switch ($name) {
        'Controls' { 'ControlsAndSettings' }
        'SpInternals' { 'SP.Internals' }
        'SeaPower.GameBridge' { 'SeaPowerGameBridge' }
        'CrimeanTom.SeaPower' { 'CrimeanTomOperations' }
        default { $name }
    }
    $dest = "$run/staging/$folder"
    New-Item -ItemType Directory -Path $dest | Out-Null
    $rules = @('[GameVersions]')
    foreach ($game in $inputs) {
        $dll = (Get-Content -LiteralPath "$run/$($game.Branch)/$name.txt" -Raw).Trim()
        $file = [IO.Path]::GetFileName($dll)
        if ($game.Branch -eq 'main') {
            Copy-ModContent $name (Split-Path $projects[$name]) $dest (Split-Path $dll)
        } elseif ($name -in 'Controls','SpInternals') {
            # Keel indexes referenced assemblies by filename. Preserve the simple name for both versions.
            New-Item -ItemType Directory -Path "$dest/beta" | Out-Null
            $file = "beta/$file"
        } else {
            # Mods read shared INIs relative to Assembly.Location.
            $file = [IO.Path]::GetFileNameWithoutExtension($dll) + '.Beta.dll'
        }
        Copy-Item -LiteralPath $dll -Destination "$dest/$file"
        $rules += "$file = sha256:$($game.Hash)"
    }
    if ($inputs.Count -eq 2) { $rules | Set-Content -LiteralPath "$dest/keel.ini" -Encoding utf8NoBOM }
    if ($name -ne 'SpInternals') { Set-GameCompatibility "$dest/_info.ini" }
}
$inputs | Select-Object Branch,Version,Hash | ConvertTo-Json -AsArray | Set-Content "$run/inputs.json"
New-Item -ItemType Directory -Path (Split-Path $OutputDirectory) -Force | Out-Null
if ([IO.Path]::GetPathRoot($run) -eq [IO.Path]::GetPathRoot($OutputDirectory)) {
    [IO.Directory]::Move("$run/staging", $OutputDirectory)
} else {
    Copy-Item -LiteralPath "$run/staging" -Destination $OutputDirectory -Recurse
}
Write-Output $OutputDirectory
