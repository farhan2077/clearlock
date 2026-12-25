namespace Clearlock;

/// <summary>
/// Turns blocked key presses into characters with the keyboard layout in use. Blocked keys
/// never reach Windows' own key state, so Shift, Caps Lock and the rest are tracked here.
/// </summary>
internal sealed class KeyTranslator
{
    private readonly byte[] state = new byte[256];

    public KeyTranslator()
    {
        foreach (var key in new[] { VIRTUAL_KEY.VK_CAPITAL, VIRTUAL_KEY.VK_NUMLOCK })
            state[(int)key] = (byte)(PInvoke.GetKeyState((int)key) & 1);
    }

    private bool Down(VIRTUAL_KEY key) => (state[(int)key] & 0x80) != 0;

    /// <summary>Returns what the key means to the pill; characters go in <paramref name="text"/>.</summary>
    public unsafe PillKey Translate(uint key, nint details, Span<char> text, out int length)
    {
        length = 0;
        if (key is 0 or > 255) return PillKey.Other;
        var scan = (uint)(details & 0xFFFF);
        var down = (details & (1 << 16)) != 0;
        // Programs can send Shift, Ctrl and Alt without saying which side; those count as the left one.
        Track((VIRTUAL_KEY)key switch
        {
            VIRTUAL_KEY.VK_SHIFT => VIRTUAL_KEY.VK_LSHIFT,
            VIRTUAL_KEY.VK_CONTROL => VIRTUAL_KEY.VK_LCONTROL,
            VIRTUAL_KEY.VK_MENU => VIRTUAL_KEY.VK_LMENU,
            var other => other,
        }, down);
        if (!down) return PillKey.Other;
        var control = Down(VIRTUAL_KEY.VK_CONTROL) && !Down(VIRTUAL_KEY.VK_MENU);
        switch ((VIRTUAL_KEY)key)
        {
            // A character sent as itself, not as a key. The scan code is the character.
            case VIRTUAL_KEY.VK_PACKET:
                text[0] = (char)scan;
                length = 1;
                return scan == '\r' ? PillKey.Return : PillKey.Character;
            case VIRTUAL_KEY.VK_RETURN: return PillKey.Return;
            case VIRTUAL_KEY.VK_ESCAPE: return PillKey.Escape;
            case VIRTUAL_KEY.VK_BACK: return control ? PillKey.ClearAll : PillKey.Backspace;
            case VIRTUAL_KEY.VK_A when control: return PillKey.SelectAll;
        }
        // Shortcuts aren't text. AltGr is Ctrl+Alt, and does type characters.
        if (control || Down(VIRTUAL_KEY.VK_LWIN) || Down(VIRTUAL_KEY.VK_RWIN)
            || (Down(VIRTUAL_KEY.VK_MENU) && !Down(VIRTUAL_KEY.VK_CONTROL))) return PillKey.Other;
        var layout = PInvoke.GetKeyboardLayout(PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), null));
        fixed (byte* keys = state)
        fixed (char* buffer = text)
            length = PInvoke.ToUnicodeEx(key, scan, keys, buffer, text.Length, 0, layout);
        // Negative means an accent waiting for its letter.
        length = Math.Max(length, 0);
        return length > 0 ? PillKey.Character : PillKey.Other;
    }

    private void Track(VIRTUAL_KEY key, bool down)
    {
        ref var held = ref state[(int)key];
        // Toggles flip on the first press, not while the key repeats.
        if (down && (held & 0x80) == 0 && (key is VIRTUAL_KEY.VK_CAPITAL or VIRTUAL_KEY.VK_NUMLOCK)) held ^= 1;
        held = (byte)(down ? held | 0x80 : held & 0x7F);
        Combine(VIRTUAL_KEY.VK_SHIFT, VIRTUAL_KEY.VK_LSHIFT, VIRTUAL_KEY.VK_RSHIFT);
        Combine(VIRTUAL_KEY.VK_CONTROL, VIRTUAL_KEY.VK_LCONTROL, VIRTUAL_KEY.VK_RCONTROL);
        Combine(VIRTUAL_KEY.VK_MENU, VIRTUAL_KEY.VK_LMENU, VIRTUAL_KEY.VK_RMENU);
    }

    private void Combine(VIRTUAL_KEY either, VIRTUAL_KEY one, VIRTUAL_KEY other) =>
        state[(int)either] = (byte)(Down(one) || Down(other) ? 0x80 : 0);
}
