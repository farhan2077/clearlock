import AppKit

/// Turns a GitHub release's Markdown notes into formatted text for the update window. Handles
/// what release notes use: headings, bullet lists, paragraphs, bold, italics, code and links.
enum ReleaseNotes {
    private static let bodySize = NSFont.smallSystemFontSize + 1

    static func attributed(_ markdown: String) -> NSAttributedString {
        let result = NSMutableAttributedString()
        for block in blocks(markdown) {
            if result.length > 0 { result.append(NSAttributedString(string: "\n")) }
            result.append(line(for: block, isFirst: result.length == 0))
        }
        return result
    }

    // MARK: Blocks

    enum Block: Equatable {
        case heading(String)
        case bullet(String, level: Int)
        case paragraph(String)
    }

    /// One block per line, without blank lines and GitHub's hidden HTML comments.
    static func blocks(_ markdown: String) -> [Block] {
        markdown
            .replacing(#/<!--[\s\S]*?-->/#, with: "")
            .split(whereSeparator: \.isNewline)
            .compactMap { raw in
                let text = raw.trimmingCharacters(in: .whitespaces)
                if text.isEmpty { return nil }
                if let heading = text.wholeMatch(of: #/#{1,6}\s+(.+?)\s*#*/#) { return .heading(String(heading.1)) }
                if let bullet = text.wholeMatch(of: #/[*+\-]\s+(.+)/#) {
                    return .bullet(String(bullet.1), level: raw.prefix { $0 == " " }.count / 2)
                }
                return .paragraph(text)
            }
    }

    private static func line(for block: Block, isFirst: Bool) -> NSAttributedString {
        let style = NSMutableParagraphStyle()
        switch block {
        case .heading(let text):
            style.paragraphSpacingBefore = isFirst ? 0 : 10
            style.paragraphSpacing = 3
            return inline(text, size: bodySize + 1, bold: true, style: style)
        case .bullet(let text, let level):
            // The text hangs beside the bullet, wrapped lines included.
            let indent = CGFloat(level) * 14
            style.firstLineHeadIndent = indent
            style.headIndent = indent + 14
            style.tabStops = [NSTextTab(textAlignment: .left, location: indent + 14)]
            style.paragraphSpacing = 3
            let line = NSMutableAttributedString(string: "•\t", attributes: attributes(size: bodySize, bold: false, style: style))
            line.append(inline(text, size: bodySize, bold: false, style: style))
            return line
        case .paragraph(let text):
            style.paragraphSpacingBefore = isFirst ? 0 : 8
            return inline(text, size: bodySize, bold: false, style: style)
        }
    }

    // MARK: Inline text

    private static func attributes(size: CGFloat, bold: Bool, color: NSColor = .labelColor, style: NSParagraphStyle) -> [NSAttributedString.Key: Any] {
        [.font: NSFont.systemFont(ofSize: size, weight: bold ? .semibold : .regular),
         .foregroundColor: color, .paragraphStyle: style]
    }

    static func inline(_ text: String, size: CGFloat, bold: Bool = false, color: NSColor = .labelColor,
                       style: NSParagraphStyle = .default) -> NSAttributedString {
        let options = AttributedString.MarkdownParsingOptions(interpretedSyntax: .inlineOnlyPreservingWhitespace,
                                                             failurePolicy: .returnPartiallyParsedIfPossible)
        let parsed = (try? AttributedString(markdown: shorteningLinks(text), options: options)) ?? AttributedString(text)
        let result = NSMutableAttributedString()
        for run in parsed.runs {
            let intent = run.inlinePresentationIntent ?? []
            var attributes = attributes(size: size, bold: bold || intent.contains(.stronglyEmphasized), color: color, style: style)
            if intent.contains(.code) { attributes[.font] = NSFont.monospacedSystemFont(ofSize: size - 1, weight: .regular) }
            if intent.contains(.emphasized), let font = attributes[.font] as? NSFont {
                attributes[.font] = NSFontManager.shared.convert(font, toHaveTrait: .italicFontMask)
            }
            // Web links only, so notes can never open a file or another app.
            if let link = run.link, link.scheme == "https" { attributes[.link] = link }
            result.append(NSAttributedString(string: String(parsed[run.range].characters), attributes: attributes))
        }
        return result
    }

    /// Makes bare addresses clickable and shortens GitHub's like its own site does:
    /// …/pull/1 becomes #1 and …/compare/v1.0.5...v1.0.6 becomes v1.0.5...v1.0.6.
    static func shorteningLinks(_ text: String) -> String {
        text.replacing(#/(^|\s)(https://[^\s<>()\[\]]+)/#) { match in
            let address = String(match.2)
            var name = address
            if let number = address.firstMatch(of: #/^https://github\.com/[^/]+/[^/]+/(?:pull|issues)/(\d+)$/#) {
                name = "#\(number.1)"
            } else if let range = address.firstMatch(of: #/^https://github\.com/[^/]+/[^/]+/compare/([^/]+)$/#) {
                name = String(range.1)
            }
            return "\(match.1)[\(name)](\(address))"
        }
    }

    // MARK: View

    /// An alert focuses the first view it can as it opens, and AppKit then scrolls to the middle
    /// of that view, so long notes opened partway down. Text can still be selected with the mouse.
    private final class NotesTextView: NSTextView {
        override var canBecomeKeyView: Bool { false }
    }

    /// The notes for the update window: as tall as they need, scrolling when they're long.
    static func view(_ markdown: String, width: CGFloat = 340, maxHeight: CGFloat = 220) -> NSView? {
        let text = attributed(markdown)
        guard text.length > 0 else { return nil }
        let textView = NotesTextView(frame: NSRect(x: 0, y: 0, width: width, height: 10))
        textView.isEditable = false
        textView.drawsBackground = false
        textView.textContainerInset = NSSize(width: 0, height: 2)
        textView.textStorage?.setAttributedString(text)
        if let container = textView.textContainer { textView.layoutManager?.ensureLayout(for: container) }
        textView.sizeToFit()

        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: width, height: min(textView.frame.height, maxHeight)))
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = textView.frame.height > maxHeight
        scroll.documentView = textView
        return scroll
    }
}
