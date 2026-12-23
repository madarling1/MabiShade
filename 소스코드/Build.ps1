param([Parameter(Mandatory=$true)][string]$ReShadeInclude)
$ErrorActionPreference="Stop"
$include=(Resolve-Path -LiteralPath $ReShadeInclude).Path
$root=$PSScriptRoot
& "$root\addon\Build.ps1" -ReShadeInclude $include
& "$root\tray\Build.ps1"
& "$root\setup\Build.ps1"
Copy-Item -LiteralPath "$root\setup\MabiShadeSetup.exe" -Destination "$root\MabiShadeSetup-1.5.8.exe" -Force
