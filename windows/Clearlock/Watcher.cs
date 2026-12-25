using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Clearlock;

/// <summary>
/// A second, tiny copy of Clearlock that runs only while locked. If the locked copy dies, it
/// shows Windows' own lock screen, so a crash never leaves the PC open. It sleeps the whole time.
/// </summary>
internal static class Watcher
{
    private static EventWaitHandle? unlocked;

    /// <summary>Starts watching this process. Without a watcher there's no lock.</summary>
    public static bool Start()
    {
        using var me = Process.GetCurrentProcess();
        unlocked = new EventWaitHandle(false, EventResetMode.ManualReset, Program.Variant.UnlockedEvent(me.Id));
        try
        {
            using var watcher = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                ArgumentList = { "--watch", me.Id.ToString(CultureInfo.InvariantCulture), Started(me) },
                UseShellExecute = false,
            });
            if (watcher != null) return true;
        }
        catch (Win32Exception) { }
        Stop();
        return false;
    }

    /// <summary>The lock ended the normal way: the watcher just leaves.</summary>
    public static void Stop()
    {
        unlocked?.Set();
        unlocked?.Dispose();
        unlocked = null;
    }

    private static string Started(Process process) => process.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture);

    /// <summary>The watcher itself.</summary>
    /// <param name="args">The locked copy's process number and start time, so a new program that
    /// gets the same number is never mistaken for it. Debug builds: a file to write instead of locking.</param>
    public static int Run(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[0], out var id)) return 1;
        if (Died(id, args[1]))
        {
#if DEBUG
            if (args.Length > 2) { File.WriteAllText(args[2], "would lock Windows"); return 0; }
#endif
            PInvoke.LockWorkStation();
        }
        return 0;
    }

    private static bool Died(int id, string started)
    {
        // Gone already means it either unlocked, or died before this copy was ready.
        if (!EventWaitHandle.TryOpenExisting(Program.Variant.UnlockedEvent(id), out var ended)) return !StillRuns(id, started);
        using (ended)
        {
            Process process;
            try { process = Process.GetProcessById(id); }
            catch (ArgumentException) { return !ended.WaitOne(0); }
            using (process)
            {
                if (Started(process) != started) return !ended.WaitOne(0);
                using var gone = new ManualResetEvent(false) { SafeWaitHandle = new(process.Handle, ownsHandle: false) };
                WaitHandle.WaitAny([ended, gone]);
                return !ended.WaitOne(0);
            }
        }
    }

    private static bool StillRuns(int id, string started)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return Started(process) == started;
        }
        catch (ArgumentException) { return false; }
    }
}
