# Builds Vintage Towns and installs it into the game's Mods folder for testing.
#
#   .\deploy.ps1                      # Debug build into the default Mods folder
#   .\deploy.ps1 -Configuration Release
#   .\deploy.ps1 -ModsFolder D:\Some\Other\Mods
#
# The mod is installed as the folder <Mods>\vintagetowns. Only that folder is replaced;
# nothing else in the Mods folder is touched. Close the game first: it locks the DLL.

param(
    [string]$Configuration = "Debug",
    [string]$ModsFolder = $(if ($env:VINTAGE_STORY_MODS) { $env:VINTAGE_STORY_MODS } else { Join-Path $env:APPDATA "VintagestoryData\Mods" })
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$project = Join-Path $root "VintageTowns"
$buildOut = Join-Path $project "bin\$Configuration\Mods\mod"
$target = Join-Path $ModsFolder "vintagetowns"

# Terminals opened before VINTAGE_STORY was set don't see it yet; read the saved user setting.
if (-not $env:VINTAGE_STORY) {
    $env:VINTAGE_STORY = [Environment]::GetEnvironmentVariable("VINTAGE_STORY", "User")
}
if (-not $env:VINTAGE_STORY -or -not (Test-Path (Join-Path $env:VINTAGE_STORY "VintagestoryAPI.dll"))) {
    throw "Set the VINTAGE_STORY environment variable to your game folder (e.g. A:\Vintagestory)."
}

Write-Host "Building ($Configuration) against $env:VINTAGE_STORY..."
dotnet build (Join-Path $project "VintageTowns.csproj") -c $Configuration -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

if (-not (Test-Path $ModsFolder)) { throw "Mods folder not found: $ModsFolder" }

# Replace only our own folder.
if (Test-Path $target) { Remove-Item -Recurse -Force $target }
New-Item -ItemType Directory -Path $target | Out-Null

Copy-Item (Join-Path $buildOut "VintageTowns.dll") $target
if (Test-Path (Join-Path $buildOut "VintageTowns.pdb")) { Copy-Item (Join-Path $buildOut "VintageTowns.pdb") $target }
Copy-Item (Join-Path $project "modinfo.json") $target
if (Test-Path (Join-Path $project "modicon.png")) { Copy-Item (Join-Path $project "modicon.png") $target }
Copy-Item (Join-Path $project "assets") (Join-Path $target "assets") -Recurse

$files = (Get-ChildItem $target -Recurse -File).Count
Write-Host "Installed Vintage Towns into $target ($files files)."
