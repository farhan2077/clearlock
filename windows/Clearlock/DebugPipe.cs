#if DEBUG
using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace Clearlock;

/// <summary>Clearlock Dev only: lets a terminal, also over SSH, control the running copy
/// ("Clearlock Dev.exe" --debug status). Release builds don't contain it.</summary>
internal static class DebugPipe
{
    /// <summary>A Dev lock always ends by itself after this long.</summary>
    public static readonly TimeSpan Failsafe = TimeSpan.FromMinutes(3);

    private static string[] command = [];
    private static TaskCompletionSource<string>? reply;

    public static void Listen(HWND window, uint message)
    {
        var target = Address(window);
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await using var pipe = new NamedPipeServerStream(Program.Variant.DebugPipe, PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync();
                    using var reader = new StreamReader(pipe, leaveOpen: true);
                    await using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                    command = (await reader.ReadLineAsync() ?? "").Split('\t');
                    reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    Post(target, message);
                    await writer.WriteLineAsync(await reply.Task.WaitAsync(TimeSpan.FromSeconds(10)));
                }
                catch (Exception e) when (e is IOException or TimeoutException) { }
            }
        });
    }

    private static unsafe nint Address(HWND window) => (nint)window.Value;
    private static unsafe void Post(nint window, uint message) => PInvoke.PostMessage((HWND)window, message, default, default);

    public static void Handle(Func<string[], string> run)
    {
        try { reply?.TrySetResult(run(command)); }
        catch (Exception e) { reply?.TrySetResult(e.ToString().ReplaceLineEndings(" | ")); }
    }

    public static int Send(string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Program.Variant.DebugPipe, PipeDirection.InOut);
            pipe.Connect(3000);
            using var reader = new StreamReader(pipe, leaveOpen: true);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            writer.WriteLine(string.Join('\t', args));
            Console.WriteLine(reader.ReadLine());
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }

    public static unsafe void SendAsAgent(string text)
    {
        var inputs = new INPUT[text.Length * 2];
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i].type = INPUT_TYPE.INPUT_KEYBOARD;
            inputs[i].Anonymous.ki.wScan = text[i / 2];
            inputs[i].Anonymous.ki.dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_UNICODE | (i % 2 == 1 ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0);
        }
        fixed (INPUT* first = inputs) PInvoke.SendInput((uint)inputs.Length, first, sizeof(INPUT));
    }

    /// <summary>The main display, or part of it, as a .bmp file.</summary>
    public static unsafe void Snapshot(string path, PixelRect? area = null)
    {
        int width = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSCREEN), height = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYSCREEN);
        int left = 0, top = 0;
        if (area is { } a) (left, top, width, height) = (a.Left - 12, a.Top - 12, a.Width + 24, a.Height + 24);
        var screen = PInvoke.GetDC(default);
        var dc = PInvoke.CreateCompatibleDC(screen);
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = height;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits;
        var bitmap = PInvoke.CreateDIBSection(dc, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        var old = PInvoke.SelectObject(dc, bitmap);
        PInvoke.BitBlt(dc, 0, 0, width, height, screen, left, top, ROP_CODE.SRCCOPY);
        using (var file = File.Create(path))
        using (var writer = new BinaryWriter(file))
        {
            var size = width * height * 4;
            writer.Write((ushort)0x4D42);
            writer.Write(54 + size);
            writer.Write(0);
            writer.Write(54);
            writer.Write(new ReadOnlySpan<byte>(&info.bmiHeader, 40));
            writer.Write(new ReadOnlySpan<byte>(bits, size));
        }
        PInvoke.SelectObject(dc, old);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        PInvoke.ReleaseDC(default, screen);
    }
}
#endif
