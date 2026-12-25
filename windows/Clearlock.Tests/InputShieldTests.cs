using Clearlock.Core;

namespace Clearlock.Tests;

[TestClass]
public class InputShieldTests
{
    private readonly InputShield shield = new();

    private InputDecision Decide(InputKind kind, bool injected, int code, bool overPill, bool clicked = false,
        bool helloFocused = false, bool overHello = false) =>
        shield.Decide(kind, injected, code, overPill, clicked, helloFocused, overHello);

    [TestMethod]
    public void Agents_get_through_everywhere_but_on_the_pill()
    {
        foreach (var kind in Enum.GetValues<InputKind>())
            Assert.AreEqual(InputDecision.Pass, Decide(kind, true, 1, false), $"{kind}");
        // Being near the pill doesn't matter for anything but a click.
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyDown, true, 'A', true));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.Wheel, true, 0, true));
    }

    [TestMethod]
    public void A_shared_mouse_can_click_the_pill()
    {
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.ButtonDown, true, 0, true));
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.ButtonUp, true, 0, false));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.ButtonDown, true, 0, false));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.ButtonUp, true, 0, false));
    }

    [TestMethod]
    public void After_a_click_on_the_pill_a_shared_keyboard_types_in_it()
    {
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyDown, true, 'A', false, clicked: true));
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyUp, true, 'A', false, clicked: true));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyDown, true, 'A', false));
    }

    [TestMethod]
    public void No_key_stays_stuck_when_the_pill_starts_or_stops_taking_typing()
    {
        // Down in the app, up after the click: the app gets the release.
        Decide(InputKind.KeyDown, true, 'A', false);
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyUp, true, 'A', false, clicked: true));
        // Down in the pill, up once it stopped: the app never sees a release without a press.
        Decide(InputKind.KeyDown, true, 'B', false, clicked: true);
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyUp, true, 'B', false));
    }

    [TestMethod]
    public void Typing_goes_to_the_pill_and_nowhere_else()
    {
        for (var key = 1; key < 256; key++)
        {
            Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyDown, false, key, false));
            Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyUp, false, key, false));
        }
    }

    [TestMethod]
    public void Keys_held_since_before_the_lock_are_released_for_the_apps()
    {
        // Ctrl is still down from Ctrl+Shift+L.
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyUp, false, 0xA2, false));
        // Pressed again while locked, it's the pill's.
        Decide(InputKind.KeyDown, false, 0xA2, false);
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyUp, false, 0xA2, false));
    }

    [TestMethod]
    public void Holding_the_shortcut_too_long_types_nothing()
    {
        shield.Reset(key => key == 'L');
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.KeyDown, false, 'L', false)); // repeats
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyUp, false, 'L', false)); // let go
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyDown, false, 'L', false)); // typed
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyDown, false, 'A', false));
    }

    [TestMethod]
    public void An_agents_key_doesnt_change_what_happens_to_the_owners()
    {
        Decide(InputKind.KeyDown, false, 0x41, false);
        Decide(InputKind.KeyUp, true, 0x41, false);
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyUp, false, 0x41, false));
    }

    [TestMethod]
    public void Clicks_count_only_on_the_pill()
    {
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.ButtonDown, false, 0, false));
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.ButtonUp, false, 0, false));
        Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.ButtonDown, false, 0, true));
        // The release is never an app's, even off the pill.
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.ButtonUp, false, 0, false));
    }

    [TestMethod]
    public void A_drag_in_progress_when_locking_can_end()
    {
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.ButtonUp, false, 0, false));
    }

    [TestMethod]
    public void Scrolling_is_blocked_and_the_pointer_still_moves()
    {
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.Wheel, false, 0, true));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.PointerMove, false, 0, false));
    }

    [TestMethod]
    public void A_PIN_can_be_typed_in_the_Hello_window_only_while_it_has_the_keyboard()
    {
        foreach (var key in new[] { '0', '9', 'A', 'Z', 0x60, 0x08, 0x0D, 0x1B, 0xA0 })
        {
            Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyDown, false, key, false, helloFocused: true));
            Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyUp, false, key, false, helloFocused: true));
            Assert.AreEqual(InputDecision.GiveToPill, Decide(InputKind.KeyDown, false, key, false));
            Decide(InputKind.KeyUp, false, key, false);
        }
    }

    [TestMethod]
    public void Nothing_can_leave_the_Hello_window_by_keyboard()
    {
        // Windows keys, menu key, Ctrl, Alt, function keys, media, volume and launch keys.
        int[] keys = [0x5B, 0x5C, 0x5D, 0x11, 0x12, 0xA2, 0xA3, 0xA4, 0xA5, 0x2C, .. Enumerable.Range(0x70, 24), .. Enumerable.Range(0xA6, 18)];
        foreach (var key in keys)
            Assert.AreNotEqual(InputDecision.Pass, Decide(InputKind.KeyDown, false, key, false, helloFocused: true), $"{key:X}");
    }

    [TestMethod]
    public void The_Hello_window_can_be_clicked_and_nothing_around_it()
    {
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.ButtonDown, false, 0, false, overHello: true));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.ButtonUp, false, 0, false, overHello: true));
        Assert.AreEqual(InputDecision.Block, Decide(InputKind.ButtonDown, false, 0, false, helloFocused: true));
    }

    [TestMethod]
    public void A_new_lock_starts_clean()
    {
        Decide(InputKind.KeyDown, false, 0x41, false);
        Decide(InputKind.ButtonDown, false, 1, false);
        shield.Reset();
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.KeyUp, false, 0x41, false));
        Assert.AreEqual(InputDecision.Pass, Decide(InputKind.ButtonUp, false, 1, false));
    }
}
