import AppKit
import Testing
@testable import Clearlock

@Suite("What's new in the update window")
struct WhatsNewTests {
    private let newest = """
    ## New features
    * **See updates at a glance.** A dot on the icon.
    * Plain feature

    ## Fixes and improvements
    * Newest fix

    ## What's Changed
    * Some code change by @someone in https://github.com/farhan2077/clearlock/pull/9

    **Full Changelog**: https://github.com/farhan2077/clearlock/compare/v1.1.0...v1.2.0
    """
    private let older = "## Fixes and Improvements\n- Older fix\n\n**Full Changelog**: https://github.com/a/b/compare/v1...v2"

    @Test("Features and fixes are collected from every release, newest first, without GitHub's own list")
    func collects() {
        let new = WhatsNew(notes: [newest, older])
        #expect(new.features == [.init(title: "See updates at a glance", detail: "A dot on the icon."),
                                 .init(title: nil, detail: "Plain feature")])
        #expect(new.fixes == [.init(title: nil, detail: "Newest fix"), .init(title: nil, detail: "Older fix")])
    }

    @Test("Notes without either list have nothing to collect")
    func noLists() {
        #expect(WhatsNew(notes: ["## What's Changed\n* A change", ""]).isEmpty)
        #expect(!WhatsNew(notes: [older]).isEmpty)
    }

    private func releases(_ tags: [(tag: String, extra: String)]) -> Data {
        Data(("[" + tags.map {
            #"{"tag_name":"\#($0.tag)","body":"\#($0.tag)","html_url":"https://example.com","assets":[]\#($0.extra)}"#
        }.joined(separator: ",") + "]").utf8)
    }

    @Test("Only the Mac releases after the installed one, up to the offered one, count")
    func missedReleases() throws {
        let data = releases([("v1.0.9", ""), ("v1.0.11", ""), ("windows-v1.0.10", ""), ("v1.0.10", ""), ("v1.0.8", ""),
                             ("v1.0.12", ""), ("v1.0.7", #","draft":true"#), ("v1.0.6", #","prerelease":true"#), ("v1.0.5", "")])
        #expect(try Updater.notes(in: data, after: "1.0.5", upTo: "1.0.11") == ["v1.0.11", "v1.0.10", "v1.0.9", "v1.0.8"])
        #expect(try Updater.notes(in: data, after: "1.0.10", upTo: "1.0.11") == ["v1.0.11"])
    }

    private func release(notes: String) -> Updater.Release {
        let url = URL(string: "https://example.com")!
        return .init(version: "1.2.0", notes: notes, page: url, asset: url, size: 0)
    }

    private func labels(in view: NSView?) -> [String] {
        guard let view else { return [] }
        return ((view as? NSTextField).map { [$0.stringValue] } ?? []) + view.subviews.flatMap { labels(in: $0) }
    }

    @Test("The update window lists what's new; without the lists it shows the release's own notes")
    func alertContent() {
        let listed = Updater.updateAlert(release(notes: newest), notes: [newest, older], currentVersion: "1.0.0")
        let text = labels(in: listed.accessoryView)
        #expect(text.contains("See updates at a glance") && text.contains("A dot on the icon."))
        #expect(text.contains { $0.contains("Older fix") })
        #expect(!text.contains { $0.contains("Some code change") || $0.contains("Full Changelog") })

        let plain = Updater.updateAlert(release(notes: "* A change"), notes: ["* A change"], currentVersion: "1.0.0")
        #expect(((plain.accessoryView as? NSScrollView)?.documentView as? NSTextView)?.string.contains("A change") == true)
        #expect(Updater.updateAlert(release(notes: ""), notes: [""], currentVersion: "1.0.0").accessoryView == nil)
    }

    @Test("A long list scrolls from its first line, with a scroll bar that stays visible beside the text; a short one takes only the room it needs")
    func viewSize() {
        let long = WhatsNew(notes: ["## New features\n" + (1...40).map { "* **Feature \($0).** Detail" }.joined(separator: "\n")])
            .view(maxHeight: 260)
        #expect(long.frame.height == 260 && long.hasVerticalScroller)
        #expect(long.documentView?.isFlipped == true && long.contentView.bounds.origin.y == 0)
        #expect(long.scrollerStyle == .legacy && !long.autohidesScrollers)
        #expect((long.documentView?.frame.width ?? 0) <= long.contentSize.width)
        let short = WhatsNew(notes: ["## New features\n* One"]).view(maxHeight: 260)
        #expect(short.frame.height > 20 && short.frame.height < 80 && !short.hasVerticalScroller)
    }
}
