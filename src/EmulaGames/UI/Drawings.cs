using System.Windows;
using System.Windows.Media;
using EmulaGames.Data;

namespace EmulaGames.UI;

/** Colores de la app para el código (los mismos que App.xaml). */
public static class Pal
{
    public static readonly Color Bg = Color.FromRgb(0x0D, 0x0F, 0x17);
    public static readonly Color Surface = Color.FromRgb(0x17, 0x1A, 0x26);
    public static readonly Color SurfaceHigh = Color.FromRgb(0x20, 0x24, 0x3A);
    public static readonly Color Outline = Color.FromRgb(0x2B, 0x30, 0x47);
    public static readonly Color Text = Color.FromRgb(0xED, 0xEF, 0xF7);
    public static readonly Color TextDim = Color.FromRgb(0x9A, 0xA0, 0xB8);
    public static readonly Color Accent = Color.FromRgb(0x7C, 0x6C, 0xFF);
    public static readonly Color Good = Color.FromRgb(0x5B, 0xD6, 0x8A);
    public static readonly Color Warn = Color.FromRgb(0xFF, 0xB3, 0x47);

    public static Color FromArgb(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);

    public static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}

/**
 * El logo de la app: un invasor de píxeles verde vivo (11 x 8), con la rejilla entre píxeles, sobre un cuadrado casi
 * negro de esquinas redondeadas. Es el mismo dibujo que el icono del .exe (tools/hacer_icono.py).
 */
public sealed class InvaderLogo : FrameworkElement
{
    private static readonly string[] Invader =
    [
        "..#.....#..",
        "...#...#...",
        "..#######..",
        ".##.###.##.",
        "###########",
        "#.#######.#",
        "#.#.....#.#",
        "...##.##...",
    ];

    private static readonly Brush Background = Pal.Brush(Color.FromRgb(0x0A, 0x0A, 0x0A));
    private static readonly Brush PixelGreen = Pal.Brush(Color.FromRgb(0x0A, 0xF7, 0x0A));
    private static readonly Brush GridGreen = Pal.Brush(Color.FromRgb(0x17, 0xC6, 0x17));
    private static readonly Pen Border = new(Pal.Brush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), 1);

    protected override void OnRender(DrawingContext dc)
    {
        var s = Math.Min(ActualWidth, ActualHeight);
        if (s <= 0) return;
        var r = s * 0.326;
        dc.DrawRoundedRectangle(Background, Border, new Rect(0.5, 0.5, s - 1, s - 1), r, r);
        var spriteW = s * 0.84;
        var cell = spriteW / 11;
        var x0 = (s - spriteW) / 2;
        var y0 = (s - cell * Invader.Length) / 2;
        var gap = Math.Max(0.7, cell * 0.05);
        for (var row = 0; row < Invader.Length; row++)
        for (var col = 0; col < Invader[row].Length; col++)
        {
            if (Invader[row][col] != '#') continue;
            var tl = new Point(x0 + col * cell, y0 + row * cell);
            dc.DrawRectangle(GridGreen, null, new Rect(tl, new Size(cell, cell)));
            dc.DrawRectangle(PixelGreen, null, new Rect(tl.X + gap, tl.Y + gap, cell - 2 * gap, cell - 2 * gap));
        }
    }
}

