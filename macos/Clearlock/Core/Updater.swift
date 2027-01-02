import AppKit
import Observation
import Security

/// Self-updates from GitHub Releases without third-party frameworks.
///
/// A release must contain a zipped `Clearlock.app`. Before installing, the
/// downloaded app must satisfy the running app's own designated code requirement,
/// i.e. it must be signed with the same certificate. A tampered or foreign build
/// is rejected even if the download source were compromised.
@Observable
final class Updater {
    static let shared = Updater()

    struct Release: Equatable {
        let version: String
        let notes: String
        let page: URL
        let asset: URL
        let size: Int
    }

    enum State: Equatable {
        case idle
        case checking
        case upToDate
        case available(Release)
        case downloading(Release)
        case ready(Release, URL)
        case installing
        case failed(String)
    }

    private(set) var state = State.idle

    let currentVersion = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"

    /// "owner/repo" from Info.plist. Updates are disabled until it's filled in, and always in
    /// Clearlock Dev, which a release would replace.
    let repository: String? = Updater.repository(from: Bundle.main.object(forInfoDictionaryKey: "AWLUpdateRepository"),
                                                 variant: .current)

    static func repository(from value: Any?, variant: AppVariant) -> String? {
        variant.checksForUpdates ? repository(from: value) : nil
    }

    /// "owner/repo", or nil while the placeholder or a malformed value is still in Info.plist.
    static func repository(from value: Any?) -> String? {
        guard let repo = (value as? String)?.trimmingCharacters(in: .whitespaces),
              repo.split(separator: "/").count == 2, !repo.contains("OWNER") else { return nil }
        return repo
    }

    var isConfigured: Bool { repository != nil }

    @ObservationIgnored private var scheduler: NSBackgroundActivityScheduler?

    private init() {}

    // MARK: Scheduling

    static let checkInterval: TimeInterval = 6 * 60 * 60

    /// Whether the last check that got an answer is old enough for another one at launch.
    static func isCheckDue(lastCheck: Date?, now: Date = Date()) -> Bool {
        now.timeIntervalSince(lastCheck ?? .distantPast) > checkInterval
    }

    /// Lets the system pick an energy-efficient moment roughly every 6 hours.
    func scheduleBackgroundChecks() {
        guard isConfigured else { return }
        let scheduler = NSBackgroundActivityScheduler(identifier: AppVariant.current.bundleID + ".update-check")
        scheduler.repeats = true
        scheduler.interval = Self.checkInterval
        scheduler.tolerance = 60 * 60
        scheduler.qualityOfService = .utility
        scheduler.schedule { completion in
            Task { @MainActor in
                if Preferences.shared.autoCheckForUpdates { await Updater.shared.check(userInitiated: false) }
                completion(.finished)
            }
        }
        self.scheduler = scheduler

        if Preferences.shared.autoCheckForUpdates, Self.isCheckDue(lastCheck: Preferences.shared.lastUpdateCheck) {
            Task { @MainActor in
                try? await Task.sleep(for: .seconds(15))
                await check(userInitiated: false)
            }
        }
    }

    // MARK: Checking

    /// The version waiting to be installed, for the menu and the menu bar icon's dot. It stays
    /// through failed checks and relaunches, and goes away once that version is running.
    var newVersion: String? { Self.newVersion(found: Preferences.shared.foundVersion, currentVersion: currentVersion) }

    static func newVersion(found: String?, currentVersion: String) -> String? {
        found.flatMap { isVersion($0, newerThan: currentVersion) ? $0 : nil }
    }

    func check(userInitiated: Bool) async {
        guard let repository else {
            state = .failed("Updates aren’t configured for this build.")
            return
        }
        if case .downloading = state { return }
        if case .ready = state, !userInitiated { return }
        let known: Release? = if case .available(let release) = state { release } else { nil }
        state = .checking

        do {
            let check = try await Self.findUpdate(in: repository, currentVersion: currentVersion, known: known)
            Preferences.shared.lastUpdateCheck = Date()
            guard case .available(let release) = check else {
                Preferences.shared.foundVersion = nil
                state = .upToDate
                return
            }
            Preferences.shared.foundVersion = release.version
            state = .available(release)
            if release != known { ActivityLog.shared.add("arrow.down.circle", "Update \(release.version) available") }
        } catch {
            state = .failed((error as? UpdateError)?.message ?? error.localizedDescription)
        }
    }

