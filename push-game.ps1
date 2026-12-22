# Copies a game's project into this repository, commits it and pushes it.
#   powershell -ExecutionPolicy Bypass -File push-game.ps1 Slamway "What changed"
# Only the folders listed are ever copied, so builds, music folders and caches stay on this computer.
param([Parameter(Mandatory)][string]$Game, [Parameter(Mandatory)][string]$Message, [switch]$NoPush)
$games = @{
    Slamway = @{ From = Join-Path $PSScriptRoot '..\Slamway'; Folders = 'Assets', 'Packages', 'ProjectSettings', 'Tools'; Files = 'README.md' }
}
$entry = $games[$Game]
if (-not $entry) { Write-Host "Unknown game: $Game. Add it to the list in push-game.ps1."; exit 1 }
$to = Join-Path $PSScriptRoot $Game
foreach ($folder in $entry.Folders) {
    robocopy (Join-Path $entry.From $folder) (Join-Path $to $folder) /MIR /XD __pycache__ Generated Previews Scenes /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Write-Host "Copying $folder failed."; exit 1 }
}
foreach ($file in $entry.Files) { Copy-Item (Join-Path $entry.From $file) $to -Force }
Set-Location $PSScriptRoot
git add -A
git diff --cached --quiet
if ($LASTEXITCODE -eq 0) { Write-Host 'Nothing has changed.' } else { git commit -q -m "${Game}: $Message"; if ($LASTEXITCODE) { exit 1 } }
if (-not $NoPush) { git push -u origin main; exit $LASTEXITCODE }
exit 0
