# Builds Clearlock Dev (Debug), or Clearlock itself with -Release. Run on Windows.
#   windows\scripts\build.ps1 [-Run]       Clearlock Dev, for trying every change
#   windows\scripts\build.ps1 -Release     the native app; needs Visual Studio's C++ build tools
param([switch]$Release, [switch]$Run)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'Clearlock\Clearlock.csproj'
$arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }

if ($Release) {
    if ($Run) { throw 'Only Clearlock Dev is launched from here.' }
    $out = Join-Path $root "build\Release-$arch"
    dotnet publish $project -c Release -r "win-$arch" -o $out
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    Write-Host "Built $out\Clearlock.exe"
    exit
}

$out = Join-Path $root 'build\Debug'
$exe = Join-Path $out 'Clearlock Dev.exe'
# Only ever quits Clearlock Dev, never the installed Clearlock.
if (Get-Process 'Clearlock Dev' -ErrorAction SilentlyContinue) {
    & $exe --debug quit | Write-Host
    Start-Sleep -Milliseconds 500
}
dotnet build $project -c Debug -o $out
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Write-Host "Built $exe"
if ($Run) { Start-Process $exe }
