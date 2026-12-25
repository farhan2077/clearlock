namespace Clearlock.Core;

/// <summary>
/// Which copy of Clearlock is running. Debug builds are Clearlock Dev, a separate app that
/// shares nothing with the installed release.
/// </summary>
public sealed record AppVariant(string DisplayName, string Id)
{
    public static readonly AppVariant Release = new("Clearlock", "com.farhan2077.clearlock");
    public static readonly AppVariant Dev = new("Clearlock Dev", "com.farhan2077.clearlock.dev");

    public AppVariant Other => this == Dev ? Release : Dev;

    /// <summary>Held for as long as this copy runs, so it never runs twice.</summary>
    public string RunningMutex => $@"Local\{Id}.running";

    /// <summary>Held only while this copy is locked, so the two copies never lock at once.</summary>
    public string LockedMutex => $@"Local\{Id}.locked";

    /// <summary>Set when a lock ends the normal way, so its watcher doesn't lock Windows.</summary>
    public string UnlockedEvent(int processId) => $@"Local\{Id}.unlocked.{processId}";

    /// <summary>The Debug-only control pipe (scripts/debug-lock.ps1).</summary>
    public string DebugPipe => $"{Id}.debug";

    /// <summary>
    /// Both copies use Ctrl+Shift+L. Dev leaves it to the release while the release runs.
    /// </summary>
    public bool AnswersLockShortcut(bool otherCopyRunning) => this == Release || !otherCopyRunning;
}
