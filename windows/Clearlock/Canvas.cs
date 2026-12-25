using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Clearlock;

internal enum Align { Left, Center }

/// <summary>A transparent picture that text and shapes are drawn on with Direct2D, for the pill
/// and the tray icon. It uses no graphics device, so nothing stays loaded between locks.</summary>
internal sealed unsafe class Canvas : IDisposable
{
    private ID2D1Factory* factory;
    private IDWriteFactory* text;
    private ID2D1DCRenderTarget* target;
    private readonly HGDIOBJ previous;
    public HDC Dc { get; }
    public HBITMAP Bitmap { get; }
    public int Width { get; }
    public int Height { get; }
    private readonly float scale;

    public Canvas(int width, int height, double scale)
    {
        (Width, Height, this.scale) = (width, height, (float)scale);
        Dc = PInvoke.CreateCompatibleDC(default);
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = -height; // top row first
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits;
        Bitmap = PInvoke.CreateDIBSection(Dc, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        previous = PInvoke.SelectObject(Dc, Bitmap);

        var id = typeof(ID2D1Factory).GUID;
        void* made;
        PInvoke.D2D1CreateFactory(D2D1_FACTORY_TYPE.D2D1_FACTORY_TYPE_SINGLE_THREADED, &id, null, &made).ThrowOnFailure();
        factory = (ID2D1Factory*)made;
        id = typeof(IDWriteFactory).GUID;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &id, &made).ThrowOnFailure();
        text = (IDWriteFactory*)made;

        var properties = new D2D1_RENDER_TARGET_PROPERTIES
        {
            pixelFormat = new() { format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED },
            dpiX = 96 * this.scale, dpiY = 96 * this.scale,
        };
        ID2D1DCRenderTarget* t;
        factory->CreateDCRenderTarget(&properties, &t);
        target = t;
        var area = new RECT { right = width, bottom = height };
        target->BindDC(Dc, &area);
        // ClearType needs a solid background.
        target->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
    }

    public void Begin()
    {
        target->BeginDraw();
        target->Clear(null);
    }

    public void End() => target->EndDraw(null, null);

    /// <param name="color">0xAARRGGBB.</param>
    public void Rounded(double x, double y, double width, double height, double radius, uint color)
    {
        var shape = new D2D1_ROUNDED_RECT { rect = Box(x, y, width, height), radiusX = (float)radius, radiusY = (float)radius };
        var brush = Brush(color);
        target->FillRoundedRectangle(&shape, (ID2D1Brush*)brush);
        brush->Release();
    }

    /// <summary>One line of text, centered vertically in the box.</summary>
    public void Text(string value, string font, double size, bool semibold, uint color,
        double x, double y, double width, double height, Align align = Align.Left)
    {
        var format = Format(font, size, semibold);
        format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT.DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        format->SetTextAlignment(align == Align.Center ? DWRITE_TEXT_ALIGNMENT.DWRITE_TEXT_ALIGNMENT_CENTER : DWRITE_TEXT_ALIGNMENT.DWRITE_TEXT_ALIGNMENT_LEADING);
        var brush = Brush(color);
        var box = Box(x, y, width, height);
        fixed (char* c = value)
            target->DrawText(c, (uint)value.Length, format, &box, (ID2D1Brush*)brush,
                D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NONE, DWRITE_MEASURING_MODE.DWRITE_MEASURING_MODE_NATURAL);
        brush->Release();
        format->Release();
    }

    public double Measure(string value, string font, double size, bool semibold)
    {
        var format = Format(font, size, semibold);
        IDWriteTextLayout* layout;
        fixed (char* c = value) text->CreateTextLayout(c, (uint)value.Length, format, 10000, 1000, &layout);
        DWRITE_TEXT_METRICS metrics;
        layout->GetMetrics(&metrics);
        layout->Release();
        format->Release();
        return Math.Ceiling(metrics.widthIncludingTrailingWhitespace);
    }

    /// <summary>The first of these fonts that's installed. Windows 10 lacks the newer ones.</summary>
    public string FirstInstalled(params string[] fonts)
    {
        IDWriteFontCollection* collection;
        text->GetSystemFontCollection(&collection, false);
        try
        {
            foreach (var font in fonts)
            {
                uint index;
                BOOL exists;
                fixed (char* name = font) collection->FindFamilyName(name, &index, &exists);
                if (exists) return font;
            }
            return fonts[^1];
        }
        finally { collection->Release(); }
    }

    private IDWriteTextFormat* Format(string font, double size, bool semibold)
    {
        IDWriteTextFormat* format;
        fixed (char* name = font, locale = "en-us")
            text->CreateTextFormat(name, null, semibold ? DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_SEMI_BOLD : DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_NORMAL,
                DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL, (float)size, locale, &format);
        format->SetWordWrapping(DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP);
        return format;
    }

    private ID2D1SolidColorBrush* Brush(uint c)
    {
        var color = new D2D1_COLOR_F { a = (c >> 24) / 255f, r = (c >> 16 & 255) / 255f, g = (c >> 8 & 255) / 255f, b = (c & 255) / 255f };
        ID2D1SolidColorBrush* brush;
        target->CreateSolidColorBrush(&color, null, &brush);
        return brush;
    }

    private static D2D_RECT_F Box(double x, double y, double width, double height) =>
        new() { left = (float)x, top = (float)y, right = (float)(x + width), bottom = (float)(y + height) };

    public void Dispose()
    {
        if (target != null) target->Release();
        if (text != null) text->Release();
        if (factory != null) factory->Release();
        target = null; text = null; factory = null;
        PInvoke.SelectObject(Dc, previous);
        PInvoke.DeleteObject(Bitmap);
        PInvoke.DeleteDC(Dc);
    }
}
