namespace Clearlock;

internal static class Program
{
#if DEBUG
    public static readonly AppVariant Variant = AppVariant.Dev;
#else
    public static readonly AppVariant Variant = AppVariant.Release;
#endif

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--watch", ..]) return Watcher.Run(args[1..]);
#if DEBUG
        if (args is ["--debug", ..]) return DebugPipe.Send(args[1..]);
#endif
        using var running = new Mutex(true, Variant.RunningMutex, out var isFirst);
        if (!isFirst) return 0;
        App.Run();
        return 0;
    }
}
