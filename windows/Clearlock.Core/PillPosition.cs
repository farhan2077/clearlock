namespace Clearlock.Core;

/// <summary>The nine spots, in reading order, so a grid cell is row * 3 + column.</summary>
public enum PillPosition { TopLeft, Top, TopRight, Left, Center, Right, BottomLeft, Bottom, BottomRight }

/// <summary>A rectangle in pixels, top-left origin.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

public static class PillPlacement
{
    /// <summary>Space between the pill and the edges it's against, in points.</summary>
    public const double EdgeMargin = 24;

    public static PillPosition? At(int gridRow, int gridColumn) =>
        gridRow is >= 0 and < 3 && gridColumn is >= 0 and < 3 ? (PillPosition)(gridRow * 3 + gridColumn) : null;

    /// <param name="screen">The whole display.</param>
    /// <param name="work">The display without the taskbar, wherever the taskbar is.</param>
    /// <param name="scale">1 at 100 % display scaling, 1.5 at 150 %.</param>
    public static PixelRect Frame(PillPosition position, PixelRect screen, PixelRect work,
        double width, double height, double scale)
    {
        int w = (int)Math.Ceiling(width * scale), h = (int)Math.Ceiling(height * scale);
        int margin = (int)Math.Round(EdgeMargin * scale);
        int row = (int)position / 3, column = (int)position % 3;
        int x = column switch
        {
            0 => work.Left + margin,
            2 => work.Right - margin - w,
            _ => screen.Left + (screen.Width - w) / 2,
        };
        int y = row switch
        {
            0 => work.Top + margin,
            2 => work.Bottom - margin - h,
            // Slightly above the middle, as on the Mac.
            _ => screen.Top + (screen.Height - h) / 2 - (int)Math.Round(screen.Height * 0.04),
        };
        return new PixelRect(x, y, w, h);
    }
}
