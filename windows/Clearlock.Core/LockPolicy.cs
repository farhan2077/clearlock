namespace Clearlock.Core;

public enum FrontAction
{
    None,
    /// <summary>Give the keyboard to a window that can be blocked.</summary>
    MoveAway,
    /// <summary>Show Windows' own lock screen, since anyone could use the window in front.</summary>
    LockWindows,
}

public static class LockPolicy
{
    /// <summary>Wait after every third failure: 30 s, 60 s, 120 s … capped at 5 minutes.</summary>
    public static TimeSpan? ThrottleDelay(int failures)
    {
        if (failures <= 0 || failures % 3 != 0) return null;
        return TimeSpan.FromSeconds(Math.Min(30 * Math.Pow(2, failures / 3 - 1), 300));
    }

    /// <summary>
    /// Whether the input hook sees input meant for a window. Windows hides it from a normal app
    /// when the window's program has more rights, like Task Manager as administrator.
    /// </summary>
    /// <param name="window">The program's integrity level, or null when Windows won't say, which
    /// also means it has more rights.</param>
    public static bool CanBlock(int? window, int own) => window <= own;

    /// <summary>What to do about the window in front while locked.</summary>
    /// <param name="isHello">Windows' own Hello window, which Clearlock opened.</param>
    /// <param name="justLocked">It was already in front when the lock started.</param>
    public static FrontAction OnFront(bool canBlock, bool isHello, bool justLocked) =>
        canBlock || isHello ? FrontAction.None : justLocked ? FrontAction.MoveAway : FrontAction.LockWindows;

    /// <summary>
    /// Whether to show Windows' own lock screen because of an administrator prompt. Asked again
    /// until Windows says it's locked, since a request made while the prompt opens can get lost.
    /// Ctrl+Alt+Del uses the same protected screen but opens no prompt, and lets nobody in.
    /// </summary>
    public static bool LocksForPrompt(bool promptOpen, bool windowsLocked) => promptOpen && !windowsLocked;

    public const double DefaultDim = 0.3;
    public const double MaxDim = 0.9;
    public static double ClampDim(double value) => double.IsNaN(value) ? DefaultDim : Math.Clamp(value, 0, MaxDim);
}
