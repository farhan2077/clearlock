using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.Security.Credentials.UI;

namespace Clearlock;

/// <summary>
/// Windows Hello: fingerprint, face or PIN, always in Windows' own window. Apps can't check a
/// PIN themselves, so while that window is open the input hook lets the owner type in it.
/// </summary>
internal static class Hello
{
    public enum Result { Verified, Cancelled, Unavailable }

    /// <summary>Windows' last answer, for diagnosing.</summary>
    public static string LastProblem { get; private set; } = "";

    private static volatile bool cancelled;

    public static async Task<bool> IsAvailable()
    {
        try { return await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available; }
        catch { return false; }
    }

    /// <param name="owner">The window it opens above. It's topmost, so the Hello window is too.</param>
    public static async Task<Result> Ask(nint owner)
    {
        cancelled = false;
        nint request = 0;
        try
        {
            request = Start(owner, $"Unlock {Program.Variant.DisplayName}");
            // Asks for the answer a few times a second, only while the window is open.
            while (Status(request) == AsyncStatus.Started)
            {
                if (cancelled) CancelRequest(request);
                await Task.Delay(100);
            }
            if (Status(request) == AsyncStatus.Canceled) return Result.Cancelled;
            var answer = Answer(request);
            LastProblem = $"{answer}";
            return answer switch
            {
                UserConsentVerificationResult.Verified => Result.Verified,
                UserConsentVerificationResult.Canceled => Result.Cancelled,
                _ => Result.Unavailable,
            };
        }
        catch (Exception e)
        {
            LastProblem = $"{e.GetType().Name} 0x{e.HResult:X8}: {e.Message}";
            return Result.Unavailable;
        }
        finally { if (request != 0) Marshal.Release(request); }
    }

    // .NET's own wrapper (UserConsentVerifierInterop) opens the window but can't read the answer in
    // an app built for native compilation, so these call Windows' interfaces directly. The numbers
    // are the methods' places in each interface, after the six every Windows Runtime object has.

    // IAsyncOperation<UserConsentVerificationResult>
    private static readonly Guid OperationId = new("fd596ffd-2318-558f-9dbe-d21df43764a5");
    private static readonly Guid InteropId = new("39E050C3-4E74-441A-8DC0-B81104DF949C"), AsyncInfoId = new("00000036-0000-0000-C000-000000000046");

    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, in Guid id, out nint factory);

    private static unsafe nint Start(nint owner, string message)
    {
        const string name = "Windows.Security.Credentials.UI.UserConsentVerifier";
        nint className = 0, text = 0, factory = 0, made = 0;
        try
        {
            Check(WindowsCreateString(name, name.Length, out className));
            Check(WindowsCreateString(message, message.Length, out text));
            Check(RoGetActivationFactory(className, InteropId, out factory));
            var id = OperationId;
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, Guid*, nint*, int>)Method(factory, 6))(factory, owner, text, &id, &made));
            return made;
        }
        finally
        {
            if (factory != 0) Marshal.Release(factory);
            WindowsDeleteString(className);
            WindowsDeleteString(text);
        }
    }

    private static unsafe AsyncStatus Status(nint request)
    {
        Check(Marshal.QueryInterface(request, in AsyncInfoId, out var info));
        try
        {
            int status;
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(info, 7))(info, &status));
            return (AsyncStatus)status;
        }
        finally { Marshal.Release(info); }
    }

    private static unsafe void CancelRequest(nint request)
    {
        Check(Marshal.QueryInterface(request, in AsyncInfoId, out var info));
        ((delegate* unmanaged[Stdcall]<nint, int>)Method(info, 9))(info);
        Marshal.Release(info);
    }

    private static unsafe UserConsentVerificationResult Answer(nint request)
    {
        int answer;
        Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(request, 8))(request, &answer));
        return (UserConsentVerificationResult)answer;
    }

    private static unsafe void* Method(nint thing, int place) => (*(void***)thing)[place];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    // The same as numbers, to post to the UI thread.
    public static async Task<int> IsAvailableAnswer() => await IsAvailable() ? 1 : 0;
    public static async Task<int> AskAnswer(nint owner) => (int)await Ask(owner);

    /// <summary>Also closes the window: Windows can leave it open after its request is cancelled.</summary>
    public static void Cancel()
    {
        cancelled = true;
        var window = FindWindow();
        if (!window.IsNull) PInvoke.PostMessage(window, PInvoke.WM_CLOSE, default, default);
    }

    /// <summary>The open Hello window, only if it really is Windows' own.</summary>
    public static unsafe HWND FindWindow()
    {
        HWND window;
        fixed (char* name = "Credential Dialog Xaml Host") window = PInvoke.FindWindow(name, null);
        if (window.IsNull || !PInvoke.IsWindowVisible(window)) return default;
        var expected = Path.Combine(Environment.SystemDirectory, "CredentialUIBroker.exe");
        return expected.Equals(FrontWindow.Program(window), StringComparison.OrdinalIgnoreCase) ? window : default;
    }

    public static unsafe PixelRect Area(HWND window)
    {
        RECT r;
        PInvoke.GetWindowRect(window, &r);
        return new(r.left, r.top, r.right - r.left, r.bottom - r.top);
    }

    /// <summary>Gives a window the keyboard. Windows allows it only right after input from this
    /// process, so an empty mouse movement goes first, as PowerToys does.</summary>
    public static unsafe void Focus(HWND window)
    {
        if (PInvoke.GetForegroundWindow() == window) return;
        var nothing = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        PInvoke.SendInput(1, &nothing, sizeof(INPUT));
        PInvoke.SetForegroundWindow(window);
    }
}