/** Dibujo sencillo de cada consola (las mismas formas que en EmulaGames Android), pintado con sus colores. */
public sealed class ConsoleGlyph : FrameworkElement
{
    public static readonly DependencyProperty ConsoleProperty = DependencyProperty.Register(
        nameof(Console), typeof(ConsoleDef), typeof(ConsoleGlyph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DimProperty = DependencyProperty.Register(
        nameof(Dim), typeof(bool), typeof(ConsoleGlyph), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public ConsoleDef? Console
    {
        get => (ConsoleDef?)GetValue(ConsoleProperty);
        set => SetValue(ConsoleProperty, value);
    }

    public bool Dim
    {
        get => (bool)GetValue(DimProperty);
        set => SetValue(DimProperty, value);
    }

    private double _w, _h;

    protected override void OnRender(DrawingContext dc)
    {
        var c = Console;
        if (c == null) return;
        _w = ActualWidth;
        _h = ActualHeight;
        var a = Dim ? 0.4 : 1.0;
        var body = Pal.Brush(Pal.WithAlpha(Pal.FromArgb(c.ColorStart), a));
        var dark = Pal.Brush(Pal.WithAlpha(Pal.FromArgb(c.ColorEnd), a));
        var ink = Pal.Brush(Pal.WithAlpha(Pal.Bg, 0.92));
        switch (c.Glyph)
        {
            case GlyphKind.HandheldPortrait: DrawPortrait(dc, body, dark, ink); break;
            case GlyphKind.HandheldLandscape: DrawLandscape(dc, body, dark, ink); break;
            case GlyphKind.Arcade: DrawArcade(dc, body, dark, ink); break;
            case GlyphKind.Psp: DrawPsp(dc, body, dark, ink); break;
            case GlyphKind.Ps1: DrawPs1(dc, a); break;
        }
    }

    private double S => Math.Min(_w, _h);

    private static void RoundRect(DrawingContext dc, Brush b, double x, double y, double w, double h, double r) =>
        dc.DrawRoundedRectangle(b, null, new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), r, r);

    private static void Circle(DrawingContext dc, Brush b, double cx, double cy, double r) =>
        dc.DrawEllipse(b, null, new Point(cx, cy), r, r);

    private static void Oval(DrawingContext dc, Brush b, double x, double y, double w, double h) =>
        dc.DrawEllipse(b, null, new Point(x + w / 2, y + h / 2), w / 2, h / 2);

    private void DrawPortrait(DrawingContext dc, Brush body, Brush dark, Brush ink)
    {
        var s = S;
        var bw = s * 0.64;
        var bh = s * 0.98;
        var left = (_w - bw) / 2;
        var top = (_h - bh) / 2;
        RoundRect(dc, body, left, top, bw, bh, s * 0.09);
        RoundRect(dc, ink, left + bw * 0.09, top + bh * 0.07, bw * 0.82, bh * 0.44, s * 0.03);
        dc.DrawRectangle(dark, null, new Rect(left + bw * 0.17, top + bh * 0.12, bw * 0.66, bh * 0.34));
        var cx = left + bw * 0.28;
        var cy = top + bh * 0.68;
        var arm = s * 0.045;
        RoundRect(dc, ink, cx - arm * 1.7, cy - arm * 0.55, arm * 3.4, arm * 1.1, arm * 0.3);
        RoundRect(dc, ink, cx - arm * 0.55, cy - arm * 1.7, arm * 1.1, arm * 3.4, arm * 0.3);
        Circle(dc, ink, left + bw * 0.80, top + bh * 0.64, s * 0.055);
        Circle(dc, ink, left + bw * 0.62, top + bh * 0.72, s * 0.055);
        RoundRect(dc, ink, left + bw * 0.30, top + bh * 0.88, bw * 0.15, s * 0.025, s * 0.012);
        RoundRect(dc, ink, left + bw * 0.52, top + bh * 0.88, bw * 0.15, s * 0.025, s * 0.012);
    }

    private void DrawLandscape(DrawingContext dc, Brush body, Brush dark, Brush ink)
    {
        var s = S;
        var bw = s;
        var bh = s * 0.60;
        var left = (_w - bw) / 2;
        var top = (_h - bh) / 2;
        RoundRect(dc, body, left, top, bw, bh, s * 0.14);
        RoundRect(dc, ink, left + bw * 0.27, top + bh * 0.13, bw * 0.46, bh * 0.74, s * 0.03);
        dc.DrawRectangle(dark, null, new Rect(left + bw * 0.31, top + bh * 0.21, bw * 0.38, bh * 0.58));
        var arm = s * 0.04;
        var cx = left + bw * 0.14;
        var cy = top + bh * 0.5;
        RoundRect(dc, ink, cx - arm * 1.6, cy - arm * 0.5, arm * 3.2, arm, arm * 0.3);
        RoundRect(dc, ink, cx - arm * 0.5, cy - arm * 1.6, arm, arm * 3.2, arm * 0.3);
        Circle(dc, ink, left + bw * 0.88, top + bh * 0.42, s * 0.05);
        Circle(dc, ink, left + bw * 0.80, top + bh * 0.58, s * 0.05);
    }

    private void DrawArcade(DrawingContext dc, Brush body, Brush dark, Brush ink)
    {
        var s = S;
        var bw = s * 0.62;
        var bh = s;
        var left = (_w - bw) / 2;
        var top = (_h - bh) / 2;
        RoundRect(dc, body, left, top, bw, bh, s * 0.07);
        RoundRect(dc, ink, left + bw * 0.12, top + bh * 0.05, bw * 0.76, bh * 0.09, s * 0.015);
        RoundRect(dc, ink, left + bw * 0.10, top + bh * 0.18, bw * 0.80, bh * 0.34, s * 0.03);
        dc.DrawRectangle(dark, null, new Rect(left + bw * 0.17, top + bh * 0.23, bw * 0.66, bh * 0.24));
        RoundRect(dc, dark, left - bw * 0.07, top + bh * 0.56, bw * 1.14, bh * 0.15, s * 0.025);
        Circle(dc, ink, left + bw * 0.24, top + bh * 0.635, s * 0.032);
        Circle(dc, ink, left + bw * 0.62, top + bh * 0.635, s * 0.032);
        Circle(dc, ink, left + bw * 0.80, top + bh * 0.635, s * 0.032);
        RoundRect(dc, ink, left + bw * 0.40, top + bh * 0.80, bw * 0.20, bh * 0.03, s * 0.01);
    }

    private void DrawPsp(DrawingContext dc, Brush body, Brush dark, Brush ink)
    {
        var s = S;
        var bw = s;
        var bh = s * 0.50;
        var left = (_w - bw) / 2;
        var top = (_h - bh) / 2;
        RoundRect(dc, body, left, top, bw, bh, s * 0.12);
        RoundRect(dc, ink, left + bw * 0.22, top + bh * 0.10, bw * 0.56, bh * 0.80, s * 0.03);
        dc.DrawRectangle(dark, null, new Rect(left + bw * 0.245, top + bh * 0.19, bw * 0.51, bh * 0.62));
        var arm = s * 0.032;
        var cx = left + bw * 0.115;
        var cy = top + bh * 0.33;
        RoundRect(dc, ink, cx - arm * 1.6, cy - arm * 0.5, arm * 3.2, arm, arm * 0.3);
        RoundRect(dc, ink, cx - arm * 0.5, cy - arm * 1.6, arm, arm * 3.2, arm * 0.3);
        Circle(dc, ink, cx, top + bh * 0.76, s * 0.034);
        var bx = left + bw * 0.885;
        var by = top + bh * 0.42;
        var d = s * 0.045;
        var r = s * 0.024;
        Circle(dc, ink, bx, by - d, r);
        Circle(dc, ink, bx, by + d, r);
        Circle(dc, ink, bx - d, by, r);
        Circle(dc, ink, bx + d, by, r);
        RoundRect(dc, ink, left + bw * 0.80, top + bh * 0.80, bw * 0.06, s * 0.018, s * 0.009);
        RoundRect(dc, ink, left + bw * 0.88, top + bh * 0.80, bw * 0.06, s * 0.018, s * 0.009);
    }

    /** La PlayStation vista desde arriba y de lado: caja gris, tapa redonda y, delante, puertos y ranuras. */
    private void DrawPs1(DrawingContext dc, double a)
    {
        var s = S;
        var w = s;
        var topH = s * 0.30;
        var frontH = s * 0.23;
        var left = (_w - w) / 2;
        var top = (_h - (topH + frontH)) / 2;
        var frontTop = top + topH;
        Brush B(byte r, byte g, byte b) => Pal.Brush(Pal.WithAlpha(Color.FromRgb(r, g, b), a));
        var topFace = B(0xD9, 0xDC, 0xE6);
        var frontFace = B(0xB4, 0xB8, 0xC7);
        var ringDark = B(0x8B, 0x90, 0xA3);
        var lid = B(0xC9, 0xCC, 0xD8);
        var hole = B(0x2B, 0x2F, 0x3F);
        var line = B(0x7D, 0x82, 0x96);

        var inset = s * 0.10;
        var trapezoid = new StreamGeometry();
        using (var g = trapezoid.Open())
        {
            g.BeginFigure(new Point(left + inset, top), true, true);
            g.LineTo(new Point(left + w - inset, top), false, false);
            g.LineTo(new Point(left + w, top + topH), false, false);
            g.LineTo(new Point(left, top + topH), false, false);
        }
        trapezoid.Freeze();
        dc.DrawGeometry(topFace, null, trapezoid);
        RoundRect(dc, frontFace, left, frontTop, w, frontH, s * 0.035);
        dc.DrawLine(new Pen(line, s * 0.012), new Point(left, frontTop), new Point(left + w, frontTop));

        var cx = left + w * 0.5;
        var cy = top + topH * 0.52;
        Oval(dc, ringDark, cx - w * 0.275, cy - topH * 0.40, w * 0.55, topH * 0.80);
        Oval(dc, lid, cx - w * 0.235, cy - topH * 0.33, w * 0.47, topH * 0.66);
        Oval(dc, ringDark, cx - w * 0.06, cy - topH * 0.10, w * 0.12, topH * 0.20);
        RoundRect(dc, ringDark, left + w * 0.10, top + topH * 0.58, w * 0.075, topH * 0.17, s * 0.01);
        RoundRect(dc, ringDark, left + w * 0.10, top + topH * 0.30, w * 0.075, topH * 0.17, s * 0.01);

        var py = frontTop + frontH * 0.30;
        RoundRect(dc, hole, left + w * 0.07, py, w * 0.17, frontH * 0.42, s * 0.012);
        RoundRect(dc, hole, left + w * 0.28, py, w * 0.17, frontH * 0.42, s * 0.012);
        RoundRect(dc, hole, left + w * 0.56, py + frontH * 0.12, w * 0.14, frontH * 0.16, s * 0.008);
        RoundRect(dc, hole, left + w * 0.73, py + frontH * 0.12, w * 0.14, frontH * 0.16, s * 0.008);
        Circle(dc, B(0x52, 0xC4, 0x8A), left + w * 0.93, py + frontH * 0.20, s * 0.022);
    }
}
