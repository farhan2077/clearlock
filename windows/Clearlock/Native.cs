using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Clearlock;

/// <summary>Window helpers. Every window shares one window procedure, which hands messages to
/// the object that owns the window.</summary>
internal abstract unsafe class NativeWindow
{
    private static readonly Dictionary<nint, NativeWindow> Windows = [];
    private static NativeWindow? creating;
    private static bool registered;
    private const string ClassName = "Clearlock.Window";

    public HWND Handle { get; private set; }

    protected void Create(WINDOW_EX_STYLE exStyle, WINDOW_STYLE style, PixelRect frame, string title)
    {
        var instance = PInvoke.GetModuleHandle((PCWSTR)null);
        fixed (char* name = ClassName, text = title)
        {
            if (!registered)
            {
                var c = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &WindowProc, hInstance = instance, lpszClassName = name,
                    hbrBackground = new HBRUSH(PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.BLACK_BRUSH).Value),
                };
                if (PInvoke.RegisterClassEx(&c) == 0) throw new System.ComponentModel.Win32Exception();
                registered = true;
            }
            creating = this;
            Handle = PInvoke.CreateWindowEx(exStyle, name, text, style, frame.Left, frame.Top, frame.Width, frame.Height,
                default, default, instance, null);
            creating = null;
        }
        if (Handle.IsNull) throw new System.ComponentModel.Win32Exception();
    }

    /// <summary>Returns null to let Windows handle the message.</summary>
    protected virtual LRESULT? OnMessage(uint message, WPARAM w, LPARAM l) => null;

    public void Destroy()
    {
        if (Handle.IsNull) return;
        var handle = Handle;
        Handle = default;
        Windows.Remove((nint)handle.Value);
        PInvoke.DestroyWindow(handle);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProc(HWND hwnd, uint message, WPARAM w, LPARAM l)
    {
        if (!Windows.TryGetValue((nint)hwnd.Value, out var window) && creating != null)
        {
            window = creating;
            window.Handle = hwnd;
            Windows[(nint)hwnd.Value] = window;
        }
        return window?.OnMessage(message, w, l) ?? PInvoke.DefWindowProc(hwnd, message, w, l);
    }
}

/// <summary>A window on top of everything that takes no focus and lets clicks through.</summary>
internal abstract class LockLayer : NativeWindow
{
    protected const WINDOW_EX_STYLE Style = WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
        | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT;

    protected void CreateLayer(PixelRect frame, WINDOW_EX_STYLE extra = 0)
    {
        Create(Style | extra, WINDOW_STYLE.WS_POPUP, frame, Program.Variant.DisplayName);
        HideFromScreenshots(true);
    }

    /// <summary>Agents' screenshots show the screen without the lock.</summary>
    public void HideFromScreenshots(bool hidden) => PInvoke.SetWindowDisplayAffinity(Handle,
        hidden ? WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE : WINDOW_DISPLAY_AFFINITY.WDA_NONE);

    public void ShowOnTop() => PInvoke.SetWindowPos(Handle, new HWND(-1), // HWND_TOPMOST
        0, 0, 0, 0,
        SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
        | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
}

internal readonly record struct Display(PixelRect Screen, PixelRect Work, double Scale)
{
    private static readonly List<Display> Found = [];

    public static unsafe List<Display> All()
    {
        Found.Clear();
        PInvoke.EnumDisplayMonitors(default, (RECT*)null, &Add, default);
        return [.. Found];
    }

    public static Display UnderPointer()
    {
        PInvoke.GetCursorPos(out var point);
        return From(PInvoke.MonitorFromPoint(point, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY));
    }

    private static unsafe Display From(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, &info);
        PInvoke.GetDpiForMonitor(monitor, Windows.Win32.UI.HiDpi.MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpi, out _);
        return new(Rect(info.rcMonitor), Rect(info.rcWork), dpi == 0 ? 1 : dpi / 96.0);
    }

    private static PixelRect Rect(RECT r) => new(r.left, r.top, r.right - r.left, r.bottom - r.top);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe BOOL Add(HMONITOR monitor, HDC _, RECT* __, LPARAM ___)
    {
        Found.Add(From(monitor));
        return true;
    }
}

/// <summary>Windows' own light or dark mode and transparency choices.</summary>
internal static class Theme
{
    private const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static bool Flag(string name, bool fallback) =>
        Microsoft.Win32.Registry.GetValue(Key, name, null) is int value ? value != 0 : fallback;

    public static bool AppsAreDark => !Flag("AppsUseLightTheme", true);
    public static bool TaskbarIsDark => !Flag("SystemUsesLightTheme", false);
    public static bool Transparency => Flag("EnableTransparency", true);
}
