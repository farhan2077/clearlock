# Clearlock for macOS

The native macOS menu bar app in `macos/`. It keeps the Mac awake and locks out everyone but the owner while their work (AI agents, builds) keeps running. Unlocking is by Touch ID or the login password.

The shared rules (the name, the license, the README, releases and pushing, the signing folder) are in the repo's root `CLAUDE.md`; they apply here too. Paths below are from the repo root.

The decisions below were made with the owner and are final. Don't reverse or "improve" one without asking first.

## Commands

```bash
macos/scripts/build.sh debug --run    # Clearlock Dev (macos/build/Clearlock Dev.app, Debug, Terminal hooks): try every change here
macos/scripts/build.sh                # Release build (macos/build/Clearlock.app), signed with the self-signed cert, not launched
macos/scripts/build.sh --run          # Same, launched: quits the installed Clearlock too, so only when the owner asks
macos/scripts/test.sh                 # Unit tests (must pass before any change is done)
macos/scripts/release.sh 1.1.0        # Dry run: test, build, package .dmg and .zip; changes and publishes nothing
macos/scripts/release.sh 1.1.0 --publish --notes <file>   # Only with the owner's go-ahead for that version
```

- **First build:** `macos/scripts/build.sh` runs `macos/scripts/setup-signing.sh`, which creates the self-signed certificate in `.signing/` if it's missing.
- **Develop in Clearlock Dev, never in production.** Every Debug build is a separate app, **Clearlock Dev**, that runs next to the installed Clearlock and shares nothing with it (see "Clearlock Dev" below). `debug --run` only quits and relaunches Clearlock Dev.
- **Xcode:** `Clearlock.xcodeproj` opens fine, but Cmd-R signs ad hoc, so Accessibility permission resets with each Xcode build. Use the scripts when testing the Shield.
- **Window focus trace** (Debug builds only, `DebugTrace`): menu open and close, Settings… firing, activation and every titled window's key and visibility changes go to the system log. Read them with `log show --last 10m --predicate 'subsystem == "com.farhan2077.clearlock.dev" AND category == "trace"' --style compact`. `menutest` clicks the menu bar icon for real when the build may post events, otherwise it drives the same menu from inside the app.
- **Debug hooks** (Debug builds only, so they talk to Clearlock Dev; they also let you release a lock from Terminal or over SSH):

```bash
macos/scripts/debug-lock.sh lock                    # or: unlock, settings, settings-general, settings-advanced, diagnostics, about, onboarding
macos/scripts/debug-lock.sh snapshot <folder>       # PNGs of all visible windows
macos/scripts/debug-lock.sh status <file>           # lock and focus state
macos/scripts/debug-lock.sh update <version|none>   # pretends a new version was found (Dev never checks), or clears it
macos/scripts/debug-lock.sh updatewindow <file>       # shows the update window with these release notes (Markdown; a ===== line between releases)
macos/scripts/debug-lock.sh cardtest <file>         # checks the pill never moves, without locking
macos/scripts/debug-lock.sh menutest <file>         # chooses Settings… from the real menu and records the window state
```

## Product and platform

- **Protected identifiers, never change:**
  - **Bundle ID `com.farhan2077.clearlock`.** Accessibility permission, the settings domain, Open at Login and the updater's signature check are keyed to it; changing it after a release resets every user's permission and breaks their updates. The test bundle is `com.farhan2077.clearlock.tests`. The owner chose it before the first release; it replaced `com.clearlock.ClearLock`, which was only ever on the owner's Mac.
  - **Signing certificate name `ClearLock Self-Signed`** in `.signing/` at the repo root. Updates and permissions trust that certificate. Its old capitalization is deliberate.
  - **Clearlock Dev's bundle ID `com.farhan2077.clearlock.dev`** (Debug configuration only; the owner asked for it so dev builds run side by side with the release). Release builds must never use it, and Debug builds must never use the release's ID; `macos/scripts/build.sh` refuses a build whose bundle ID doesn't match its configuration.
  - Debug notification names use the bundle ID as a prefix (`com.farhan2077.clearlock.dev.debug.*`, since only Debug builds have the hooks).
- **Platform:** macOS 26 or later.
- **Stack:** Swift 6 with AppKit for the core (menu bar item, lock windows, event tap, hotkeys) and SwiftUI only for Settings, Onboarding and Diagnostics.
- **No third-party code.** No Sparkle, no packages.
- **Default actor isolation:** MainActor (`SWIFT_DEFAULT_ACTOR_ISOLATION`). C callbacks are `nonisolated` free functions that hop in with `MainActor.assumeIsolated`.

