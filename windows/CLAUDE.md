# Clearlock for Windows

**Status: a first lock prototype, released as the 0.1.0 preview. It builds and runs on the owner's PC; the owner has unlocked a real lock with their Windows Hello PIN, from the Mac's shared keyboard.** This file records the decisions made with the owner so far; "Prototype" below lists what exists. The shared rules in the repo's root `CLAUDE.md` apply here too (name, license, README, releases and pushing, signing keys).

The decisions below were made with the owner and are final. Don't reverse or "improve" one without asking first.

## Commands

On Windows (needs the .NET 10 SDK; `-Release` also needs Visual Studio's C++ build tools):

```powershell
windows\scripts\build.ps1 -Run         # Clearlock Dev: try every change here
windows\scripts\build.ps1 -Release     # the native app, not launched
windows\scripts\test.ps1               # unit tests
windows\scripts\debug-lock.ps1 status  # control the running Clearlock Dev: lock, unlock, preview, snapshot, agent-type, …
```

On the Mac (`brew install dotnet@10`), the tests run and the Windows code is compile-checked, but the app itself can't be built or run:

```bash
cd windows/Clearlock.Tests && dotnet run
cd windows/Clearlock && dotnet build
```

The owner's test PC is Windows 11 on Intel/AMD and has a Microsoft account and signs in with a Windows Hello PIN.

## Prototype

- **`Clearlock.Core`:** decisions only, no Windows calls, all unit-tested in `Clearlock.Tests` (`InputShield`, `PillState`, `PillPlacement`, `PillMetrics`, `LockPolicy`, `PasswordBuffer`, `AppVariant`).
- **`Clearlock`:** the always-running part, straight on Windows' own APIs (Microsoft's CsWin32 generates the declarations). WinUI 3 comes in with Settings, onboarding and Diagnostics, loaded only while one is open, as SwiftUI is on the Mac.
- **The pill never has keyboard focus, unlike the Mac's.** The input hook takes the owner's typing and clicks and hands them to it, so the agents' app stays in front. `KeyTranslator` turns the keys into characters.
- **The input hooks have a thread of their own** that does nothing else, since Windows silently drops a hook that answers too slowly. No hooks, no lock.
- **Keys held when the lock starts are released for the apps** (`InputShield`). Otherwise the shortcut's own Ctrl and Shift stay stuck down for the agents.
- **Two tests in Clearlock Dev's tray menu** (Debug builds only, each a lock that ends on Enter): **Typing Test** shows a harmless phrase as it arrives (`debug-lock.ps1 typing-result`), and **Password Test** checks the real password in several ways and keeps only which ones Windows accepted (`password-result`), never the password.
- **Windows Hello** (`Hello.cs`): a click on the pill's fingerprint opens Windows' own Hello window, since apps can't check a PIN themselves.
  - While it's open, the owner's typing and clicks reach that window only, and only the keys a PIN or password needs (`InputShield.TypesInHello`): never Ctrl, Alt, the Windows key or function keys. It has to be the real one, from `System32\CredentialUIBroker.exe`.
  - Opening it closes the pill's password field, so a PIN typed on a shared keyboard goes to it. Afterwards the agents' app gets the keyboard back.
  - It calls Windows' interfaces directly. .NET's `UserConsentVerifierInterop` opens the window but loses the answer in an app built for Native AOT.
