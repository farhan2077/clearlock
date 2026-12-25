# Runs the unit tests. They also run on a Mac: cd windows/Clearlock.Tests && dotnet run
Push-Location (Join-Path (Split-Path $PSScriptRoot) 'Clearlock.Tests')
try { dotnet run; exit $LASTEXITCODE } finally { Pop-Location }
