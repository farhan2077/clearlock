using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;

namespace Clearlock;

/// <summary>
/// Watches which window is in front while locked. Windows doesn't show a normal app's hooks the
/// input for programs with more rights, so when one comes to the front, Windows itself is locked.
/// The same goes for administrator prompts, which open on a screen of their own.
/// </summary>
internal static unsafe class FrontWindow
{
    private static UnhookWinEventSafeHandle? frontHook, screenHook;
    private static Action? frontChanged, screenChanged;

    /// <summary>Calls back on this thread each time another window comes to the front, and each
    /// time Windows switches to or from its protected screen.</summary>
    public static bool Watch(Action onFront, Action onScreen)
    {
        frontChanged = onFront;
        screenChanged = onScreen;
        frontHook = Hook(PInvoke.EVENT_SYSTEM_FOREGROUND);
        screenHook = Hook(PInvoke.EVENT_SYSTEM_DESKTOPSWITCH);
        return !frontHook.IsInvalid && !screenHook.IsInvalid;
    }

    private static UnhookWinEventSafeHandle Hook(uint what) =>
        PInvoke.SetWinEventHook(what, what, default, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);

    public static void Stop()
    {
        frontHook?.Dispose();
        screenHook?.Dispose();
        frontHook = screenHook = null;
        frontChanged = screenChanged = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEvent(HWINEVENTHOOK _, uint what, HWND __, int ___, int ____, uint _____, uint ______) =>
        (what == PInvoke.EVENT_SYSTEM_DESKTOPSWITCH ? screenChanged : frontChanged)?.Invoke();

    /// <summary>Whether Windows is asking someone at this PC to allow administrator rights.</summary>
    public static bool PromptOpen => IsRunning("consent");

    /// <summary>Whether a program runs in this sign-in session. Its name is all a normal app can see.</summary>
    public static bool IsRunning(string name)
    {
        using var me = Process.GetCurrentProcess();
        var found = false;
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process) found |= process.SessionId == me.SessionId;
        }
        return found;
    }

    private static readonly int Own = Level(PInvoke.GetCurrentProcess()) ?? 0x2000;

    public static bool CanBlock(HWND window) => window.IsNull || LockPolicy.CanBlock(Level(window), Own);

    /// <summary>The nearest window behind that can be blocked, or the desktop.</summary>
    public static HWND NextBlockable()
    {
        for (var window = PInvoke.GetTopWindow(default); !window.IsNull; window = PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_HWNDNEXT))
        {
            var style = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            if (PInvoke.IsWindowVisible(window) && !PInvoke.IsIconic(window) && PInvoke.GetWindowTextLength(window) > 0
                && (style & (WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW)) == 0 && CanBlock(window)) return window;
        }
        return PInvoke.GetShellWindow();
    }

    /// <summary>The full path of the program a window belongs to, or null when Windows won't say.</summary>
    public static string? Program(HWND window)
    {
        var process = Open(window);
        if (process.IsNull) return null;
        var path = stackalloc char[512];
        uint length = 512;
        var found = PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, path, &length);
        PInvoke.CloseHandle(process);
        return found ? new string(path, 0, (int)length) : null;
    }

    private static HANDLE Open(HWND window)
    {
        uint id;
        return PInvoke.GetWindowThreadProcessId(window, &id) == 0 ? default
            : PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, id);
    }

    private static int? Level(HWND window)
    {
        var process = Open(window);
        if (process.IsNull) return null;
        var level = Level(process);
        PInvoke.CloseHandle(process);
        return level;
    }

    /// <summary>The program's integrity level: 0x2000 for normal programs, 0x3000 for administrator ones.</summary>
    private static int? Level(HANDLE process)
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return null;
        var buffer = stackalloc byte[128];
        uint size;
        var read = PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenIntegrityLevel, buffer, 128, &size);
        PInvoke.CloseHandle(token);
        if (!read) return null;
        var sid = ((TOKEN_MANDATORY_LABEL*)buffer)->Label.Sid;
        return (int)*PInvoke.GetSidSubAuthority(sid, (uint)(*PInvoke.GetSidSubAuthorityCount(sid) - 1));
    }
}
