using System.Runtime.InteropServices;

namespace Clearlock;

internal static unsafe class TrayIcon
{
    public const uint Orange = 0xFFF7630C;

    /// <summary>An open lock while unlocked; a white lock on the lock color while locked.</summary>
    public static HICON Draw(bool locked)
    {
        var size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        using var canvas = new Canvas(size, size, 1);
        var font = canvas.FirstInstalled("Segoe Fluent Icons", "Segoe MDL2 Assets");
        canvas.Begin();
        if (locked) canvas.Rounded(0, 0, size, size, size * 0.25, Orange);
        canvas.Text(locked ? "\uE72E" : "\uE785", font, locked ? size * 0.7 : size, false,
            locked || Theme.TaskbarIsDark ? 0xFFFFFFFF : 0xFF000000, 0, 0, size, size, Align.Center);
        canvas.End();
        // Icons need a mask too; the picture's own transparency is what counts.
        var bits = new byte[size * ((size + 15) / 16 * 2)];
        HBITMAP mask;
        fixed (byte* b = bits) mask = PInvoke.CreateBitmap(size, size, 1, 1, b);
        var info = new ICONINFO { fIcon = true, hbmColor = canvas.Bitmap, hbmMask = mask };
        var icon = PInvoke.CreateIconIndirect(&info);
        PInvoke.DeleteObject(mask);
        return icon;
    }
}
