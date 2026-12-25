# FOR TESTING ONLY. Removes Clearlock from this user account with everything it saved, as if it had
# never been installed. To just uninstall it, use Settings > Apps > Installed apps.
#
#   irm https://raw.githubusercontent.com/farhan2077/clearlock/main/windows/scripts/remove-everything-windows.ps1 | iex
#
# It leaves Clearlock Dev alone. CLEARLOCK_YES skips the question.
function Remove-Clearlock {
    $ErrorActionPreference = 'Stop'
    $folder = Join-Path $env:LOCALAPPDATA 'Programs\Clearlock'
    # This version saves no settings yet. When it does, their place belongs in this list.
    $places = @(
        $folder
        (Join-Path ([Environment]::GetFolderPath('Programs')) 'Clearlock.lnk')
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Clearlock'
    )

    $lock = $null
    if ([Threading.Mutex]::TryOpenExisting('Local\com.farhan2077.clearlock.locked', [ref]$lock)) {
        $lock.Dispose()
        throw 'it is locked. Unlock it first.'
    }
    if (-not $env:CLEARLOCK_YES) {
        Write-Host 'This removes Clearlock and everything it saved. It is meant for testing.'
        if ((Read-Host 'Continue? (y/N)') -notin 'y', 'yes') { Write-Host 'Nothing was removed.'; return }
    }

    $running = @(Get-Process -Name Clearlock -ErrorAction SilentlyContinue)
    if ($running) {
        # Asks it to quit, like its own menu does.
        & "$env:SystemRoot\System32\taskkill.exe" /IM Clearlock.exe 2>&1 | Out-Null
        foreach ($process in $running) {
            if (-not $process.WaitForExit(5000)) { throw 'it is still running. Quit it from its taskbar icon, then run this again.' }
        }
    }
    foreach ($place in $places) {
        if (Test-Path -LiteralPath $place) {
            Remove-Item -LiteralPath $place -Recurse -Force
            Write-Host "Removed $place"
        }
    }
    Write-Host 'Clearlock is gone.'
}

try { Remove-Clearlock } catch { Write-Host "Clearlock wasn't removed: $($_.Exception.Message)" -ForegroundColor Red }
