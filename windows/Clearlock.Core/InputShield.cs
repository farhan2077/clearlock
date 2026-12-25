namespace Clearlock.Core;

public enum InputKind { KeyDown, KeyUp, PointerMove, ButtonDown, ButtonUp, Wheel }

public enum InputDecision
{
    /// <summary>Let it reach the app it was meant for.</summary>
    Pass,
    /// <summary>Drop it.</summary>
    Block,
    /// <summary>Drop it for everyone else and hand it to the unlock pill.</summary>
    GiveToPill,
}

/// <summary>
/// Decides what happens to each keyboard and mouse event while locked. It runs inside
/// Windows' input path, so it never allocates or waits. Used from the hook thread only.
/// </summary>
public sealed class InputShield
{
    // What was taken from the apps, so its release is taken too. Kept apart for the owner's
    // hands and for programs, which can press the same key at the same time.
    private readonly bool[] ownKeys = new bool[256], programKeys = new bool[256];
    private int ownButtons, programButtons;
    // Keys already down when the lock started. Until they're let go, their repeats are nobody's.
    private readonly bool[] heldBefore = new bool[256];

    /// <param name="injected">Windows marks input sent by a program as injected. That's an agent,
    /// or the owner on another computer through keyboard sharing (Deskflow); nothing tells them apart.</param>
    /// <param name="code">The virtual key, or the button number for mouse buttons.</param>
    /// <param name="overPill">Whether the pointer is on the pill.</param>
    /// <param name="pillTakesTyping">Whether the pill was clicked, so all typing is meant for it.</param>
    /// <param name="helloFocused">Whether Windows' own Hello window has the keyboard.</param>
    /// <param name="overHello">Whether the pointer is on that window.</param>
    public InputDecision Decide(InputKind kind, bool injected, int code, bool overPill, bool pillTakesTyping,
        bool helloFocused = false, bool overHello = false)
    {
        var keys = injected ? programKeys : ownKeys;
        ref var buttons = ref injected ? ref programButtons : ref ownButtons;
        code &= 0xFF;
        switch (kind)
        {
            case InputKind.KeyDown:
                // Programs' typing goes to their app, unless the pill was clicked.
                if (injected && !pillTakesTyping) return InputDecision.Pass;
                // Holding Ctrl+Shift+L a moment too long mustn't type an L in the password field.
                if (!injected && heldBefore[code]) return InputDecision.Block;
                if (!injected && helloFocused && TypesInHello(code)) return InputDecision.Pass;
                keys[code] = true;
                return InputDecision.GiveToPill;
            case InputKind.KeyUp:
                if (!injected) heldBefore[code] = false;
                // A key held since before the lock (the shortcut's own Ctrl, Shift and L) has to
                // be released for the apps too, or it stays stuck down for the agents.
                if (!keys[code]) return InputDecision.Pass;
                keys[code] = false;
                return InputDecision.GiveToPill;
            case InputKind.ButtonDown:
                if (overHello || (injected && !overPill)) return InputDecision.Pass;
                buttons |= 1 << (code & 31);
                return overPill ? InputDecision.GiveToPill : InputDecision.Block;
            case InputKind.ButtonUp:
                var bit = 1 << (code & 31);
                if ((buttons & bit) == 0) return InputDecision.Pass;
                buttons &= ~bit;
                return InputDecision.Block;
            case InputKind.PointerMove:
                return InputDecision.Pass;
            default:
                return injected ? InputDecision.Pass : InputDecision.Block;
        }
    }

    /// <summary>
    /// The keys the owner can use in the Hello window: what a PIN or password is typed and
    /// corrected with. Never Ctrl, Alt, the Windows key, function or media keys, so nothing
    /// can switch apps or open anything from there.
    /// </summary>
    public static bool TypesInHello(int key) => key is
        0x08 or 0x09 or 0x0D or 0x1B or 0x20 // Backspace, Tab, Enter, Escape, Space
        or 0x10 or 0xA0 or 0xA1 or 0x14 or 0x90 // Shift, Caps Lock, Num Lock
        or (>= 0x23 and <= 0x28) or 0x2E // End, Home, arrows, Delete
        or (>= 0x30 and <= 0x39) or (>= 0x41 and <= 0x5A) // digits and letters
        or (>= 0x60 and <= 0x6F) // number pad
        or (>= 0xBA and <= 0xC0) or (>= 0xDB and <= 0xDF) or 0xE2; // punctuation

    /// <param name="isDown">Whether a key is down as the lock starts.</param>
    public void Reset(Func<int, bool>? isDown = null)
    {
        for (var key = 0; key < 256; key++) heldBefore[key] = isDown?.Invoke(key) ?? false;
        Array.Clear(ownKeys);
        Array.Clear(programKeys);
        ownButtons = programButtons = 0;
    }
}
