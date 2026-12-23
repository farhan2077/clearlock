import AppKit
import Testing
@testable import Clearlock

@Suite("Identity and menu bar", .serialized)
struct MenuAndIdentityTests {
    @Test("The release's bundle ID stays com.farhan2077.clearlock, which Accessibility, settings and updates are keyed to")
    func bundleIdentifierIsProtected() {
        #expect(AppVariant.releaseBundleID == "com.farhan2077.clearlock")
        #expect(Bundle.main.bundleIdentifier == AppVariant.current.bundleID)
    }

    @Test("Settings are stored and backed up under the running copy's bundle ID")
    func settingsDomainFollowsBundleID() {
        #expect(SettingsBackup.domain == Bundle.main.bundleIdentifier)
    }

    @Test("Updates come from farhan2077/clearlock")
    func updateRepository() {
        #expect(Updater.repository(from: Bundle.main.object(forInfoDictionaryKey: "AWLUpdateRepository"))
            == "farhan2077/clearlock")
    }

    @Test("The menu holds only Lock Now, Settings, Check for Updates, About and Quit")
    func menuWhileUnlocked() {
        #expect(StatusItemController.menuEntries(isLocked: false, onboardingActive: false, accessibilityAllowed: true, updateReady: false,
                                                 updatesConfigured: true)
            == [.lockNow, .separator, .settings, .checkForUpdates(enabled: true), .separator, .about, .quit(enabled: true)])
    }

    @Test("While locked, Lock Now becomes Unlock… and Quit is disabled")
    func menuWhileLocked() {
        let entries = StatusItemController.menuEntries(isLocked: true, onboardingActive: false, accessibilityAllowed: true, updateReady: false,
                                                       updatesConfigured: true)
        #expect(entries.first == .unlock)
        #expect(!entries.contains(.lockNow))
        #expect(entries.last == .quit(enabled: false))
    }

    @Test("While the welcome guide is open, the menu offers to finish setup instead of locking")
    func menuDuringOnboarding() {
        let entries = StatusItemController.menuEntries(isLocked: false, onboardingActive: true, accessibilityAllowed: true, updateReady: false,
                                                       updatesConfigured: true)
        #expect(entries.first == .finishSetup)
        #expect(!entries.contains(.lockNow))
    }

    @Test("Without Accessibility, the menu offers to allow it instead of locking; locked or in the guide, those win")
    func menuWithoutAccessibility() {
        let entries = StatusItemController.menuEntries(isLocked: false, onboardingActive: false, accessibilityAllowed: false,
                                                       updateReady: false, updatesConfigured: true)
        #expect(entries.first == .allowAccessibility)
        #expect(!entries.contains(.lockNow))
        #expect(StatusItemController.menuEntries(isLocked: true, onboardingActive: false, accessibilityAllowed: false,
                                                 updateReady: false, updatesConfigured: true).first == .unlock)
        #expect(StatusItemController.menuEntries(isLocked: false, onboardingActive: true, accessibilityAllowed: false,
                                                 updateReady: false, updatesConfigured: true).first == .finishSetup)
    }

    @Test("A downloaded update replaces Check for Updates; without a configured repo it's disabled")
    func menuUpdateItem() {
        let ready = StatusItemController.menuEntries(isLocked: false, onboardingActive: false, accessibilityAllowed: true, updateReady: true,
                                                     updatesConfigured: true)
        #expect(ready.contains(.restartToUpdate))
        #expect(!ready.contains(.checkForUpdates(enabled: true)))
        let unconfigured = StatusItemController.menuEntries(isLocked: false, onboardingActive: false, accessibilityAllowed: true, updateReady: false,
                                                            updatesConfigured: false)
        #expect(unconfigured.contains(.checkForUpdates(enabled: false)))
    }

    @Test("A found update takes the place of Check for Updates until it's downloaded")
    func menuOffersFoundUpdate() {
        let found = StatusItemController.menuEntries(isLocked: false, onboardingActive: false, accessibilityAllowed: true,
                                                     updateReady: false, updatesConfigured: true, newVersion: "1.2.0")
        #expect(found == [.lockNow, .separator, .settings, .update(to: "1.2.0"), .separator, .about, .quit(enabled: true)])
        let ready = StatusItemController.menuEntries(isLocked: false, onboardingActive: false, accessibilityAllowed: true,
                                                     updateReady: true, updatesConfigured: true, newVersion: "1.2.0")
        #expect(ready.contains(.restartToUpdate) && !ready.contains(.update(to: "1.2.0")))
    }

    @Test("Only a version newer than the running one counts as an update, so it's gone after updating")
    func foundVersionMustBeNewer() {
        #expect(Updater.newVersion(found: "1.0.10", currentVersion: "1.0.9") == "1.0.10")
        #expect(Updater.newVersion(found: "1.0.9", currentVersion: "1.0.9") == nil)
        #expect(Updater.newVersion(found: "1.0.8", currentVersion: "1.0.9") == nil)
        #expect(Updater.newVersion(found: nil, currentVersion: "1.0.9") == nil)
    }

    @Test("The icon's dot shows for a waiting update, never while locked")
    func updateDot() {
        #expect(StatusItemController.showsUpdateDot(newVersion: "1.2.0", isLocked: false))
        #expect(!StatusItemController.showsUpdateDot(newVersion: "1.2.0", isLocked: true))
        #expect(!StatusItemController.showsUpdateDot(newVersion: nil, isLocked: false))
    }

    @Test("Every state keeps the same short menu: one lock row, Settings, one update row, About, Quit",
          arguments: [false, true], [false, true])
    func menuNeverGrows(isLocked: Bool, updateReady: Bool) {
        let entries = StatusItemController.menuEntries(isLocked: isLocked, onboardingActive: false, accessibilityAllowed: true,
                                                       updateReady: updateReady, updatesConfigured: true)
        #expect(entries.filter { $0 != .separator }.count == 5)
        #expect(entries.contains(.settings) && entries.contains(.about))
    }

    @Test("Clicking the menu bar icon always opens the menu")
    func clickOpensMenu() {
        let controller = StatusItemController(statusBar: NSStatusBar())
        defer { controller.removeFromMenuBar() }
        #expect(controller.opensMenuOnClick)
    }

    @Test("About links the author's name to farhanbinamin.com and GitHub to the project")
    func aboutLinks() {
        let credits = WindowCoordinator.aboutCredits
        var links: [URL] = []
        credits.enumerateAttribute(.link, in: NSRange(location: 0, length: credits.length)) { value, _, _ in
            if let url = value as? URL { links.append(url) }
        }
        #expect(links == [URL(string: "https://farhanbinamin.com")!, URL(string: "https://github.com/farhan2077/clearlock")!])
        #expect(WindowCoordinator.projectURL.absoluteString.hasSuffix(Updater.repository(from: Bundle.main.object(forInfoDictionaryKey: "AWLUpdateRepository")) ?? "-"))
    }

}
