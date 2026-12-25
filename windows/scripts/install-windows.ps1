# Installs the newest Clearlock for Windows for the current user and starts it. Run it again to update.
#
#   irm https://raw.githubusercontent.com/farhan2077/clearlock/main/windows/scripts/install-windows.ps1 | iex
#
# It needs no administrator rights, and only installs an app signed with Clearlock's own key.
# People run it straight from main, so a pushed change is live at once. Never move or rename it.
# For testing: CLEARLOCK_FILE (a downloaded .exe to install instead) and CLEARLOCK_NO_OPEN.

# Everything runs from here, so a download cut off halfway does nothing.
function Install-Clearlock {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $repo = 'farhan2077/clearlock'
    $signer = '677B842D9B816764BFEA15FF41754EB1B090DF3A83D090FBF98C8E74B469415E'
    $folder = Join-Path $env:LOCALAPPDATA 'Programs\Clearlock'
    $app = Join-Path $folder 'Clearlock.exe'

    if ([Environment]::OSVersion.Platform -ne 'Win32NT' -or [Environment]::OSVersion.Version.Build -lt 19041) {
        throw 'it needs Windows 10 version 2004 or later.'
    }
    if (Get-Process -Name Clearlock -ErrorAction SilentlyContinue) {
        throw 'it is running. Quit it from its taskbar icon, then run this again.'
    }

    $temp = Join-Path ([IO.Path]::GetTempPath()) ('clearlock-' + [Guid]::NewGuid())
    New-Item -ItemType Directory $temp | Out-Null
    try {
        $file = Join-Path $temp 'Clearlock.exe'
        if ($env:CLEARLOCK_FILE) {
            Copy-Item -LiteralPath $env:CLEARLOCK_FILE $file
        } else {
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
            $arch = if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') { 'arm64' } else { 'x64' }
            # GitHub's "latest" release is always the Mac app's, so look for the newest Windows one.
            $newest = Invoke-RestMethod "https://api.github.com/repos/$repo/releases?per_page=100" -UseBasicParsing |
                ForEach-Object { $_ } |
                Where-Object { -not $_.draft -and $_.tag_name -match '^windows-v\d+\.\d+\.\d+$' } |
                Sort-Object { [version]($_.tag_name -replace '^windows-v') } | Select-Object -Last 1
            if (-not $newest) { throw 'no Windows release was found.' }
            $version = $newest.tag_name -replace '^windows-v'
            $asset = $newest.assets | Where-Object name -eq "Clearlock-$version-$arch.exe"
            if (-not $asset) { throw "release $version has no download for this kind of PC ($arch)." }
            Write-Host "Downloading Clearlock $version..."
            Invoke-WebRequest $asset.browser_download_url -OutFile $file -UseBasicParsing
        }

        # The key is Clearlock's own, so Windows reports it as unknown rather than valid. What counts
        # is that the file is unchanged since signing, and signed with exactly this key.
        $signature = Get-AuthenticodeSignature -LiteralPath $file
        $fingerprint = if ($signature.SignerCertificate) {
            $sha = [Security.Cryptography.SHA256]::Create()
            -join ($sha.ComputeHash($signature.SignerCertificate.RawData) | ForEach-Object { $_.ToString('X2') })
        }
        if ($fingerprint -ne $signer -or $signature.Status -notin 'Valid', 'UnknownError', 'NotTrusted') {
            throw "the download isn't signed by Clearlock's developer."
        }

        New-Item -ItemType Directory -Force $folder | Out-Null
        Copy-Item -LiteralPath $file $app -Force
        $version = (Get-Item -LiteralPath $app).VersionInfo.ProductVersion -replace '\+.*'

        # The Start menu shortcut, and the entry in Settings > Apps > Installed apps.
        $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Clearlock.lnk'))
        $shortcut.TargetPath = $app
        $shortcut.Save()
        $uninstaller = Join-Path $folder 'uninstall.ps1'
        Set-Content -LiteralPath $uninstaller -Encoding UTF8 -Value @'
# Removes Clearlock from this user account.
if (Get-Process -Name Clearlock -ErrorAction SilentlyContinue) {
    Add-Type -AssemblyName System.Windows.Forms
    [Windows.Forms.MessageBox]::Show('Quit Clearlock from its taskbar icon first, then uninstall it again.', 'Clearlock') | Out-Null
    exit 1
}
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Clearlock.lnk') -ErrorAction SilentlyContinue
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Clearlock' -ErrorAction SilentlyContinue
Set-Location $env:TEMP
Remove-Item -Recurse -Force $PSScriptRoot
'@
        $entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Clearlock'
        New-Item -Force $entry | Out-Null
        $values = @{
            DisplayName = 'Clearlock'; DisplayVersion = $version; Publisher = 'Farhan Bin Amin'; DisplayIcon = $app
            InstallLocation = $folder; URLInfoAbout = "https://github.com/$repo"
            UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$uninstaller`""
        }
        foreach ($name in $values.Keys) { Set-ItemProperty $entry $name $values[$name] }
        foreach ($name in 'NoModify', 'NoRepair') { Set-ItemProperty $entry $name 1 -Type DWord }
        Set-ItemProperty $entry EstimatedSize ([int]((Get-Item -LiteralPath $app).Length / 1KB)) -Type DWord

        Write-Host "Installed Clearlock $version."
        if (-not $env:CLEARLOCK_NO_OPEN) {
            Start-Process $app
            Write-Host 'It is running: look for the lock in the taskbar, maybe under the ^ arrow. Ctrl+Shift+L locks.'
        }
    } finally {
        Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
    }
}

try { Install-Clearlock } catch { Write-Host "Clearlock wasn't installed: $($_.Exception.Message)" -ForegroundColor Red }
