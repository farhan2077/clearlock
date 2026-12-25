using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Clearlock;

/// <summary>
/// Blocks the keyboard and mouse while locked, with Windows' documented low-level hooks in
/// Clearlock's own process. They run on their own thread that does nothing else: Windows drops
/// a hook that answers too slowly, without saying so. The hooks exist only while locked.
/// </summary>
internal static unsafe class InputHook
{
    public const uint KeyMessage = PInvoke.WM_APP + 1, ClickMessage = PInvoke.WM_APP + 2, HoverMessage = PInvoke.WM_APP + 3;

    private const uint InjectedKey = 0x10, InjectedMouse = 0x01;
    private static readonly InputShield Shield = new();
    private static HWND receiver;
    private static int left, top, right, bottom;
    private static bool hovering;
    private static volatile bool pillTakesTyping;
    private static uint threadId;
    private static Thread? thread;
    private static int ownKeys, ownClicks, agentKeys, agentClicks;

    /// <summary>Presses and clicks in this lock: the owner's (blocked) and programs' (let through).</summary>
    public static (int OwnKeys, int OwnClicks, int AgentKeys, int AgentClicks) Counts => (Volatile.Read(ref ownKeys),
        Volatile.Read(ref ownClicks), Volatile.Read(ref agentKeys), Volatile.Read(ref agentClicks));

    /// <summary>Whether the pill was clicked, so programs' typing goes to it too.</summary>
    public static bool PillTakesTyping { set => pillTakesTyping = value; }

    // Windows' own Hello window, while it's open.
    private static nint hello;
    private static volatile RECTBox? helloArea;
    private sealed record RECTBox(PixelRect Area);

    /// <summary>Lets the owner's typing and clicks reach this window too, or none when zero.</summary>
    public static void AllowHello(HWND window, PixelRect area)
    {
        helloArea = window.IsNull ? null : new RECTBox(area);
        Volatile.Write(ref hello, (nint)window.Value);
    }

    /// <summary>Where clicks count, in pixels.</summary>
    public static PixelRect PillArea
    {
        set
        {
            Volatile.Write(ref left, value.Left); Volatile.Write(ref top, value.Top);
            Volatile.Write(ref right, value.Right); Volatile.Write(ref bottom, value.Bottom);
        }
    }