## Clearlock Dev

Debug builds are **Clearlock Dev** (`AppVariant`, picked by the bundle ID the build configuration sets). The owner runs the dev build and the installed release at the same time, with **every setting and behavior separate**, so a change in one never affects the other.

**Workflow (the owner's decision):**
- **Changes are seen in Clearlock Dev only.** Every new feature or change to an existing one is built and tried with `macos/scripts/build.sh debug --run`, and checked there (debug hooks, `snapshot`, the menu bar icon with the hammer).
- **The installed Clearlock (`/Applications/Clearlock.app`) is production.** It's how the owner sees that the released app works. It changes only through a published release, which it installs itself. While developing, never quit, replace or relaunch it: don't run `macos/scripts/build.sh --run` (it quits every process named Clearlock, the installed one included, and launches `macos/build/Clearlock.app` in its place), and never copy a build into `/Applications`. Building Release without `--run` is fine; `macos/scripts/release.sh` does that.
- **Both are built from the same code.** Only the build configuration differs, so a change shows up in Dev right away and reaches production with the next release, never before.
- **Keep it separate.** Anything new that lives outside the process (a file or folder, a defaults domain, a system setting or helper, a notification name, a log subsystem, a background-task ID, a permission) is keyed to `AppVariant` so the two copies never share it, and gets a test in `AppVariantTests`.

**What's separate:**

- **Own identity:** bundle ID `com.farhan2077.clearlock.dev`, app and executable `Clearlock Dev` (`PRODUCT_NAME`; the Swift module stays `Clearlock` via `PRODUCT_MODULE_NAME`), shown as "Clearlock Dev" in the menu bar tooltip, VoiceOver label, About and Quit items. Same signing certificate.
- **Own settings and backup:** its own defaults domain (the bundle ID) and `~/.config/clearlock-dev/settings.plist`. It never reads or writes the release's settings.
- **Own permissions:** its own Accessibility entry and Open at Login item (both keyed to the bundle ID). The stale-permission repair only ever resets the running copy's own entry.
- **Own lid helper:** `/etc/sudoers.d/clearlock-dev`, installed with its own admin prompt. `pmset disablesleep` itself is system-wide, but only a locked copy uses it, and the two never lock at once.
- **The same default lock shortcut, ⇧⌘L** (the owner's decision, to keep it simple; Dev used to default to ⌃⇧⌘L). macOS sends a press to every app that registered the shortcut, so **Dev ignores its lock shortcut while the installed Clearlock runs** (`AppVariant.answersLockShortcut`); lock Dev from its menu bar icon then. Before this, one press locked both within milliseconds, and the two pills flickered as they fought over keyboard focus and Touch ID. Each copy still saves its own shortcut setting.
- **No updates:** the updater is off (`Updater.repository(from:variant:)` is nil), so Check for Updates… is disabled; a release would otherwise replace it.
- **Never two locks at once:** each copy's shield would block the typing meant for the other's card. A copy doesn't lock while the other copy has a window at the lock overlay's level or above (`LockController.isLockedByOtherCopy`, checked only when locking, via the window list, no permission needed); it logs "Not locked" instead. The installed release only gets this check from the first release that includes it.
- **Menu bar icon:** the same lock with a small hammer beside it, unlocked (template, follows the menu bar) and inside the locked pill (`StatusItemController.image(for:tint:variant:)`). The release's icon is unchanged.

## Resource budget

- **Idle:** 0% CPU, 0 wakeups.
- **No timers or polling while idle.** Timers only exist while something needs them: permission polling only while Settings or Onboarding is open, Diagnostics sampling only while it's open, and while locked only short-lived feedback, wait-countdown and password-field idle timers.
- **SwiftUI windows are created on demand and fully released on close** (`WindowCoordinator`).

## Signing, distribution and updates

- **Signing:** a self-signed certificate in `.signing/` at the repo root (gitignored). Never commit it.
  - It must be backed up. Losing it resets every user's Accessibility permission and breaks auto-updates.
  - Build with the scripts. Xcode's Cmd-R signs ad-hoc, which resets Accessibility permission on every build.
- **No Apple Developer account,** so no notarization. Users click "Open Anyway" once.
- **Updates:** built-in updater (`Updater.swift`) reading GitHub Releases from `farhan2077/clearlock` (`AWLUpdateRepository` in `macos/Config/Info.plist`).
  - A download is installed only if it satisfies the running app's designated requirement, meaning it's signed with the same certificate.
  - Installing quits Clearlock, so it never happens while locked (`Updater.canInstall`).
  - **The update window leads with what the user gets, not version numbers** (the owner's decision), in a native alert: "What's new in Clearlock <version>", the new features, then fixes and improvements (`WhatsNew`). It collects them from every release since the installed one (`Updater.notes`), and leaves out GitHub's own list of changes. If the other releases can't be read, it shows the newest one's.
  - It reads the `## New features` and `## Fixes and improvements` lists in the release notes. Notes without them show formatted as they are (`ReleaseNotes`), with only `https` links clickable.
  - **It checks about every 6 hours** (the owner's decision; it was once a day), at a moment macOS picks within an hour of that, and 15 seconds after launch if the last answered check is older than 6 hours (`Updater.checkInterval`, `Updater.isCheckDue`).
  - **Routine checks stay off GitHub's API** (the owner's decision). The API allows 60 requests an hour per internet address, shared with everything else using that address, and that blocked 1.0.9's checks for days. So a check reads the version from where `github.com/<repo>/releases/latest` leads (`Updater.latestVersion`), and asks the API only about a newer version, once, for its notes and download (`Updater.findUpdate`).
  - If the API refuses, the update is still offered, without its notes: the download's address is worked out from the version (`Updater.releaseWithoutDetails`), so never rename the release files.
  - A failed check says why (`Updater.checkFailure`). A rate limit is reported as a limit, not as "No releases found" (which 1.0.4 and earlier showed for every failure). Only a 404, or a releases page that doesn't lead to a Mac version, means there are no releases.
- **Versions follow semver,** `MAJOR.MINOR.PATCH`, no leading zeros, no pre-release suffixes (the updater compares plain numbers). The first release is **1.0.0**; each later one must be higher than the latest `v*` tag. Tags are `v` plus the version (`v1.0.0`). The build number (`CURRENT_PROJECT_VERSION`) goes up by one per release. `macos/scripts/release.sh` enforces all of this.
- **Release assets:** every GitHub release carries `Clearlock-<version>.dmg` (the app next to an Applications shortcut, signed, for people to download) and `Clearlock-<version>.zip` (what the in-app updater downloads; it picks the `.zip` whose name contains "clearlock"). Keep both.
- **Release steps** (only with the owner's instruction, see below):
  1. `macos/scripts/release.sh <version>` is a dry run: it checks the version, runs the tests, builds with that version stamped in, and packages both files into `macos/build/release/`. It edits no files and publishes nothing.
  2. Write the notes file: what's new in plain words, for users, under `## New features` (`* **Short title.** One sentence.`) and `## Fixes and improvements` (`* One sentence.`). The owner approves the wording before publishing. The script refuses to publish without it.
  3. `macos/scripts/release.sh <version> --publish --notes <file>` also needs a clean `main` in sync with GitHub. It sets the version in the project, commits it as "Release <version>", creates the annotated tag `v<version>`, pushes both, and runs `gh release create` with the two files, your notes and GitHub's generated ones below them. If anything fails before the commit, the version change is undone.
  - **The README's "app size" badge shows the download size** (the `.dmg`, in decimal MB as GitHub and Finder show it) and is set by hand (the owner's decisions). The release script never edits the README; it prints the download size so the badge can be checked.
  - Installed copies find a new release within about 6 hours (a day in 1.0.9 and earlier) and show it in the menu and on the icon (see "Menu bar"), or right away from Check for Updates….
  - The updater downloads without quarantining the file and checks the signature itself, so "Open Anyway" is only ever needed for the first install, and not at all with the install script.
- **Install script:** `macos/scripts/install-macos.sh`, run with the `curl … | bash` line in the README, is the second way to install; the `.dmg` stays the main one. It installs the latest release's `.zip` into `/Applications` and opens it. Files fetched with `curl` aren't quarantined, so there's no "Open Anyway".
  - **It can't allow Accessibility.** macOS only lets the person at the Mac do that, so the welcome guide still asks.
  - It only installs an app that satisfies Clearlock's designated requirement (bundle ID and certificate, written into the script), never replaces an installed copy, and never uses `sudo`.
  - People run it straight from `main`, so a pushed change is live at once, without a release. Never move or rename it.
  - Not unit-tested. After changing it, run it with `CLEARLOCK_INSTALL_DIR=<empty folder> CLEARLOCK_NO_OPEN=1`: a fresh install, a second run, a wrong bundle ID in the requirement, and an unwritable folder.
- **Not unit-tested:** the release script (it's shell, and tests can't read the project folder). After changing it, check bad versions are refused and run a dry run, then mount the DMG with `-nobrowse` and check its contents, version and signature.
- **Releases and pushing need the owner's specific instruction, every time** (the full rule is in the root `CLAUDE.md`). A dry run (`macos/scripts/release.sh <version>` without `--publish`), building locally and running tests are fine anytime.

## Locking behavior

- **Default lock shortcut:** ⇧⌘L. It's the only global shortcut. **Keep Awake has no shortcut** and no timed sessions; both were removed at the owner's request.
- **Keep Awake is always on.** It starts when Clearlock launches and runs until it quits. There's no switch anywhere (`AwakeController.startsAtLaunch`).
- **The display always stays on while Clearlock keeps the Mac awake**, locked or not (`PowerAssertions.needed`). There's no "Keep display on" switch; the owner chose this knowing the battery cost.
- **Locking needs Accessibility** (the owner's decision). Without it there's no lock: Lock Now and the shortcut log "Not locked" and open the welcome guide on its Accessibility page (`LockController.mode(shieldStarted:)` is nil without the shield; `LockController.startShield`, `presentAccessibilitySetup`). Keep Awake still runs without it.
  - Why: tested on a real lock, system prompts (privacy prompts, admin password and keychain prompts) draw above the lock overlay whatever its level. Without the shield's event tap, clicks on them went through, so anyone at the Mac could click Allow on a privacy prompt. With the shield, physical clicks and keys on them were blocked.
  - The old Standard mode (full-screen windows catching input, no Accessibility) only remains as a fallback if Accessibility is turned off *during* a lock (`LockController.permissionsChanged`); the Mac stays locked until the owner unlocks. A lock never starts in it.
  - `AXIsProcessTrusted()` can keep returning true in the running app after its Accessibility entry is deleted (seen with `tccutil reset`), so Settings can say "Allowed" while the tap can't start. The lock is still refused then, because it checks that the tap really started.
- **Shield:** an Accessibility event tap that blocks *physical* input only. It runs on every lock; there is no separate Shield switch.
  - Input is classified by its event source PID: 0 or WindowServer means hardware; any other process means automation.
  - **Agents and automation always keep working.** There's no setting to block them (`InputShield.decide` always passes agents' input), and every lock uses the shield.
  - A blocked physical key press or click brings the card's focus back.
  - Physical clicks get through only on the pill (`InputShield.interactiveRects`). Its area is handed over before the pill is on screen, so `UnlockPanel.cardScreenFrame` lays the pill out first; without that the area was empty and every click on the pill was blocked.
  - Agents' clicks pass through the overlay (`ignoresMouseEvents`).
  - While the card has keyboard focus, agents' keystrokes are re-posted to the frontmost app (`postToPid`) so they never land in the password field. While any password field has focus (the pill's, or a system prompt's), macOS hides keystrokes from event taps, so the pill checks each key itself and hands agents' keys on (`UnlockPanel.handOffAgentKey`).
- **The unlock pill always has keyboard focus while locked.**
  - It's a non-activating `NSPanel`, so the agents' app stays frontmost.
  - If it loses key status, it takes it back. It never gives focus away on a timer.
- **Window levels:** overlay at `.screenSaver`, card at `.screenSaver + 1`. Never set `isFloatingPanel` on the card; it resets the level to `.floating`, which put the card below the overlay.
- **Unlocking:** Touch ID is always used when the Mac has it; there's no switch. It runs inside the card (`LAAuthenticationView`), never as a system sheet, which could hide behind the overlay. The login password always works (checked with OpenDirectory).
- **A prompt that opens while locked never keeps the owner out** (the owner's decision: unlock first, then answer the prompt, whatever kind it is). The prompt can't be answered by hand while locked.
  - **Touch ID and the password both keep working, whatever prompt is open** (the owner's decision). Never turn Touch ID off, or open the password field by itself, because of a prompt.
  - Another app's Touch ID prompt cancels the pill's Touch ID request (measured), so the pill asks again, at most 5 times in a row (`UnlockPanel.asksAgain`). The other prompt stays open.
  - **After unlocking, an open system prompt gets focus**, ready to answer, even if it never came to the front because the pill's field was open (`LockController.focusAfterUnlock`). Without one, focus goes to whatever is in front, or the app from lock time if nothing is.
- **Wrong attempts:** after every 3rd failure, a wait of 30 s, 60 s, 120 s, and so on, capped at 5 minutes. Failed attempts are reported after unlocking.
- **Locking is paused while the welcome guide is open.** A blocked attempt shows a short banner and brings the guide forward.
- **The app can't be quit while locked.**

## Lock screen design

- **The card is a wide Liquid Glass pill** (fully rounded ends) in the size picked in Settings › Lock Screen › Pill size (`PillSize`; Regular by default). It's always fully shown while locked; there's no hidden-card mode. It shows only:
  - **Left:** the Touch ID fingerprint (`LAAuthenticationView`), or a lock symbol on Macs without Touch ID or after a Touch ID lockout.
  - **Right:** "Locked by Clearlock" over one helper line ("Touch ID, or double-click for password", or "Double-click to type your password" without Touch ID or after a lockout). Tiny shows only the title: a double-click swaps the title for the password field, in the same place. Since Tiny has no helper line, **hovering it** swaps the title for a grey hint, "Double-click to type" (`UnlockPanel.hoverHint`, the only wording that fits Tiny's title width at its font), and leaving brings the title back (the owner's decision). Hovering never opens anything; the double-click still does. No hint while the field is open, and feedback always wins over it. Hover is tracked with `.activeAlways` (`UnlockPanel.hoverTrackingOptions`), since Clearlock isn't the active app while locked; the Shield doesn't block pointer movement. Not a system tooltip: those appear late and often not at all for an inactive app.
  - **No date, time, greeting, border, status chips, memory or battery readouts, or custom message.** No clock, so no clock timer.
- **Password field:** only **double-clicking** the pill swaps the helper line for the field (`UnlockPanel.opensPassword(clickCount:)`); a single click does nothing. **Typing never opens it** (the owner's decision): while the field is closed, key presses, Return included, are ignored, so stray typing can't submit wrong passwords and start the waits. It used to open on typing, then on a single click. Escape on an empty field closes it. **The same without Touch ID, or after a Touch ID lockout** (the owner's decision): the field never shows by itself, though it's then the only way in.
- **The open field closes when unused** (the owner's decision): after 15 s with no key press or click in it (`UnlockPanel.defaultPasswordIdleTimeout`), it clears what was typed and closes, with or without Touch ID. A wrong password or the end of a wrong-attempt wait starts the 15 s over; it never closes while a password is being checked or a wait is running.
- **Feedback** ("Incorrect password", "Touch ID not recognized", "Try again in 25 s") briefly replaces the title in red (`UnlockPanel.Feedback`). On Tiny it's worded shorter to fit ("Wrong password", "Not recognized", "Wait 25 s"), and while the field is open it shows in red inside the empty field, since the title is hidden. Tests check every message fits where it's shown, at every size.
- **The pill never changes size or moves**, and the fingerprint never moves; tests enforce this. The window is a transparent canvas exactly the pill's size.
  - Never animate the panel's window frame.
  - Never put the content inside `NSGlassEffectView.contentView`; it bottom-anchors its content. The glass is a background sibling.
- **Settings › Lock Screen:**
  - **Pill size** (Regular by default, `PillSize.defaultSize`; the owner chose the sizes, their names and the default after trying them on a real lock in Clearlock Dev): Regular 330 × 64, Small 252 × 46 (halfway between the other two), Tiny one line, 36 tall and exactly as wide as its title (`PillSize.oneLineTextWidth`), so no empty glass is left after the text; its password field row is the title's width too. Each size sets the fingerprint, fonts, field and padding (`PillSize.metrics`), and every size has to pass the same fit, placement and no-movement tests. Before this setting, the pill was a fixed 360 × 72. Clearlock Dev's temporary picker saved its pick under `debugPillSize` with working names; it's carried over once (`PillSize.fromLegacy`) and the key removed.
  - **Position** (Center by default): any of nine spots, Top Left through Bottom Right (`CardPosition`, placed by `UnlockPanel.frame(for:in:topInset:)`). It's picked on a 3 × 3 grid drawn like a small screen, with no menu bar or notch (`PositionGrid`), not a dropdown: the chosen cell shows a small pill in the lock color, the others a dot, and the current choice's name sits under the "Position" label. Grid cells map to positions with `CardPosition.at(gridRow:gridColumn:)`, rows from the top. Center and the middle row sit 4 % above the screen's middle. Edge positions keep `UnlockPanel.edgeMargin` (24 pt) from the edges, and top ones also stay below the menu bar and the camera housing. The whole pill is always on screen.
  - **No blur or Liquid Glass background.** The screen behind the lock is only ever dimmed. The full-screen glass option was removed at the owner's request; don't add it back.
  - **Dim screen** slider: 0–90%, default 30%. Values are clamped to that range.

## Menu bar

- **A new version shows in the menu and as a small blue dot on the icon** (the owner's decision; before, only Settings said so and people missed updates). The menu line opens the same window as Check for Updates…; nothing installs without a click there. The dot never shows while locked (`StatusItemController.showsUpdateDot`). The found version is saved (`Preferences.foundVersion`), so it survives failed checks and relaunches and goes away once that version runs (`Updater.newVersion`). The dot is a view on the button, since the icon is a one-color template image.
- **Icon:** always a lock (Clearlock Dev adds a small hammer, see "Clearlock Dev"). Open lock (`lock.open`) while unlocked (no cup, no dimming). White lock on a pill in the chosen tint while locked. Keep Awake shows only in the tooltip and VoiceOver label.
- **Clicking the icon always opens the menu.** There's no "click to lock" option.
- **Menu items, only:** Lock Now (Unlock… while locked, Finish Setup to Lock… while the welcome guide is open, Allow Accessibility to Lock… without Accessibility, which opens the guide on its Accessibility page), Settings…, Check for Updates… (Update to <version>… once a check found one, Restart to Update once it's downloaded), About, Quit (disabled while locked). `StatusItemController.menuEntries` decides this.
- **About:** the standard About window with the tagline "Lock your Mac without stopping your work." and "Built by Farhan Bin Amin · GitHub", the name linking to https://farhanbinamin.com and GitHub to https://github.com/farhan2077/clearlock (`WindowCoordinator.aboutCredits`). The hidden main menu's About item opens the same window.
  - No status header, no Keep Awake, no Diagnostics in the menu. Diagnostics lives in Settings › Advanced; Keep Awake is always on.

## Settings

**Two tabs** (`SettingsPane`): **General** for everyday settings, **Advanced** for specialist ones. Every section has a header. Each tab lists its sections (`SettingsPane.sections`), and every section is on exactly one tab. The window resizes to each tab's content. Anything not listed uses its default and isn't shown. The owner tried a single page and preferred tabs.

- **General:**
  1. **Basics:** Open at login, Lock shortcut, Lock color.
  2. **Lock Screen:** Position, Pill size, Dim screen.
  3. **Updates:** version, status, Check Now, Check automatically.
- **Advanced:**
  1. **Agents:** Accessibility status, with a footer saying Clearlock needs it to lock and agents always keep working.
  2. **Keep Awake:** Keep running with the lid closed, Only when connected to power, and a footer saying the Mac and display stay awake while Clearlock runs. No Keep Awake switch.
  3. **Diagnostics:** Open Diagnostics….
- **Lock shortcut:** a reset button (↺) appears whenever the shortcut differs from ⇧⌘L, whether changed or cleared, and puts ⇧⌘L back (`ShortcutRecorder.showsReset`).
- **Lid closed:** "Only when connected to power" is always listed. While lid-closed mode is off it shows off and is disabled, and its saved choice is kept for when the mode is turned on (`SettingsView.lidPowerToggle`). There's no button to remove the lid helper.
- **Removed, don't add back:** locking without Accessibility (Standard mode as a lock mode), the guide's "Skip for Now", the Keep Awake switch, shortcut and durations, "Keep display on", "Unlock with Touch ID", "Show card" (and the hidden-card mode behind it), "Let AI agents keep working", the lid helper's Remove button, the Shield switch, "Clicking the icon", the "Right Now" status section, background update downloads, "Show welcome guide again", a single scrolling page, the old Lock tab, separate Awake/Shortcuts/Updates tabs.

## Onboarding

**Two pages** (changed at the owner's request; it used to be one).
1. **Welcome:** "Welcome to Clearlock" and three main features: stays awake, locks with ⇧⌘L (Touch ID or password), agents keep working. Button: **Continue**.
2. **Accessibility:** the permission row. Buttons: **Back**, and **Done**, disabled until Accessibility is allowed. There's no Skip (removed at the owner's request, since Clearlock can't lock without it). Closing the window still works; the next lock attempt opens the guide on this page. `WindowCoordinator.showOnboarding(startingAt:)` opens it on either page.

Two small page dots sit between the buttons (`OnboardingView.primaryButton`, `OnboardingView.showsBack`). Everything else is always on or has a default and isn't shown: Touch ID unlock, Keep Awake, the ⇧⌘L shortcut, letting agents keep working. No Touch ID, shortcut or "Lock Now" steps.
- **No** agents switch, **no** "Try It" test, **no** "locking is paused" note.
- **Stale permissions repair themselves.** After a reinstall or a new signature, macOS keeps the old Accessibility entry; it can look switched on but no longer applies. When Clearlock may not be listed correctly, "Allow…" first clears Clearlock's own entry (`tccutil reset Accessibility <bundle ID>`, no admin needed) and then prompts, so the switch the user flips always works (`PermissionCenter.staleAccessibilityReset`, `PermissionCenter.accessibilityRequest`, `PermissionCenter.signatureToRemember`). Never ask the user to remove entries by hand, never reset another app's entry or "All", and never reset while permission works. Clearlock's own pre-release ID (`PermissionCenter.formerBundleIDs`: `com.clearlock.ClearLock`) is cleared the same way, so no second "Clearlock" row is left behind.
- **No redundant system dialog.** macOS's "would like to control this Mac" dialog only appears when Clearlock may not be in the list yet: the first Allow… from a build signature, a new signature, or a retry after opening System Settings didn't help. Otherwise Allow… opens System Settings directly. When the dialog does show, Clearlock doesn't also open System Settings, since the dialog's button does. Having permission proves the entry exists, so the signature is remembered then too (`PermissionCenter.accessibilityRequest`, `PermissionCenter.signatureToRemember`).
- **Windows open on the first click.** Clearlock is a menu bar app, so it has to ask macOS to come forward, and macOS can refuse a request that arrives late. Every window (Settings, onboarding, Diagnostics, About) asks right away, before the window is built (`WindowCoordinator.requestActivation`). It then puts the window on top even if the request was refused, and asks once more after the window is on screen if Clearlock still isn't in front (`WindowCoordinator.present`). Before this, the first Settings… after launch could need a second click. Tests fake activation (`activateApp`, `isAppActive`) so the test host never takes focus.
- **Window placement:** onboarding and Settings windows open truly centered in the visible frame (`WindowCoordinator.centeredOrigin`), sized before centering.

## Settings persistence

- **Storage:** UserDefaults, mirrored to `~/.config/clearlock/settings.plist`.
- **Restore:** on launch, if the defaults domain is empty (for example after an uninstaller) and the backup exists, the backup is restored before anything reads settings. Open at Login is re-registered if it was on.
- **Existing settings are never overwritten by the backup.**

## Lid closed

- **Opt-in.** A one-time admin prompt installs `/etc/sudoers.d/clearlock` (Clearlock Dev: `/etc/sudoers.d/clearlock-dev`), which allows exactly `pmset -a disablesleep 1` and `0` for this user. Nothing else runs as root.
- **"Only when connected to power"** is on by default.
- **If the app quit while lid sleep was disabled,** it's restored on the next launch.
- **The helper is never removed from the app.** Turning the mode off just stops using it. To remove it by hand: `sudo rm /etc/sudoers.d/clearlock`.

## Diagnostics

- **One style for the whole window** (`DiagnosticsStyle`): one spacing scale (page padding 24, sections 20, cards 12 apart with 16 inside, rows 12, text 4) and four text styles (page title, card title, body, detail), plus the metric value.
- **The Impact Test leaves the window out.** The live tiles measure the whole process, so they include the window's own drawing (the header says so). While the test runs, live sampling and the charts pause and nothing in the window animates; the result comes only from one reading at each end (`ResourceMonitor.TestResult.measured`), and sampling resumes afterwards. So there's no Peak CPU figure.
- **Every box is a `DiagnosticsCard`:** title row (optional control on the right) over content, same padding, corners and background. Don't mix in `GroupBox` or one-off fonts and paddings.

## Testing rules

- **Swift Testing**, in `macos/ClearlockTests/`. The app (a Debug build, so Clearlock Dev) is the test host but starts nothing under XCTest (`main.swift`): no status item, no hotkeys, no lock, no real settings.
- **Test behavior, not copy.** Never assert UI strings or that a label exists.
  - Pull decisions into pure functions and test those (`InputShield.decide`, `LockController.throttleDelay`, `LockController.mode`, `LockController.agentTarget`, `LockController.eventRect`, `LockController.kioskOptions`, `PowerAssertions.needed`, `AwakeController.startsAtLaunch`, `StatusItemController.icon`, `AppDelegate.terminateReply`, `Updater.evaluate`, `Updater.checkFailure`, `Updater.isCheckDue`, `Updater.latestVersion`, `Updater.findUpdate` (with a fake GitHub, never the network), `Updater.repository(from:)`, `LidSleepManager.sudoersRule`, `LidSleepManager.shouldEngage`, `SettingsBackup.shouldReRegisterLoginItem`, `UnlockPanel.frame(for:in:topInset:)`, `UnlockPanel.opensPassword(clickCount:)`, `UnlockPanel.closesWhenIdle`, `ResourceMonitor.TestResult.verdict`, `ResourceMonitor.TestResult.measured`, `WindowCoordinator.centeredOrigin`, `StatusItemController.menuEntries`, `StatusItemController.showsUpdateDot`, `Updater.newVersion`, `ReleaseNotes.blocks`, `ReleaseNotes.attributed`, `WhatsNew.init(notes:)`, `Updater.notes`, `LockController.focusAction`, `UnlockPanel.asksAgain`, `LockController.focusAfterUnlock`, `LockController.reportsFailures`, `OnboardingView.primaryButton`, `OnboardingView.showsBack`, `CardPosition.at(gridRow:gridColumn:)`, `PillSize.fromLegacy`, `ShortcutRecorder.showsReset`, `SettingsView.lidPowerToggle`, `PermissionCenter.staleAccessibilityReset`, `Updater.canInstall`, `InputShield.blockedTypes`, `AppDelegate.makeMainMenu`, `AppVariant`, `LockController.isLockedByOtherCopy`, `AppVariant.answersLockShortcut`, `Updater.repository(from:variant:)`, `StatusItemController.image(for:tint:variant:)`). Tests that depend on the release's values pass `variant: .release` instead of relying on the test host.
  - Real input goes through `InputShield.shouldPass` with `CGEvent`s whose source PID is set (0 for hands, any other PID for agents). Never start the tap in tests.
- **Every feature and every decision in this file has a test.** A change to behavior ships with a test that fails without it. Before finishing, break the behavior on purpose once and confirm a test catches it, then restore the code.
- **Not unit-tested on purpose** (needs a person or changes the Mac): real Touch ID, checking the real login password (repeated wrong attempts could count against the account), registering global hotkeys, taking power assertions, the lid-closed helper's admin prompt, and Open at Login registration. Their decisions are tested as pure functions instead. `LidSleepManager` takes a fake `pmset` and its own defaults in tests, so recovery after a crash is tested without touching the Mac.
- **Tests must be deterministic.** Use `IsolatedDefaults` and `TemporaryFile`, never `UserDefaults.standard` or the real backup file. Tests leave nothing behind on disk, not even empty settings files in `~/Library/Preferences`. `IsolatedDefaults` deletes its file, but cfprefsd can write the empty file again after the test host exits, so `macos/scripts/test.sh` also sweeps `~/Library/Preferences/ClearlockTests.*.plist` when every run ends. It deletes its own log after a passing run and keeps it after a failure. Time-based checks assert an invariant at every sample, with a generous deadline, never "after N ms the value is X".
- **Never lock the owner's screen in tests,** or repeatedly while they're using the Mac. Build the card off-screen (alpha 0) instead, or use `macos/scripts/debug-lock.sh cardtest`.
- **Tests never read files from the project folder.** It's in ~/Documents, and the test host reading it waits on a macOS privacy prompt until the test times out.
- **Shared singletons:** suites that touch them are `.serialized` and restore state in `defer`.
- **Tests never start real Touch ID** (`UnlockPanel.armTouchID` returns early under XCTest). A pending Touch ID request kept the test host from exiting after all tests had passed; that caused the earlier test-run hangs. Anything that makes the card key (a click, `becomeKey`) would otherwise arm it.
- **CI:** `.github/workflows/macos-tests.yml` runs `macos/scripts/test.sh` on GitHub's `macos-26` runner (its default Xcode, the project's ad-hoc signing, no certificate) for every push that changes `macos/Clearlock/`, `macos/ClearlockTests/`, `macos/Clearlock.xcodeproj/`, `macos/Config/`, `macos/scripts/test.sh` or the workflow itself. It can also be started by hand from the Actions tab. Pushes that only touch docs or housekeeping (`README.md`, the `CLAUDE.md` files, `.gitignore`, the other scripts), the Windows app or the website don't run it. It's an allowlist: when app code or test inputs move to a new folder, add that folder to the workflow's `paths`. A failed run keeps the test log as the `test-log` artifact (CI passes the path in `CLEARLOCK_TEST_LOG`; macOS's `mktemp` ignores `TMPDIR`), and when the build fails before any test runs, `test.sh` prints the compiler's messages, crashes included.
  - **The code must build with the runner's Xcode 26 (Swift 6.3) as well as Xcode 27.** Swift 6.3 crashed generating code for a method passed straight in as a SwiftUI `Binding` setter (`set: setLidMode`); wrap such methods in a closure.
  - Tests that click send the whole click (press and release). A lone mouse-down on a text field waits forever for the release.
- **Always run tests through `macos/scripts/test.sh`.** Each test is stopped after 60 s. If the host doesn't exit within 20 s of the final "Test run with …" line, it's stopped and the real result is kept. A run only counts as passed if no test anywhere in the log failed, since Xcode relaunches the host after a timeout and that relaunch can end in "passed"; any other stall is stopped after 5 minutes with the still-running tests named.
