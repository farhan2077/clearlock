namespace Clearlock;

internal readonly record struct PillOptions(PillSize Size, PillPosition Position, double Dim)
{
    public static readonly PillOptions Default = new(PillSize.Regular, PillPosition.Center, LockPolicy.DefaultDim);
}

/// <summary>
/// The unlock pill: frosted glass with the text drawn on a clear layer above it. It never takes
/// focus or clicks, so the agents' app stays in front; the input hook brings it the owner's
/// typing and clicks. It never changes size or moves while locked.
/// </summary>
internal sealed unsafe class Pill : LockLayer
{
    private const double ShakeRoom = 16;
    private static readonly double[] ShakeSteps = [0, -12, 12, -9, 9, -5, 5, 0];

    private readonly PillState state;
    private readonly PillMetrics metrics;
    private readonly Canvas canvas;
    private readonly Glass glass;
    private readonly PixelRect window;
    private readonly double scale;
    private readonly bool dark = Theme.AppsAreDark;
    private readonly string textFont, iconFont;

    /// <summary>Clearlock Dev's tests: this title, and for the typing test what arrives in plain text.</summary>
    public string? TestPhrase { get; set; }
    public bool ShowsTyping { get; set; }

    /// <summary>The visible pill, in screen pixels.</summary>
    public PixelRect Area { get; }

    public Pill(PillState state, PillOptions options, Display display)
    {
        this.state = state;
        scale = display.Scale;
        using (var measure = new Canvas(1, 1, scale))
        {
            textFont = measure.FirstInstalled("Segoe UI Variable Text", "Segoe UI");
            iconFont = measure.FirstInstalled("Segoe Fluent Icons", "Segoe MDL2 Assets");
            metrics = PillMetrics.For(options.Size, measure.Measure(PillState.Title, textFont, 12, true));
        }
        Area = PillPlacement.Frame(options.Position, display.Screen, display.Work, metrics.Width, metrics.Height, scale);
        var room = (int)Math.Ceiling(ShakeRoom * scale);
        window = new(Area.Left - room, Area.Top, Area.Width + 2 * room, Area.Height);
        glass = new Glass(window, Area, dark);
        CreateLayer(window);
        canvas = new Canvas(window.Width, window.Height, scale);
        Draw();
    }

    public void ShowAll()
    {
        glass.ShowOnTop();
        ShowOnTop();
    }

    public void Close()
    {
        Destroy();
        canvas.Dispose();
        glass.Close();
    }

    public void HideAllFromScreenshots(bool hidden)
    {
        glass.HideFromScreenshots(hidden);
        HideFromScreenshots(hidden);
    }

    /// <param name="progress">0 to 1 through the shake after a wrong password.</param>
    public void Shake(double progress)
    {
        var at = Math.Clamp(progress, 0, 1) * (ShakeSteps.Length - 1);
        var i = Math.Min((int)at, ShakeSteps.Length - 2);
        var x = ShakeSteps[i] + (ShakeSteps[i + 1] - ShakeSteps[i]) * (at - i);
        glass.Shift((float)(x * scale));
        Draw(x);
    }