    /// <summary>Returns whether both hooks really started. Without them there's no lock.</summary>
    public static bool Start(HWND messageReceiver)
    {
        if (thread != null) return true;
        receiver = messageReceiver;
        ownKeys = ownClicks = agentKeys = agentClicks = 0;
        hovering = pillTakesTyping = false;
        AllowHello(default, default);
        Shield.Reset(key => PInvoke.GetAsyncKeyState(key) < 0);
        using var ready = new ManualResetEventSlim();
        var started = false;
        thread = new Thread(() =>
        {
            threadId = PInvoke.GetCurrentThreadId();
            // Makes this thread's message queue, so Stop can always reach it.
            PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
            var module = PInvoke.GetModuleHandle((PCWSTR)null);
            var keyboard = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, &OnKey, (HINSTANCE)module, 0);
            var mouse = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, &OnMouse, (HINSTANCE)module, 0);
            started = !keyboard.IsNull && !mouse.IsNull;
            var run = started;
            ready.Set();
            MSG message;
            while (run && PInvoke.GetMessage(&message, default, 0, 0) > 0) { }
            if (!keyboard.IsNull) PInvoke.UnhookWindowsHookEx(keyboard);
            if (!mouse.IsNull) PInvoke.UnhookWindowsHookEx(mouse);
        }, 256 * 1024) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Input hook" };
        thread.Start();
        ready.Wait();
        if (!started) { thread.Join(); thread = null; }
        return started;
    }

    public static void Stop()
    {
        if (thread == null) return;
        PInvoke.PostThreadMessage(threadId, PInvoke.WM_QUIT, default, default);
        thread.Join();
        thread = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT OnKey(int code, WPARAM w, LPARAM l)
    {
        if (code >= 0)
        {
            var key = (KBDLLHOOKSTRUCT*)l.Value;
            var flags = (uint)key->flags;
            var down = (uint)w.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
            var injected = (flags & InjectedKey) != 0;
            var decision = Shield.Decide(down ? InputKind.KeyDown : InputKind.KeyUp, injected, (int)key->vkCode, false, pillTakesTyping,
                helloFocused: Volatile.Read(ref hello) is var window and not 0 && (nint)PInvoke.GetForegroundWindow().Value == window);
            if (down) Interlocked.Increment(ref injected ? ref agentKeys : ref ownKeys);
            var toggle = (VIRTUAL_KEY)key->vkCode is VIRTUAL_KEY.VK_CAPITAL or VIRTUAL_KEY.VK_NUMLOCK;
            // Caps Lock pressed in an app counts for the pill too, but isn't typing.
            if (decision == InputDecision.GiveToPill || (toggle && decision == InputDecision.Pass))
                PInvoke.PostMessage(receiver, KeyMessage, new WPARAM(key->vkCode),
                    new LPARAM((nint)((key->scanCode & 0xFFFF) | (down ? 1u << 16 : 0) | (decision == InputDecision.Pass ? 1u << 18 : 0))));
            if (decision != InputDecision.Pass) return new LRESULT(1);
        }
        return PInvoke.CallNextHookEx(default, code, w, l);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT OnMouse(int code, WPARAM w, LPARAM l)
    {
        if (code >= 0)
        {
            var mouse = (MSLLHOOKSTRUCT*)l.Value;
            var injected = (mouse->flags & InjectedMouse) != 0;
            int x = mouse->pt.X, y = mouse->pt.Y;
            var over = x >= Volatile.Read(ref left) && x < Volatile.Read(ref right)
                && y >= Volatile.Read(ref top) && y < Volatile.Read(ref bottom);
            var (kind, button) = (uint)w.Value switch
            {
                PInvoke.WM_MOUSEMOVE => (InputKind.PointerMove, 0),
                PInvoke.WM_LBUTTONDOWN => (InputKind.ButtonDown, 0),
                PInvoke.WM_LBUTTONUP => (InputKind.ButtonUp, 0),
                PInvoke.WM_RBUTTONDOWN => (InputKind.ButtonDown, 1),
                PInvoke.WM_RBUTTONUP => (InputKind.ButtonUp, 1),
                PInvoke.WM_MBUTTONDOWN => (InputKind.ButtonDown, 2),
                PInvoke.WM_MBUTTONUP => (InputKind.ButtonUp, 2),
                PInvoke.WM_XBUTTONDOWN => (InputKind.ButtonDown, 2 + (int)(mouse->mouseData >> 16)),
                PInvoke.WM_XBUTTONUP => (InputKind.ButtonUp, 2 + (int)(mouse->mouseData >> 16)),
                _ => (InputKind.Wheel, 0),
            };
            if (kind == InputKind.PointerMove && over != hovering)
            {
                hovering = over;
                PInvoke.PostMessage(receiver, HoverMessage, new WPARAM(over ? 1u : 0u), default);
            }
            var decision = Shield.Decide(kind, injected, button, over, pillTakesTyping,
                overHello: helloArea is { } box && box.Area.Contains(x, y));
            if (kind == InputKind.ButtonDown) Interlocked.Increment(ref injected ? ref agentClicks : ref ownClicks);
            if (decision == InputDecision.GiveToPill && button == 0)
                PInvoke.PostMessage(receiver, ClickMessage, new WPARAM(mouse->time), new LPARAM((y << 16) | (x & 0xFFFF)));
            if (decision != InputDecision.Pass) return new LRESULT(1);
        }
        return PInvoke.CallNextHookEx(default, code, w, l);
    }
}
