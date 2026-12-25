namespace Clearlock.Core;

public enum PillSize { Regular, Small, Tiny }

/// <summary>Everything inside the pill that scales with its size, in points (1/96 inch). The
/// numbers match the Mac app's PillSize.metrics.</summary>
public readonly record struct PillMetrics(
    double Width, double Height, double IconBox, double LockSymbol, double TitleFont, double HelperFont,
    double FieldWidth, double SubmitSymbol, double DetailHeight, double LeftInset, double RightInset,
    double Spacing, bool OneLine)
{
    /// <summary>Where the text column starts.</summary>
    public double TextLeft => LeftInset + IconBox + Spacing;
    public double TextWidth => Width - TextLeft - RightInset;

    public static PillMetrics For(PillSize size, double oneLineTextWidth) => size switch
    {
        PillSize.Small => new(252, 46, 26, 14, 12, 10, 135, 13, 18, 10, 14, 7, false),
        // Exactly as wide as its title, so no empty glass is left after the text.
        PillSize.Tiny => new(8 + 24 + 7 + oneLineTextWidth + 13, 36, 24, 13, 12, 10,
            oneLineTextWidth - 6 - 13, 13, 22, 8, 13, 7, true),
        _ => new(330, 64, 40, 20, 15, 12, 180, 17, 22, 13, 20, 10, false),
    };
}
