using System.Numerics;
using System.Runtime.InteropServices;
using Windows.System;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.Win32.Graphics.Dwm;
using WinRT;

namespace Clearlock;

/// <summary>The pill's frosted background: what's behind it, blurred by Windows and tinted.
/// Solid when Windows' transparency effects are off.</summary>
internal sealed unsafe class Glass : LockLayer
{
    private static DispatcherQueueController? queue;
    private readonly Compositor compositor;
    private readonly DesktopWindowTarget target;
    private readonly ContainerVisual pill;
    private readonly float restX;

    /// <param name="frame">The window: the pill plus room on each side for the shake.</param>
    public Glass(PixelRect frame, PixelRect pillArea, bool dark)
    {
        CreateLayer(frame, WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP);
        PInvoke.SetLayeredWindowAttributes(Handle, default, 255, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        BOOL yes = true;
        PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_HOSTBACKDROPBRUSH, &yes, (uint)sizeof(BOOL));

        // Composition needs a dispatcher queue on this thread. Made at the first lock.
        queue ??= CreateQueue();
        compositor = new Compositor();
        target = CreateTarget(compositor, Handle);
        pill = compositor.CreateContainerVisual();
        pill.Size = new Vector2(pillArea.Width, pillArea.Height);
        restX = pillArea.Left - frame.Left;
        pill.Offset = new Vector3(restX, pillArea.Top - frame.Top, 0);
        // Not CreateRectangleClip, which Windows 10 doesn't have.
        var shape = compositor.CreateRoundedRectangleGeometry();
        shape.Size = pill.Size;
        shape.CornerRadius = new Vector2(pillArea.Height / 2f);
        pill.Clip = compositor.CreateGeometricClip(shape);

        var transparent = Theme.Transparency;
        if (transparent) Add(compositor.CreateHostBackdropBrush());
        Add(compositor.CreateColorBrush((dark, transparent) switch
        {
            (true, true) => Color.FromArgb(0x99, 0x2C, 0x2C, 0x2C),
            (true, false) => Color.FromArgb(0xFF, 0x2C, 0x2C, 0x2C),
            (false, true) => Color.FromArgb(0xA6, 0xFC, 0xFC, 0xFC),
            (false, false) => Color.FromArgb(0xFF, 0xF9, 0xF9, 0xF9),
        }));
        target.Root = pill;
    }

    public void Shift(float x) => pill.Offset = pill.Offset with { X = restX + x };

    public void Close()
    {
        target.Dispose();
        compositor.Dispose();
        Destroy();
    }

    private void Add(CompositionBrush brush)
    {
        var sprite = compositor.CreateSpriteVisual();
        sprite.RelativeSizeAdjustment = Vector2.One;
        sprite.Brush = brush;
        pill.Children.InsertAtTop(sprite);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueueOptions { public int Size, ThreadType, ApartmentType; }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(QueueOptions options, nint* controller);

    private static DispatcherQueueController CreateQueue()
    {
        nint made;
        // On the current thread, with the apartment it already has.
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(
            new() { Size = sizeof(QueueOptions), ThreadType = 2, ApartmentType = 0 }, &made));
        try { return MarshalInspectable<DispatcherQueueController>.FromAbi(made); }
        finally { Marshal.Release(made); }
    }

    private static DesktopWindowTarget CreateTarget(Compositor compositor, HWND window)
    {
        // ICompositorDesktopInterop::CreateDesktopWindowTarget, its first method after IUnknown's three.
        var id = new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((IWinRTObject)compositor).NativeObject.ThisPtr, in id, out var interop));
        try
        {
            nint made;
            var create = (delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)(*(void***)interop)[3];
            Marshal.ThrowExceptionForHR(create(interop, (nint)window.Value, 0, &made));
            try { return MarshalInspectable<DesktopWindowTarget>.FromAbi(made); }
            finally { Marshal.Release(made); }
        }
        finally { Marshal.Release(interop); }
    }
}