- **Clearlock Dev's lock ends by itself after 3 minutes** (`DebugPipe.Failsafe`), so a bug can't keep the owner out. Debug builds only.
- **Not built yet:** saved settings, Clearlock Dev's hammer on the tray icon, and everything outside the lock.
- **Windows gets locked for real** (`LockWorkStation`) in three cases, as decided under "Locking":
  - **A window the hook can't block comes to the front** (`FrontWindow`, `LockPolicy.OnFront`): any program with more rights than Clearlock, like Task Manager as administrator, or one whose rights Windows won't tell. If one is already in front when the lock starts, Clearlock first gives the keyboard to the next normal window, and locks Windows only if that doesn't work.
  - **An administrator prompt (UAC) opens** (`App.CheckPrompt`, `LockPolicy.LocksForPrompt`; the owner's decision). Windows announces every switch to its protected screen (`EVENT_SYSTEM_DESKTOPSWITCH`), and `consent.exe` running then means it's a prompt, so there's no polling. Clearlock asks again every half second until Windows says it's locked. Tried in a real lock: Windows locked 1.2 s after the prompt opened, and the prompt was gone. Ctrl+Alt+Del uses the same screen without a prompt and doesn't lock Windows.
  - **Clearlock dies while locked** (`Watcher`): a second copy of the program, started with each lock and asleep until it ends. No watcher, no lock.
  - Signing in to Windows then ends Clearlock's lock too. It proves it's the owner, and an administrator window still in front would otherwise lock Windows again, over and over.
- **Known gaps:** the first click on an administrator window that's visible behind the lock still reaches it before Windows locks. An administrator prompt can be answered in the second before Windows locks. Released versions up to 0.1.0 don't react to prompts at all: the README lists that gap, so take it out with the next Windows release.
- **To check:** locking Windows for administrator windows and crashes in a real lock (only tried without locking so far), signing in to Windows ending Clearlock's lock, the native Release build in a real lock, touchscreens and touchpad gestures (the hooks may not see them), idle CPU of the Release build.

## Goal

**Full feature parity with the Mac app** (`macos/CLAUDE.md` is the spec). Every Mac feature, default and rule gets a Windows equivalent. Where Windows makes exact parity impossible, say so and propose the closest match; never drop a feature silently. When the Mac app changes, check whether this app needs the same change.

## Platform and stack

- **Windows 10 and 11.** Mica exists only on 11, so the pill uses Acrylic (available on both). `SupportedOSPlatformVersion` stays at 10.0.19041, so GitHub's build refuses calls Windows 10 doesn't have; the Mac's compile check has missed one.
- **C# with WinUI 3**, Microsoft packages only (Windows App SDK, .NET). No third-party code, same as the Mac.
- **Tests:** MSTest (Microsoft's), with decisions pulled into pure functions and tested, like the Mac's.
- **Idle budget is the same: 0% CPU, no wakeups.** .NET can wake up on its own (tiered compilation, GC), so measure the Release build instead of assuming, and tune it.
- **Clearlock Dev** exists here too: Debug builds are a separate app with their own settings, startup entry, no updates, never two locks at once, and the same default shortcut as the release.

## Built the way PowerToys is, so Defender has nothing to flag

The owner doesn't want Microsoft Defender to flag Clearlock as malware.
- Input blocking only through the documented low-level hooks (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`) in Clearlock's own process. Input with the "injected" flag is an agent's and passes, except on a clicked pill (see "Locking"); the rest is physical.
- **Never:** DLL injection, drivers, packers or obfuscation, compressed single-file bundles, Windows policy-registry changes (e.g. `DisableTaskMgr`), RunOnce entries, installing certificates, killing other processes, admin rights for normal use.
- Full version info (product, company, description) in every executable; a normal installer with an uninstall entry; start at login only through the standard per-user mechanism; a visible tray icon; nothing hidden.
- Every Windows build gets a Defender scan in CI, and each release is submitted to Microsoft's file-submission portal before it's published.

## Signing

- **Every build is signed with Clearlock's own self-signed key** (in the root `.signing/`, backed up, never committed). The Windows updater trusts only that key, just as the Mac updater trusts only its certificate.
- **On top of it, a trusted signature from SignPath Foundation** (free for open source; the repo is GPLv3) so Defender and SmartScreen don't treat Clearlock as unknown. SignPath's certificate is shared by every project it signs, so it can't prove an update is Clearlock's; that's why the own key stays. The owner submits the SignPath application.

## Locking

- **Default shortcut: Ctrl+Shift+L** (Win+L belongs to Windows), changeable, with the same ↺ reset.
- Keep Awake always on, display included (`SetThreadExecutionState`).
- Physical keystrokes go to the pill or are ignored, exactly as on the Mac (the password field opens only on a double-click on the pill, also without Windows Hello, and closes after 15 s unused; typing never opens it); agents' input passes to their app, which stays in front.
- **Click, then type** (the owner's decision): double-clicking the pill, by any mouse, opens the field and sends **all** typing to it, agents' too, for as long as the field is open: until unlocking, Escape on an empty field, or 15 s unused (`PillState.TakesAllTyping`). That includes a wait after wrong attempts, so a password never lands in an app. The field's line turns the lock color meanwhile.
  - Why: the owner controls this PC from a Mac through Deskflow. Windows marks shared input as injected, exactly like an agent's, so the pill ignored it.
  - A click by an agent where the pill is goes to the pill too, not to the app behind it.
  - **Known gap, accepted:** anyone at the computer sharing its keyboard can still control the locked PC, so that computer has to be locked too. Blocking all injected input would stop agents.
- **Ctrl+Alt+Del can't be blocked by any app.** Instead: while locked, if a window Clearlock can't block comes to the front (for example Task Manager running as administrator), Clearlock locks Windows for real (`LockWorkStation`). A small watcher, started at lock and gone at unlock, does the same if Clearlock dies while locked. Sign out and power can lose work but can't get anyone in, like the power button on a Mac.
- **Unlocking:** Windows Hello (fingerprint, face or PIN) and the Windows account password. Hello is a system window, not part of the pill; **a single click on the pill's fingerprint opens it** (the owner's decision, after unlocking a real lock that way), never by itself on every lock. It always appears above the overlay.
- Everything else matches the Mac: waits after wrong attempts, failed attempts reported, can't quit while locked, locking paused during the welcome guide, the pill's sizes, positions, dimming and no-movement rules.

## Tray, Settings, onboarding

- Tray icon with the Mac's menu bar states and menu. New tray icons start hidden under the taskbar's ^ arrow and apps can't pin themselves.
- Settings: the Mac's two tabs and sections. Advanced › Agents shows only the "agents always keep working" note (there's no Accessibility permission on Windows).
- Lid closed: Windows' lid action has separate plugged-in and battery values, so "Only when connected to power" changes only the plugged-in one. Restored after a crash.
- **Onboarding: two pages,** same structure and buttons as the Mac (Continue; Back, page dots, Done).
  1. Welcome: the three features (stays awake, locks with Ctrl+Shift+L with Windows Hello or password, agents keep working).
  2. Make sure you can unlock: a Windows Hello status row with Set Up…, which opens Windows' Sign-in options (Clearlock changes nothing itself), plus how to drag the tray icon out of ^. This is a deliberate Windows-only exception to the Mac's "no Touch ID step", because PIN-only users may not know their account password.

## Releases and updates

- **`windows/scripts/release.sh <version>`** runs on the Mac. It takes the native app GitHub built for the current commit (x64 and ARM64), signs it with the key in `.signing/` and checks it. `--publish --notes <file>` tags and publishes it, `--preview` as a pre-release; that needs the owner's go-ahead for that version, like on the Mac. The version is set in `windows/Directory.Build.props`.
- **The app is one `.exe`,** published as it is: `Clearlock-<version>-x64.exe` and `-arm64.exe`. No `.zip`.
- **`windows/scripts/install-windows.ps1`,** run with the `irm … | iex` line in the README, installs the newest `windows-v*` release for the current user: `%LOCALAPPDATA%\Programs\Clearlock`, a Start menu shortcut and an entry in Installed apps. No administrator rights. It installs only a file signed with Clearlock's own key (its SHA-256 is written into the script) and unchanged since. Running it again updates; there's no in-app updater yet.
  - People run it straight from `main`, so a pushed change is live at once. Never move or rename it.
  - Test it with `CLEARLOCK_FILE=<exe>` and `CLEARLOCK_NO_OPEN=1`: a fresh install, a second run, a file changed after signing, an unsigned one, and while Clearlock runs.
- **CI** (`.github/workflows/windows-tests.yml`) tests, builds and scans with Defender on x64 and ARM64, and keeps the native app and a native Clearlock Dev, to try before a release.

- Tags `windows-v<version>`, always `--latest=false`, never a `.zip` with "clearlock" in its name (see the root `CLAUDE.md`: installed Mac copies read the latest release).
- The updater finds the newest `windows-v*` release, checks the self-signed signature, installs without the internet mark (so SmartScreen only ever warns on the first install), and never installs while locked.