    /// Asks GitHub's normal website for the latest version, and its API only about a newer one.
    /// The API allows 60 requests an hour per internet address, shared with everything else
    /// using that address, so routine checks stay off it. If it refuses, the update is still
    /// offered, without its notes. `known` is the update an earlier check already found.
    static func findUpdate(in repository: String, currentVersion: String, known: Release? = nil,
                           session: URLSession = .shared) async throws -> ReleaseCheck {
        var page = URLRequest(url: URL(string: "https://github.com/\(repository)/releases/latest")!,
                              cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 20)
        page.httpMethod = "HEAD"
        page.setValue("Clearlock/\(currentVersion)", forHTTPHeaderField: "User-Agent")
        let pageResponse = try await session.data(for: page).1 as? HTTPURLResponse
        if let failure = checkFailure(pageResponse) { throw UpdateError(failure.message(repository: repository)) }
        guard let version = latestVersion(from: pageResponse?.url) else {
            throw UpdateError(CheckFailure.noReleases.message(repository: repository))
        }
        guard isVersion(version, newerThan: currentVersion) else { return .upToDate }
        if let known, known.version == version { return .available(known) }

        var details = URLRequest(url: URL(string: "https://api.github.com/repos/\(repository)/releases/latest")!)
        details.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        details.setValue("Clearlock/\(currentVersion)", forHTTPHeaderField: "User-Agent")
        details.timeoutInterval = 20
        guard let (data, response) = try? await session.data(for: details),
              checkFailure(response as? HTTPURLResponse) == nil else {
            return .available(releaseWithoutDetails(version, repository: repository))
        }
        return try evaluate(data, currentVersion: currentVersion)
    }

