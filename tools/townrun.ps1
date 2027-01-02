# Founds a town on a throwaway server and leaves it running with nobody there, keeping the world and the logs.
#
#   .\tools\townrun.ps1                       # 12 hours in testruns\town1 (about 15 game days)
#   .\tools\townrun.ps1 -Name town2 -Hours 2
#   .\tools\townrun.ps1 -Rebuild              # carry on an old town with the code as it is now
#
# Running it again on the same name carries the town on. The run is cut into segments: after each the server saves and
# restarts, leaving a log in logs\, a copy of the world in checkpoints\ and the town's own lines added to progress.txt.
# To end early, make an empty file testruns\<name>\data\stop; the world is saved within a minute.

param(
    [string]$Name = "town1",
    [double]$Hours = 12,
    [int]$SegmentMinutes = 120,
    [switch]$Rebuild,
    [int]$Port = 42999,
    [string]$Seed = "",     # a new town on this world seed, to replay one that failed (docs\FAILED-SEEDS.md)
    [switch]$Natural,
    [string]$Climate = "",  # a new world starting in: hot, warm, temperate, cool or icy
    [string]$Mode = "town"  # "load" runs the many-towns load test, which ends by itself
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root "testruns\$Name"
$data = Join-Path $run "data"
$mods = Join-Path $run "mod"
$target = Join-Path $mods "vintagetowns"
$logs = Join-Path $run "logs"
$checkpoints = Join-Path $run "checkpoints"

if (-not $env:VINTAGE_STORY) { $env:VINTAGE_STORY = [Environment]::GetEnvironmentVariable("VINTAGE_STORY", "User") }
if (-not $env:VINTAGE_STORY) { throw "Set the VINTAGE_STORY environment variable to your game folder." }
$server = Join-Path $env:VINTAGE_STORY "VintagestoryServer.exe"

foreach ($folder in $data, $logs, $checkpoints) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }

# The run keeps its own copy of the mod, so work on the code doesn't disturb it
if ($Rebuild -or -not (Test-Path $target)) {
    $project = Join-Path $root "VintageTowns"
    dotnet build (Join-Path $project "VintageTowns.csproj") -c Release -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }
    if (Test-Path $target) { Remove-Item -Recurse -Force $target }
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item (Join-Path $project "bin\Release\Mods\mod\VintageTowns.*") $target
    Copy-Item (Join-Path $project "modinfo.json") $target
    Copy-Item (Join-Path $project "assets") (Join-Path $target "assets") -Recurse
    Add-Content (Join-Path $run "builds.txt") "$(Get-Date -Format s)  $(git -C $root log -1 --format='%h %s')"
}

# A copied data folder still names the save it was copied from, in full: it must open its own
$config = Join-Path $data "serverconfig.json"
if (Test-Path $config) {
    $own = (Join-Path $data "Saves\default.vcdbs").Replace("\", "\\")
    $text = [IO.File]::ReadAllText($config)
    [IO.File]::WriteAllText($config, [regex]::Replace($text, '("SaveFileLocation"\s*:\s*")[^"]*(")', { param($m) $m.Groups[1].Value + $own + $m.Groups[2].Value }))
}

$stop = Join-Path $data "stop"
if (Test-Path $stop) { Remove-Item $stop }

$env:VINTAGETOWNS_DEVTEST = if ($Natural) { "" } else { $Mode }   # natural: the world founds its own towns
$parts = @()
if ($Seed) { $parts += "Seed: '$Seed'" }
if ($Climate) { $parts += "WorldConfiguration: { startingClimate: '$Climate' }" }
$world = if ($parts) { ", WorldConfig: { " + ($parts -join ", ") + " }" } else { "" }
$end = (Get-Date).AddHours($Hours)
while ((Get-Date) -lt $end -and -not (Test-Path $stop)) {
    $segment = "segment-{0:000}" -f (@(Get-ChildItem $logs -Filter "segment-*.log").Count + 1)
    $env:VINTAGETOWNS_DEVTEST_MINUTES = [Math]::Max(1, [Math]::Min($SegmentMinutes, [int][Math]::Round(($end - (Get-Date)).TotalMinutes)))
    Write-Host "$(Get-Date -Format T) $segment for $env:VINTAGETOWNS_DEVTEST_MINUTES minutes"

    & $server --dataPath $data --addModPath $mods "--withconfig={ PassTimeWhenEmpty: true, Ip: '127.0.0.1', Port: $Port, AdvertiseServer: false, Upnp: false$world }" |
        Out-File (Join-Path $run "console.txt") -Encoding utf8

    $log = Join-Path $logs "$segment.log"
    Copy-Item (Join-Path $data "Logs\server-main.log") $log
    Select-String -Path $log -Pattern "VintageTowns Soak\]|\[Error\]|\[Fatal\]" | ForEach-Object { $_.Line } |
        Add-Content (Join-Path $run "progress.txt") -Encoding utf8

    $day = Select-String -Path $log -Pattern "day (\d+)\.\d+, hour" | Select-Object -Last 1
    $label = if ($day) { "$segment-day$($day.Matches[0].Groups[1].Value)" } else { $segment }
    Get-ChildItem (Join-Path $data "Saves") -Filter "*.vcdbs" | ForEach-Object { Copy-Item $_.FullName (Join-Path $checkpoints "$label.vcdbs") }

    if (-not (Select-String -Path $log -Pattern "Soak\] Done after" -Quiet)) { throw "The server ended early; see $log" }
    if ($Mode -ne "town") { break }
}
Write-Host "$(Get-Date -Format T) finished"
