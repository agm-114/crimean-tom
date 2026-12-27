[CmdletBinding(DefaultParameterSetName='Packages')]
param(
    [Parameter(Mandatory,ParameterSetName='Packages')][string]$AmphibsPackage,
    [Parameter(Mandatory,ParameterSetName='Packages')][string]$DeckTweaksPackage,
    [Parameter(Mandatory,ParameterSetName='Build')][switch]$Build,
    [Parameter(ParameterSetName='Build')][string]$MainDir,
    [Parameter(ParameterSetName='Build')][string]$MainVersion,
    [Parameter(ParameterSetName='Build')][string]$BetaDir,
    [Parameter(ParameterSetName='Build')][string]$BetaVersion,
    [ValidateSet('Bundle', 'Amphibs', 'DeckTweaks', 'Both')][string]$Update = 'Bundle',
    [string]$AmphibsPreviews,
    [string]$DeckTweaksPreviews,
    [string]$ChangeLog,
    [switch]$Preview,
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$listing = Join-Path $repo 'content/workshop/crimean-tom'
$cli = Join-Path $repo 'src/SeaPower.Cli/bin/Debug/net10.0/seapower-cli.exe'
if ($Build) {
    $options = @{}
    foreach ($key in 'MainDir','MainVersion','BetaDir','BetaVersion') {
        if ($PSBoundParameters.ContainsKey($key)) { $options[$key] = $PSBoundParameters[$key] }
    }
    $packages = & "$PSScriptRoot/build-mods.ps1" -Mod Amphibs,DeckTweaks @options
    $AmphibsPackage = Join-Path $packages Amphibs
    $DeckTweaksPackage = Join-Path $packages DeckTweaks
    Write-Host "Standalone packages including Controls: $packages"
}
$components = @(
    @{ Name = 'Amphibs'; Path = $AmphibsPackage; Files = @('Amphibs.dll', 'amphibious-variants.ini'); ContentFolders = @('unit_extensions'); Previews = $AmphibsPreviews }
    @{ Name = 'DeckTweaks'; Path = $DeckTweaksPackage; Files = @('DeckTweaks.dll'); OptionalFiles = @('rearm-times.ini'); ContentFolders = @('language_en'); Previews = $DeckTweaksPreviews }
)

function Get-GameCompatibility($text) {
    $section = [regex]::Match($text, '(?ims)^\[Compatibility\]\s*(.*?)(?=^\[|\z)').Groups[1].Value
    $rules = [regex]::Matches($section, '(?im)^(ExactVersion|GreaterThanEqualToVersion|LessThanEqualToVersion)[ \t]*=[ \t]*([^\r\n]+)')
    $entries = @{}
    foreach ($rule in $rules) { $entries.Add($rule.Groups[1].Value,$rule.Groups[2].Value.Trim()) }
    if ($entries.Count -eq 1 -and $entries.ExactVersion) { return "ExactVersion=$($entries.ExactVersion)" }
    if ($entries.Count -eq 2 -and $entries.GreaterThanEqualToVersion -and $entries.LessThanEqualToVersion) {
        return "GreaterThanEqualToVersion=$($entries.GreaterThanEqualToVersion)" + [Environment]::NewLine +
            "LessThanEqualToVersion=$($entries.LessThanEqualToVersion)"
    }
    throw 'Each package needs an exact game version or both inclusive bounds in _info.ini.'
}

$bundleRules = @('[GameVersions]')
$hashes = @{}
$versions = foreach ($component in $components) {
    $component.Path = (Resolve-Path -LiteralPath $component.Path).Path
    $manifest = Join-Path $component.Path 'keel.ini'
    $betaFile = "$($component.Name).Beta.dll"
    if ((Test-Path -LiteralPath $manifest) -or (Test-Path -LiteralPath (Join-Path $component.Path $betaFile))) {
        $lines = @(Get-Content -LiteralPath $manifest | Where-Object { $_.Trim() -and $_ -notmatch '^\s*[#;]' })
        if ($lines.Count -ne 3 -or $lines[0].Trim() -ne '[GameVersions]') { throw "Unexpected rules in $manifest" }
        foreach ($branch in 'main','beta') {
            $file = if ($branch -eq 'main') { "$($component.Name).dll" } else { $betaFile }
            $pattern = '^\s*' + [regex]::Escape($file) + '\s*=\s*sha256:([0-9a-f]{64})\s*$'
            $line = $lines | Where-Object { $_ -match $pattern }
            if (!$line -or $line -notmatch $pattern) { throw "Missing hash rule for $file in $manifest" }
            $hash = $Matches[1]
            if ($hashes[$branch] -and $hashes[$branch] -ne $hash) { throw "Packages use different $branch game files." }
            $hashes[$branch] = $hash
            $bundleRules += "$file = sha256:$hash"
        }
        $component.Files += $betaFile
    }
    foreach ($file in $component.Files) {
        if (!(Test-Path -LiteralPath (Join-Path $component.Path $file) -PathType Leaf)) {
            throw "$($component.Name) package is missing $file."
        }
    }
    Get-GameCompatibility ([IO.File]::ReadAllText((Join-Path $component.Path '_info.ini')))
}
if ($bundleRules.Count -eq 3) { throw 'Use two dual-build packages or two single-build packages.' }
if ($hashes.Count -and $hashes.main -eq $hashes.beta) { throw 'The two game builds have the same hash.' }
if ($versions[0] -ne $versions[1]) { throw "Component packages target different game versions: $($versions -join ', ')." }

$metadata = [IO.File]::ReadAllText((Join-Path $listing '_info.ini'))
$metadata = $metadata -replace '(?m)^ExactVersion[ \t]*=[^\r\n]+', $versions[0]
if ($hashes.Count) {
    $metadata = $metadata -replace '(?im)^(Description=[^\r\n]*)', '$1\n\nThis dual-build package requires Keel for game build selection.'
}
if (($Publish -or $Preview) -and $metadata -notmatch '(?m)^Url=https://steamcommunity\.com/sharedfiles/filedetails/\?id=\d+\s*$') {
    throw 'Create the Crimean Tom Workshop item first and record its URL in the bundle metadata.'
}

$bundle = Join-Path $repo "artifacts/workshop/$([guid]::NewGuid().ToString('N'))/CrimeanTom"
New-Item -ItemType Directory -Path $bundle -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $bundle '_info.ini'), $metadata)
if ($hashes.Count) { [IO.File]::WriteAllLines((Join-Path $bundle 'keel.ini'), [string[]]$bundleRules) }
Copy-Item -LiteralPath (Join-Path $listing 'thumbnail.jpg') -Destination $bundle
foreach ($component in $components) {
    foreach ($file in $component.Files) {
        Copy-Item -LiteralPath (Join-Path $component.Path $file) -Destination $bundle
    }
    foreach ($file in $component.OptionalFiles) {
        $source = Join-Path $component.Path $file
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination $bundle
        }
    }
    foreach ($folder in $component.ContentFolders) {
        $source = Join-Path $component.Path $folder
        if (Test-Path -LiteralPath $source -PathType Container) {
            Copy-Item -LiteralPath $source -Destination $bundle -Recurse
        }
    }
}
Write-Output $bundle
if (!$Publish -and !$Preview) { return }

$targets = @($components | Where-Object { $Update -eq 'Both' -or $_.Name -eq $Update })
$targets += @{ Name = 'Crimean Tom'; Path = $bundle }
foreach ($target in $targets) {
    $arguments = @('workshop-update', '--mod-dir', $target.Path, '--json')
    if ($target.Previews) { $arguments += @('--preview-dir', $target.Previews) }
    if ($ChangeLog) { $arguments += @('--changelog', $ChangeLog) }
    $target.Arguments = $arguments
    & $cli @arguments
    if ($LASTEXITCODE -ne 0) { throw "Workshop preview failed for $($target.Name)." }
}
if (!$Publish) { return }
foreach ($target in $targets) {
    $arguments = $target.Arguments
    & $cli @arguments --confirm
    if ($LASTEXITCODE -ne 0) { throw "Workshop update failed for $($target.Name). Check workshop-status before retrying." }
}
