import AppKit

/// What an update brings, read from the "New features" and "Fixes and improvements" lists in the
/// notes of every release since the installed one. The rest of the notes (GitHub's own list of
/// code changes and contributors) is left out.
struct WhatsNew: Equatable {
    /// "**Title.** Detail" in the notes; the title is optional.
    struct Item: Equatable {
        var title: String?
        var detail: String
    }

    var features: [Item] = []
    var fixes: [Item] = []

    var isEmpty: Bool { features.isEmpty && fixes.isEmpty }

    /// Pass the newest release's notes first.
    init(notes: [String]) {
        for note in notes {
            var section: WritableKeyPath<WhatsNew, [Item]>?
            for block in ReleaseNotes.blocks(note) {
                switch block {
                case .heading(let text):
                    section = switch text.lowercased() {
                    case "new features": \.features
                    case "fixes and improvements": \.fixes
                    default: nil
                    }
                case .bullet(let text, _):
                    if let section { self[keyPath: section].append(Self.item(text)) }
                case .paragraph:
                    break // GitHub ends the notes with a "Full Changelog" line
                }
            }
        }
    }

    static func item(_ text: String) -> Item {
        guard let match = text.wholeMatch(of: #/\*\*(.+?)\*\*[.:]?\s*(.*)/#) else { return Item(title: nil, detail: text) }
        return Item(title: String(match.1).trimmingCharacters(in: CharacterSet(charactersIn: ".: ")), detail: String(match.2))
    }

    // MARK: View

    /// Starts at the top, so a long list opens at its first line.
    private final class TopDownView: NSView {
        override var isFlipped: Bool { true }
    }

    /// The lists for the update window: as tall as they need, scrolling when they're long.
    func view(width: CGFloat = 340, maxHeight: CGFloat = 260) -> NSScrollView {
        var content = content(width: width)
        let scrolls = content.frame.height > maxHeight
        let scroll = NSScrollView()
        scroll.drawsBackground = false
        if scrolls {
            // Always visible, unlike the usual overlay bar: a list that happens to end at a whole
            // line would look complete. It takes its own room beside the text.
            scroll.scrollerStyle = .legacy
            scroll.autohidesScrollers = false
            scroll.hasVerticalScroller = true
            content = self.content(width: width - NSScroller.scrollerWidth(for: .regular, scrollerStyle: .legacy))
        }
        scroll.frame = NSRect(x: 0, y: 0, width: width, height: min(content.frame.height, maxHeight))
        scroll.documentView = content
        return scroll
    }

    private func content(width fullWidth: CGFloat) -> NSView {
        let inset: CGFloat = 6 // lines the text up with the alert's title
        let width = fullWidth - inset
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 8
        stack.translatesAutoresizingMaskIntoConstraints = false

        func add(_ view: NSView, spaceBelow: CGFloat? = nil) {
            stack.addArrangedSubview(view)
            view.widthAnchor.constraint(equalTo: stack.widthAnchor).isActive = true
            if let spaceBelow { stack.setCustomSpacing(spaceBelow, after: view) }
        }
        func heading(_ text: String, color: NSColor) {
            let label = Self.label(NSAttributedString(string: text), width: width)
            label.font = .systemFont(ofSize: NSFont.smallSystemFontSize, weight: .semibold)
            label.textColor = color
            label.setAccessibilityRole(.staticText)
            add(label, spaceBelow: 6)
        }

        if !features.isEmpty {
            heading("New features", color: .controlAccentColor)
            for item in features {
                if let title = item.title {
                    add(Self.label(ReleaseNotes.inline(title, size: 13, bold: true), width: width), spaceBelow: item.detail.isEmpty ? 10 : 1)
                }
                if !item.detail.isEmpty {
                    add(Self.label(ReleaseNotes.inline(item.detail, size: 12, color: item.title == nil ? .labelColor : .secondaryLabelColor),
                                   width: width), spaceBelow: 10)
                }
            }
        }
        if !features.isEmpty && !fixes.isEmpty {
            let line = NSBox()
            line.boxType = .separator
            add(line, spaceBelow: 10)
        }
        if !fixes.isEmpty {
            heading("Fixes and improvements", color: .secondaryLabelColor)
            for item in fixes {
                let text = [item.title.map { "**\($0).**" }, item.detail].compactMap(\.self).filter { !$0.isEmpty }.joined(separator: " ")
                let style = NSMutableParagraphStyle()
                style.headIndent = 12
                style.tabStops = [NSTextTab(textAlignment: .left, location: 12)]
                add(Self.label(ReleaseNotes.inline("•\t" + text, size: 12, style: style), width: width), spaceBelow: 5)
            }
        }

        let content = TopDownView()
        content.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.topAnchor.constraint(equalTo: content.topAnchor),
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: inset),
            stack.widthAnchor.constraint(equalToConstant: width),
        ])
        content.frame = NSRect(x: 0, y: 0, width: fullWidth, height: ceil(stack.fittingSize.height))
        return content
    }

    private static func label(_ text: NSAttributedString, width: CGFloat) -> NSTextField {
        let plain = NSMutableAttributedString(attributedString: text)
        plain.removeAttribute(.link, range: NSRange(location: 0, length: plain.length))
        let label = NSTextField(wrappingLabelWithString: "")
        label.attributedStringValue = plain
        label.isSelectable = false
        label.preferredMaxLayoutWidth = width
        return label
    }
}
