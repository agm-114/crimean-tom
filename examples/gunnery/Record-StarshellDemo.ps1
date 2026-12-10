#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('demo','midnight')][string]$Clip = 'midnight',
    [string]$InputVideo,
    [ValidateRange(0,86400)][double]$StartSeconds = 0,
    [string]$Ffmpeg = 'ffmpeg',
    [string]$OutputDirectory = $PSScriptRoot
)
$ErrorActionPreference = 'Stop'
$encoder = (Get-Command $Ffmpeg -CommandType Application -ErrorAction Stop).Source
$fps = if ($Clip -eq 'demo') { 18 } else { 24 }
$duration = if ($Clip -eq 'demo') { '32' } else { '13.25' }
if ($InputVideo) {
    $seek = $StartSeconds.ToString([Globalization.CultureInfo]::InvariantCulture)
    $source = @('-ss', $seek, '-i', (Resolve-Path -LiteralPath $InputVideo).Path)
} else {
    $game = @(Get-Process 'Sea Power' -ErrorAction SilentlyContinue | Where-Object MainWindowTitle)
    if ($game.Count -ne 1) { throw 'Open the local starshell scenario in Sea Power or pass -InputVideo.' }
    if ($StartSeconds -ne 0) { throw 'StartSeconds applies to an input recording.' }
    $source = @('-f', 'gdigrab', '-framerate', $fps, '-draw_mouse', '0', '-i', "title=$($game[0].MainWindowTitle)")
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$file = Join-Path $OutputDirectory "starshell-$Clip.mp4"
if (Test-Path -LiteralPath $file) { throw "Clip already exists. Choose a different output directory: $file" }
$temp = Join-Path $OutputDirectory ("starshell-" + [guid]::NewGuid() + '.mp4')
try {
    & $encoder -hide_banner -loglevel error -nostdin @source -t $duration -an -vf "fps=$fps,scale=trunc(iw/2)*2:trunc(ih/2)*2" -c:v libx264 -pix_fmt yuv420p -movflags +faststart $temp
    if ($LASTEXITCODE) { throw "FFmpeg exited with code $LASTEXITCODE." }
    Move-Item -LiteralPath $temp -Destination $file
    Get-Item -LiteralPath $file
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
