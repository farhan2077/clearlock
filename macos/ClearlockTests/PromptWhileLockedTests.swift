import AppKit
import LocalAuthentication
import Testing
@testable import Clearlock

/// What the pill does while a system prompt is open. Cards are built off-screen; nothing is
/// locked, no prompt is raised and real Touch ID never runs.
@Suite("A prompt opens while locked", .serialized)
struct PromptWhileLockedTests {
    private func makeCard(touchID: Bool = true) -> UnlockPanel {
        let card = UnlockPanel(controller: LockController.shared, options: .init(touchIDAvailable: touchID))
        card.alphaValue = 0
        card.present(on: NSScreen.main ?? NSScreen.screens[0])
        card.orderFrontRegardless()
        return card
    }

    private func close(_ card: UnlockPanel) {
        card.tearDown()
        card.orderOut(nil)
    }

    private func ownerKey(on card: UnlockPanel) -> NSEvent {
        NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0,
                         windowNumber: card.windowNumber, context: nil, characters: "a",
                         charactersIgnoringModifiers: "a", isARepeat: false, keyCode: 0)!
    }

    private func agentKey(from pid: Int64 = 4242) -> NSEvent {
        let event = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: true)!
        event.setIntegerValueField(.eventSourceUnixProcessID, value: pid)
        return NSEvent(cgEvent: event)!
    }

    @Test("After unlocking, an open prompt gets focus before the app in front; without one, that app does")
    func promptGetsFocusAfterUnlock() {
        #expect(LockController.focusAfterUnlock(openPrompt: 7, agentApp: 200) == 7)
        #expect(LockController.focusAfterUnlock(openPrompt: 7, agentApp: nil) == 7)
        #expect(LockController.focusAfterUnlock(openPrompt: nil, agentApp: 200) == 200)
        for prompt in ["com.apple.SecurityAgent", "com.apple.LocalAuthentication.UIAgent",
                       "com.apple.UserNotificationCenter"] {
            #expect(LockController.promptBundleIDs.contains(prompt))
        }
    }

    @Test("When a prompt takes Touch ID away, the pill asks for it again, but never without end")
    func asksForTouchIDAgain() {
        #expect(UnlockPanel.asksAgain(after: .systemCancel, cancellations: 1))
        #expect(UnlockPanel.asksAgain(after: .systemCancel, cancellations: 5))
        #expect(!UnlockPanel.asksAgain(after: .systemCancel, cancellations: 6))
        // Clearlock ended it itself, or Touch ID can't be used.
        #expect(!UnlockPanel.asksAgain(after: .invalidContext, cancellations: 1))
        #expect(!UnlockPanel.asksAgain(after: .appCancel, cancellations: 1))
        #expect(!UnlockPanel.asksAgain(after: .biometryNotAvailable, cancellations: 1))
        #expect(!UnlockPanel.asksAgain(after: nil, cancellations: 1))
    }

    @Test("A prompt taking Touch ID away leaves the fingerprint showing, and a double-click still opens the password field")
    func fingerprintAndPasswordBothStay() {
        let card = makeCard()
        defer { close(card) }
        card.handleTouchIDError(LAError(.systemCancel))
        #expect(!card.showsLockSymbol)
        #expect(!card.isPasswordVisible)
        card.revealPassword()
        #expect(card.isPasswordVisible)
        #expect(!card.showsLockSymbol)
    }

    @Test("Agents' key presses that reach the open password field never go into it; the owner's do")
    func agentKeysStayOut() {
        let shield = LockController.shared.shield
        let target = shield.automationKeyTarget
        var handedOff = 0
        shield.automationKeyTarget = { handedOff += 1; return nil } // count, and forward nowhere
        defer { shield.automationKeyTarget = target }
        let card = makeCard()
        defer { close(card) }
        card.revealPassword()

        card.sendEvent(agentKey())
        #expect(card.performKeyEquivalent(with: agentKey()))
        #expect(handedOff == 2)
        #expect(card.typedCharacterCount == 0)

        card.sendEvent(ownerKey(on: card))
        #expect(handedOff == 2)
        #expect(card.typedCharacterCount == 1)
    }
}