    /// The version in the address "releases/latest" leads to ("…/releases/tag/v1.2.0"). Nil
    /// when it leads elsewhere, as it does for a repository without releases.
    static func latestVersion(from url: URL?) -> String? {
        (url?.path.firstMatch(of: #/\/releases\/tag\/[vV]?(\d+\.\d+\.\d+)$/#)).map { String($0.1) }
    }

    /// A release known only by its version. Its files always have the names `release.sh` gives them.
    static func releaseWithoutDetails(_ version: String, repository: String) -> Release {
        let releases = "https://github.com/\(repository)/releases"
        return Release(version: version, notes: "", page: URL(string: "\(releases)/tag/v\(version)")!,
                       asset: URL(string: "\(releases)/download/v\(version)/Clearlock-\(version).zip")!, size: 0)
    }

    // MARK: Download and verify

    func download(_ release: Release) async {
        state = .downloading(release)
        do {
            let app = Bundle.main.bundleURL
            // A replacement directory on the same volume lets the final swap be an atomic rename.
            let work = try FileManager.default.url(for: .itemReplacementDirectory, in: .userDomainMask,
                                                   appropriateFor: app, create: true)
            let (downloaded, _) = try await URLSession.shared.download(from: release.asset)
            let zip = work.appendingPathComponent("update.zip")
            try FileManager.default.moveItem(at: downloaded, to: zip)

            let extracted = work.appendingPathComponent("extracted")
            try await run("/usr/bin/ditto", ["-x", "-k", zip.path, extracted.path])
            guard let newApp = try FileManager.default.contentsOfDirectory(at: extracted, includingPropertiesForKeys: nil)
                .first(where: { $0.pathExtension == "app" }) else {
                throw UpdateError("The download doesn’t contain an app.")
            }
            try verify(newApp, expectedVersion: release.version)
            state = .ready(release, newApp)
            ActivityLog.shared.add("checkmark.seal", "Update \(release.version) downloaded and verified")
        } catch {
            state = .failed((error as? UpdateError)?.message ?? error.localizedDescription)
        }
    }

    enum ReleaseCheck: Equatable {
        case upToDate
        case available(Release)
    }

    /// Why GitHub didn't answer a check with a release.
    enum CheckFailure: Equatable {
        /// GitHub is refusing requests from this internet address for now. `resetsAt` is when it
        /// allows them again, if GitHub said.
        case rateLimited(resetsAt: Date?)
        /// The repository has no published release (or doesn't exist).
        case noReleases
        /// Any other refusal or server error.
        case unexpected(statusCode: Int)

        func message(repository: String) -> String {
            switch self {
            case .rateLimited(let resetsAt?) where resetsAt > Date():
                "GitHub is limiting update checks from this network. Try again after \(resetsAt.formatted(date: .omitted, time: .shortened))."
            case .rateLimited:
                "GitHub is limiting update checks from this network. Try again later."
            case .noReleases:
                "No releases found for \(repository)."
            case .unexpected(let code):
                "GitHub couldn’t answer the update check (error \(code)). Try again later."
            }
        }
    }

    /// Reads a response's status, from GitHub's website or its API: nil when it answered.
    /// A rate limit is a 429, or a 403 with no requests remaining or a Retry-After.
    static func checkFailure(_ response: HTTPURLResponse?) -> CheckFailure? {
        guard let response else { return .unexpected(statusCode: 0) }
        let code = response.statusCode
        if code == 200 { return nil }
        if code == 404 { return .noReleases }
        if code == 403 || code == 429 {
            let remaining = response.value(forHTTPHeaderField: "x-ratelimit-remaining")
            let retryAfter = response.value(forHTTPHeaderField: "retry-after").flatMap(TimeInterval.init)
            if code == 429 || remaining == "0" || retryAfter != nil {
                let reset = response.value(forHTTPHeaderField: "x-ratelimit-reset")
                    .flatMap(TimeInterval.init).map(Date.init(timeIntervalSince1970:))
                return .rateLimited(resetsAt: retryAfter.map { Date().addingTimeInterval($0) } ?? reset)
            }
        }
        return .unexpected(statusCode: code)
    }

    /// Reads the API's "latest release" response: a newer version (tag "v1.2.0" or "1.2.0")
    /// with a zipped Clearlock.app attached is an update; anything else isn't.
    static func evaluate(_ data: Data, currentVersion: String) throws -> ReleaseCheck {
        let payload = try JSONDecoder().decode(GitHubRelease.self, from: data)
        let version = payload.tagName.trimmingCharacters(in: CharacterSet(charactersIn: "vV"))
        guard isVersion(version, newerThan: currentVersion) else { return .upToDate }
        guard let asset = payload.assets.first(where: { $0.name.hasSuffix(".zip") && $0.name.localizedCaseInsensitiveContains("clearlock") }) else {
            throw UpdateError("Version \(version) has no downloadable app.")
        }
        return .available(Release(version: version, notes: payload.body ?? "", page: payload.htmlURL,
                                  asset: asset.downloadURL, size: asset.size))
    }

    func verify(_ app: URL, expectedVersion: String) throws {
        guard let bundle = Bundle(url: app), bundle.bundleIdentifier == Bundle.main.bundleIdentifier else {
            throw UpdateError("The downloaded app isn’t Clearlock.")
        }
        var selfCode: SecCode?
        var requirement: SecRequirement?
        var staticCode: SecStaticCode?
        guard SecCodeCopySelf([], &selfCode) == errSecSuccess, let selfCode,
              let selfStatic = Self.staticCode(for: selfCode),
              SecCodeCopyDesignatedRequirement(selfStatic, [], &requirement) == errSecSuccess, let requirement,
              SecStaticCodeCreateWithPath(app as CFURL, [], &staticCode) == errSecSuccess, let staticCode else {
            throw UpdateError("Couldn’t read code signatures.")
        }
        let flags = SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSStrictValidate | kSecCSCheckNestedCode)
        guard SecStaticCodeCheckValidity(staticCode, flags, requirement) == errSecSuccess else {
            throw UpdateError("The update isn’t signed with Clearlock’s certificate, so it wasn’t installed.")
        }
    }

    private static func staticCode(for code: SecCode) -> SecStaticCode? {
        var result: SecStaticCode?
        return SecCodeCopyStaticCode(code, [], &result) == errSecSuccess ? result : nil
    }

    // MARK: Install

    func installAndRelaunch() {
        guard case .ready(_, let newApp) = state else { return }
        guard Self.canInstall(isLocked: LockController.shared.isLocked) else { return }
        state = .installing
        do {
            let current = Bundle.main.bundleURL
            _ = try FileManager.default.replaceItemAt(current, withItemAt: newApp)
            let script = "while /bin/kill -0 \(getpid()) 2>/dev/null; do /bin/sleep 0.2; done; /usr/bin/open \"\(current.path)\""
            let relauncher = Process()
            relauncher.executableURL = URL(fileURLWithPath: "/bin/sh")
            relauncher.arguments = ["-c", script]
            try relauncher.run()
            NSApp.terminate(nil)
        } catch {
            state = .failed("Couldn’t replace the app. Make sure Clearlock is in a folder you can write to, like Applications.")
        }
    }

    /// Installing quits and relaunches Clearlock, so it never happens while locked.
    static func canInstall(isLocked: Bool) -> Bool { !isLocked }

    // MARK: Menu command

    /// "Check for Updates…" with native alerts for each outcome.
    func checkInteractively() async {
        await check(userInitiated: true)
        NSApp.activate()
        let alert = NSAlert()
        switch state {
        case .upToDate:
            alert.messageText = "You’re up to date"
            alert.informativeText = "Clearlock \(currentVersion) is the latest version."
            alert.runModal()
        case .available(let release), .ready(let release, _):
            let notes = await notesSinceInstalled(upTo: release)
            switch Self.updateAlert(release, notes: notes, currentVersion: currentVersion).runModal() {
            case .alertFirstButtonReturn:
                if case .available = state { await download(release) }
                if case .ready = state { installAndRelaunch() } else { await checkFailedAlert() }
            case .alertThirdButtonReturn:
                NSWorkspace.shared.open(release.page)
            default:
                break
            }
        case .failed:
            await checkFailedAlert()
        default:
            break
        }
    }

    /// The notes of every release the user missed, newest first. The new release's own when the
    /// others can't be read, so the window always opens.
    private func notesSinceInstalled(upTo release: Release) async -> [String] {
        guard let repository else { return [release.notes] }
        var request = URLRequest(url: URL(string: "https://api.github.com/repos/\(repository)/releases?per_page=50")!)
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        request.setValue("Clearlock/\(currentVersion)", forHTTPHeaderField: "User-Agent")
        request.timeoutInterval = 8
        guard let (data, response) = try? await URLSession.shared.data(for: request),
              Self.checkFailure(response as? HTTPURLResponse) == nil,
              let notes = try? Self.notes(in: data, after: currentVersion, upTo: release.version), !notes.isEmpty else {
            return [release.notes]
        }
        return notes
    }

    /// Reads GitHub's list of releases. Windows releases (tags "windows-v…"), drafts and
    /// pre-releases don't count.
    static func notes(in data: Data, after current: String, upTo newest: String) throws -> [String] {
        try JSONDecoder().decode([GitHubRelease].self, from: data)
            .filter { $0.draft != true && $0.prerelease != true }
            .compactMap { release in
                release.tagName.wholeMatch(of: #/[vV]?(\d+\.\d+\.\d+)/#).map { (version: String($0.1), notes: release.body ?? "") }
            }
            .filter { isVersion($0.version, newerThan: current) && !isVersion($0.version, newerThan: newest) }
            .sorted { isVersion($0.version, newerThan: $1.version) }
            .map(\.notes)
    }

    /// What the update brings and what to do about it. Releases without the two lists show
    /// their notes as they are.
    static func updateAlert(_ release: Release, notes: [String], currentVersion: String) -> NSAlert {
        let alert = NSAlert()
        let new = WhatsNew(notes: notes)
        alert.messageText = "What’s new in Clearlock \(release.version)"
        alert.informativeText = "You have \(currentVersion)."
        alert.accessoryView = new.isEmpty ? ReleaseNotes.view(release.notes) : new.view()
        if alert.accessoryView == nil { alert.messageText = "Clearlock \(release.version) is available" }
        alert.addButton(withTitle: "Install and Relaunch")
        alert.addButton(withTitle: "Later")
        alert.addButton(withTitle: "Release Notes")
        return alert
    }

    #if DEBUG
    /// Shows the update window with these notes, a "=====" line between releases; its buttons only close it.
    func debugShowUpdateWindow(notes: String) {
        let page = URL(string: "https://github.com/farhan2077/clearlock/releases")!
        let all = notes.components(separatedBy: "\n=====\n")
        let release = Release(version: "9.9.9", notes: all[0], page: page, asset: page, size: 0)
        NSApp.activate()
        Self.updateAlert(release, notes: all, currentVersion: currentVersion).runModal()
    }
    #endif

    private func checkFailedAlert() async {
        guard case .failed(let message) = state else { return }
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "Couldn’t update Clearlock"
        alert.informativeText = message
        alert.runModal()
    }

    // MARK: Helpers

    static func isVersion(_ a: String, newerThan b: String) -> Bool {
        a.compare(b, options: .numeric) == .orderedDescending
    }

    private func run(_ tool: String, _ arguments: [String]) async throws {
        let status: Int32 = await withCheckedContinuation { continuation in
            let process = Process()
            process.executableURL = URL(fileURLWithPath: tool)
            process.arguments = arguments
            process.terminationHandler = { continuation.resume(returning: $0.terminationStatus) }
            do { try process.run() } catch { continuation.resume(returning: -1) }
        }
        if status != 0 { throw UpdateError("Couldn’t unpack the update.") }
    }

    struct UpdateError: Error {
        let message: String
        init(_ message: String) { self.message = message }
    }

    private struct GitHubRelease: Decodable {
        struct Asset: Decodable {
            let name: String
            let size: Int
            let downloadURL: URL
            enum CodingKeys: String, CodingKey { case name, size, downloadURL = "browser_download_url" }
        }
        let tagName: String
        let body: String?
        let htmlURL: URL
        let assets: [Asset]
        let draft: Bool?
        let prerelease: Bool?
        enum CodingKeys: String, CodingKey { case draft, prerelease, tagName = "tag_name", body, htmlURL = "html_url", assets }
    }
}