    public void Draw(double shift = 0)
    {
        uint label = dark ? 0xFFFFFFFF : 0xE4000000, secondary = dark ? 0xC5FFFFFF : 0x9E000000;
        uint red = dark ? 0xFFFF99A4 : 0xFFC42B1C;
        var m = metrics;
        double x0 = ShakeRoom + shift, textLeft = x0 + m.TextLeft;
        canvas.Begin();
        canvas.Text(state.ShowsLockSymbol ? "\uE72E" : "\uE928", iconFont, state.ShowsLockSymbol ? m.LockSymbol : m.LockSymbol * 1.4, false, state.HelloOpen ? label : secondary, x0 + m.LeftInset, 0, m.IconBox, m.Height, Align.Center);

        // Title over a slot the helper line and the password field share. One line: just the slot.
        var titleHeight = Math.Ceiling(m.TitleFont * 1.34);
        var block = m.OneLine ? m.DetailHeight : titleHeight + 2 + m.DetailHeight;
        var slotTop = (m.Height + block) / 2 - m.DetailHeight;
        if (!m.OneLine || !state.FieldOpen)
        {
            var feedback = state.Feedback != null;
            var top = m.OneLine ? slotTop : (m.Height - block) / 2;
            canvas.Text(TestPhrase is { } phrase ? phrase : state.TitleText, textFont, m.TitleFont, !state.ShowsHoverHint,
                feedback ? red : state.ShowsHoverHint ? secondary : label,
                textLeft, top, m.TextWidth, m.OneLine ? m.DetailHeight : titleHeight);
        }
        if (state.FieldOpen) DrawField(textLeft, slotTop, label, secondary, red);
        else if (!m.OneLine)
            canvas.Text(TestPhrase != null ? "Double-click first, then type" : state.HelperText, textFont, m.HelperFont, false, secondary, textLeft, slotTop, m.TextWidth, m.DetailHeight);
        canvas.End();

        var position = new System.Drawing.Point(window.Left, window.Top);
        var size = new SIZE(window.Width, window.Height);
        System.Drawing.Point origin = default;
        var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
        PInvoke.UpdateLayeredWindow(Handle, default, &position, &size, canvas.Dc, &origin, default, &blend,
            UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
    }

    private void DrawField(double x, double top, uint label, uint secondary, uint red)
    {
        var m = metrics;
        var usable = !state.Verifying && state.WaitUntil == null;
        canvas.Rounded(x, top, m.FieldWidth, m.DetailHeight, 4, dark ? 0x40000000 : 0x8CFFFFFF);
        // Like any Windows text field, its line lights up once it's clicked and takes all typing.
        var line = state.TakesAllTyping ? 2 : 1;
        canvas.Rounded(x, top + m.DetailHeight - line, m.FieldWidth, line, line / 2.0,
            state.TakesAllTyping ? TrayIcon.Orange : usable ? secondary : secondary & 0x60FFFFFF);
        double inset = m.OneLine ? 4 : 7, dot = m.HelperFont * 0.42, step = dot * 1.6, room = m.FieldWidth - 2 * inset - 4;
        var length = state.Password.Length;
        if (length == 0)
        {
            var (hint, color) = state.FeedbackInField ? (state.Feedback!, red) : ("Password", secondary);
            canvas.Text(hint, textFont, m.HelperFont, false, color, x + inset + 3, top, m.FieldWidth - inset, m.DetailHeight);
        }
        if (TestPhrase != null && ShowsTyping)
        {
            canvas.Text(new string(state.Password.CopyForChecking()).TrimEnd('\0'), textFont, m.HelperFont, false, label, x + inset, top, m.FieldWidth - inset, m.DetailHeight);
            return;
        }
        // Long passwords stop growing at the field's end.
        var dots = Math.Min(length, (int)(room / step));
        if (state.AllSelected) canvas.Rounded(x + inset - 2, top + 4, dots * step + 2, m.DetailHeight - 8, 2, 0x80F7630C);
        for (var i = 0; i < dots; i++)
            canvas.Rounded(x + inset + i * step, top + (m.DetailHeight - dot) / 2, dot, dot, dot / 2, usable ? label : secondary);
        // A steady caret: blinking would need a timer.
        if (usable) canvas.Rounded(x + inset + dots * step, top + 4, 1, m.DetailHeight - 8, 0, label);

        double button = m.SubmitSymbol, left = x + m.FieldWidth + 6, y = top + (m.DetailHeight - button) / 2;
        canvas.Rounded(left, y, button, button, button / 2, length > 0 && usable ? secondary : secondary & 0x60FFFFFF);
        canvas.Text("\uE72A", iconFont, button * 0.55, false, dark ? 0xFF2C2C2C : 0xFFFFFFFF, left, y, button, button, Align.Center);
    }

    /// <summary>Whether a click at this point is on the fingerprint.</summary>
    public bool IsHello(int px, int py) => Area.Contains(px, py) && (px - Area.Left) / scale < metrics.TextLeft - metrics.Spacing / 2;

    /// <summary>Whether a click at this point is on the submit button.</summary>
    public bool IsSubmit(int px, int py)
    {
        if (!state.FieldOpen) return false;
        var x = (px - Area.Left) / scale - metrics.TextLeft - metrics.FieldWidth;
        return x >= 2 && x <= 6 + metrics.SubmitSymbol + 6 && Area.Contains(px, py);
    }
}

/// <summary>Dims one display. Never blurred, only darkened.</summary>
internal sealed class DimLayer : LockLayer
{
    private readonly byte alpha;

    public DimLayer(PixelRect screen, double dim)
    {
        alpha = (byte)Math.Round(LockPolicy.ClampDim(dim) * 255);
        CreateLayer(screen);
        Fade(0);
        ShowOnTop();
    }

    public void Fade(double progress) => PInvoke.SetLayeredWindowAttributes(Handle, default,
        (byte)(alpha * Math.Clamp(progress, 0, 1)), LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);

    // Every window has a black background, which is the dimming.
}
