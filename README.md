<p align="center">
  <img src="icons/clearlock.svg" width="128" height="128" alt="Clearlock icon">
</p>

<h1 align="center">Clearlock</h1>

<p align="center">
  Lock your Mac without stopping your work.<br>
  Keeps it awake and locks out everyone but you, while AI agents, builds and downloads keep running.
</p>

<p align="center">
  <a href="https://github.com/farhan2077/clearlock/releases/latest"><img src="https://img.shields.io/github/v/release/farhan2077/clearlock?label=release&amp;color=2F6FEB&amp;labelColor=0E1A33&amp;logo=github&amp;logoColor=white" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-2F6FEB?labelColor=0E1A33&amp;logo=apple&amp;logoColor=white" alt="macOS 26 or later">
  <img src="https://img.shields.io/badge/app%20size-1.2MB-2F6FEB?labelColor=0E1A33&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0ibm9uZSIgc3Ryb2tlPSJ3aGl0ZSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCI%2BPHBhdGggZD0iTTEyIDN2MTJNNi41IDEwIDEyIDE1LjUgMTcuNSAxME00IDIwaDE2Ii8%2BPC9zdmc%2B" alt="App size 1.2 MB">
</p>

<p align="center">
  <a href="https://github.com/farhan2077/clearlock/releases/latest"><img src="https://img.shields.io/badge/Download%20for%20macOS-EEF773?style=for-the-badge&amp;logo=apple&amp;logoColor=0E1A33" alt="Download Clearlock for macOS"></a>
  <a href="https://github.com/farhan2077/clearlock/releases?q=windows-v"><img src="https://img.shields.io/badge/Windows%20preview-2F6FEB?style=for-the-badge" alt="Download the Clearlock preview for Windows"></a>
</p>

Like a glass case: everything stays visible, but nothing can be touched.

There's also an early [preview for Windows](#windows-preview).

## Features

- **Lock in one keystroke.** Press ⇧⌘L, or choose Lock Now from the menu bar. You can change the shortcut.
- **Unlock with Touch ID or your password.** A small glass pill shows the fingerprint; double-click it to type your login password instead. Typing alone does nothing, and the password field closes again if left unused. If a system prompt opens while locked, unlock as usual, then answer it.
- **Your agents keep working.** Only your keyboard, mouse and trackpad are blocked, media keys and gestures included. Apps, scripts and AI agents carry on as normal.
- **Stays awake.** Your Mac and its display don't go to sleep while Clearlock is running. It can open at login.
- **Nobody gets around it.** App switching, Force Quit and Log Out are disabled while locked, and repeated wrong guesses have to wait. You're told about every failed attempt after you unlock.
- **Make it yours.** Choose where the unlock pill sits and how big it is, how much the screen dims, and the color of the menu bar lock.
- **Keeps running with the lid closed** while locked (optional), only when plugged in if you like. Turning it on needs an administrator password once.
- **Light on your Mac.** No CPU use while idle. A built-in Diagnostics window shows exactly what it costs.
- **Easy to update.** A dot on the menu bar icon tells you there's a new version. Choose **Update to…** from the menu to see what's new, and with a click Clearlock downloads the new version, checks its signature and installs it.

## Install

1. Download the `.dmg` from the [latest release](https://github.com/farhan2077/clearlock/releases/latest), open it and drag **Clearlock** to Applications.
2. Open it. macOS will warn that it can't check the app, because Clearlock isn't notarized. Go to **System Settings › Privacy & Security** and click **Open Anyway**. You only need to do this once.
3. Allow **Accessibility** when asked. Clearlock needs it to lock: it's how your keyboard and mouse are blocked while agents get through.

Or paste this into Terminal. It does steps 1 and 2 for you, with no warning; you only allow Accessibility.

```bash
curl -fsSL https://raw.githubusercontent.com/farhan2077/clearlock/main/macos/scripts/install-macos.sh | bash
```

Requires macOS 26 or later.

## Windows preview

An early version with only the lock itself. Press **Ctrl+Shift+L** to lock, or use the lock in the taskbar. To unlock, click the fingerprint for Windows Hello (fingerprint, face or PIN), or double-click the pill to type your Windows password. Your agents keep working, and the PC stays awake while Clearlock runs.

Paste this into PowerShell to install it. It doesn't need administrator rights. Run it again to update.

```powershell
irm https://raw.githubusercontent.com/farhan2077/clearlock/main/windows/scripts/install-windows.ps1 | iex
```

Or download the `.exe` from the [Windows releases](https://github.com/farhan2077/clearlock/releases?q=windows-v). Windows may warn about it, because it's signed with Clearlock's own key.

**Don't rely on it to protect a PC yet:**

- If an administrator prompt ("Do you want to allow this app to make changes?") opens while it's locked, Clearlock shows Windows' own lock screen instead, but someone at the PC could still answer the prompt in the second before that.
- If a program running as administrator comes to the front, Clearlock shows Windows' own lock screen instead, but the first click on it can still get through.
- A keyboard and mouse shared from another computer count as an agent, so they aren't blocked.
- There are no settings, and it doesn't start with Windows or update itself.

Requires Windows 10 (version 2004) or later. So far it's only been tried on Windows 11.

## Uninstall

**Mac:** Quit Clearlock and move it to the Trash. If you turned on "Keep running with the lid closed", also run:

```bash
sudo rm /etc/sudoers.d/clearlock
```

To forget your settings too:

```bash
defaults delete com.farhan2077.clearlock; rm -r ~/.config/clearlock
```

**Windows:** Quit Clearlock, then uninstall it in **Settings › Apps › Installed apps**.

### Remove everything (for testing only)

These scripts remove Clearlock with all its settings and permissions, as if it had never been installed. They ask before they start, and there's no undo.

```bash
curl -fsSL https://raw.githubusercontent.com/farhan2077/clearlock/main/macos/scripts/remove-everything-macos.sh | bash
```

On Windows, in PowerShell:

```powershell
irm https://raw.githubusercontent.com/farhan2077/clearlock/main/windows/scripts/remove-everything-windows.ps1 | iex
```

## Building from source

```bash
macos/scripts/build.sh --run    # build and launch
macos/scripts/test.sh           # run the tests
```

Project rules and technical details are in [CLAUDE.md](CLAUDE.md).

---

<p align="center">
  Built by <a href="https://farhanbinamin.com">Farhan Bin Amin</a> · <a href="https://github.com/farhan2077/clearlock">github.com/farhan2077/clearlock</a>
</p>
