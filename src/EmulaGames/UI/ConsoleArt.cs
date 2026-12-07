using System.Windows;
using System.Windows.Media;
using EmulaGames.Data;

namespace EmulaGames.UI;

/**
 * La imagen de cada consola en el menú horizontal: un dibujo de la propia consola, con su forma y sus colores de verdad
 * (la Game Boy gris con los botones granates, la Color morada, la Advance índigo, la PlayStation gris, la PSP negra, la
 * Mega Drive negra con su aro dorado, un mueble de recreativa para MAME y la NEO-GEO con su mando de palanca). Son dibujos hechos para la app (vectoriales, sin fotos ni logotipos de nadie):
 * se ven nítidos a cualquier tamaño. Cada consola se dibuja en su propia caja de medidas y se encaja en el espacio.
 */
public sealed class ConsoleArt : FrameworkElement
{
    public static readonly DependencyProperty ConsoleProperty = DependencyProperty.Register(
        nameof(Console), typeof(ConsoleDef), typeof(ConsoleArt), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DimProperty = DependencyProperty.Register(
        nameof(Dim), typeof(bool), typeof(ConsoleArt), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public ConsoleDef? Console
    {
        get => (ConsoleDef?)GetValue(ConsoleProperty);
        set => SetValue(ConsoleProperty, value);
    }

    /** Consola bloqueada (sin carpeta de juegos): más apagada. */
    public bool Dim
    {
        get => (bool)GetValue(DimProperty);
        set => SetValue(DimProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var c = Console;
        if (c == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var (dw, dh) = c.Id switch
        {
            "gb" => (120.0, 196.0),
            "gbc" => (112.0, 184.0),
            "gba" => (200.0, 112.0),
            "ps1" => (200.0, 124.0),
            "psp" => (220.0, 100.0),
            "neogeo" => (220.0, 132.0),
            "md" => (220.0, 132.0),
            _ => (130.0, 210.0),
        };
        var scale = Math.Min(ActualWidth / dw, ActualHeight / dh);
        var ox = (ActualWidth - dw * scale) / 2;
        var oy = (ActualHeight - dh * scale) / 2;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, ox, oy));
        if (Dim) dc.PushOpacity(0.45);
        // Sombra suave en el suelo, para que la consola no «flote».
        dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0x70, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)), null,
            new Point(dw / 2, dh - 2), dw * 0.42, 6);
        switch (c.Id)
        {
            case "gb": DrawGameBoy(dc); break;
            case "gbc": DrawGameBoyColor(dc); break;
            case "gba": DrawGameBoyAdvance(dc); break;
            case "ps1": DrawPlayStation(dc); break;
            case "psp": DrawPsp(dc); break;
            case "neogeo": DrawNeoGeo(dc, VisualTreeHelper.GetDpi(this).PixelsPerDip); break;
            case "md": DrawMegaDrive(dc, VisualTreeHelper.GetDpi(this).PixelsPerDip); break;
            default: DrawArcade(dc); break;
        }
        if (Dim) dc.Pop();
        dc.Pop();
    }

    // ---------------------------------------------------------------- ayudas

    private static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static SolidColorBrush S(uint rgb) => Pal.Brush(C(rgb));

    private static LinearGradientBrush V(uint top, uint bottom) => new(C(top), C(bottom), 90);

    private static LinearGradientBrush D(uint a, uint b) => new(C(a), C(b), 45);

    private static Pen P(uint rgb, double w) => new(S(rgb), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private static void Rr(DrawingContext dc, Brush? fill, Pen? pen, double x, double y, double w, double h, double r) =>
        dc.DrawRoundedRectangle(fill, pen, new Rect(x, y, w, h), r, r);

    private static void Circle(DrawingContext dc, Brush? fill, Pen? pen, double cx, double cy, double r) =>
        dc.DrawEllipse(fill, pen, new Point(cx, cy), r, r);

    /** Un rectángulo con un radio distinto en cada esquina (la esquina de abajo a la derecha de la Game Boy...). */
    private static Geometry Corners(double x, double y, double w, double h, double tl, double tr, double br, double bl)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x + tl, y), true, true);
            c.LineTo(new Point(x + w - tr, y), true, false);
            c.ArcTo(new Point(x + w, y + tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(x + w, y + h - br), true, false);
            c.ArcTo(new Point(x + w - br, y + h), new Size(br, br), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(x + bl, y + h), true, false);
            c.ArcTo(new Point(x, y + h - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(x, y + tl), true, false);
            c.ArcTo(new Point(x + tl, y), new Size(tl, tl), 0, false, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    /** Una cruceta: dos barras cruzadas con un hoyuelo en el centro. */
    private static void Dpad(DrawingContext dc, double cx, double cy, double arm, double thick, uint color, uint recess)
    {
        Circle(dc, S(recess), null, cx, cy, arm + 3.5);
        var fill = V(color + 0x101010, color);
        Rr(dc, fill, null, cx - arm, cy - thick / 2, arm * 2, thick, 1.8);
        Rr(dc, fill, null, cx - thick / 2, cy - arm, thick, arm * 2, 1.8);
        Circle(dc, new RadialGradientBrush(C(color), C(color + 0x0C0C0C)), null, cx, cy, thick * 0.32);
    }

    private static void Rotated(DrawingContext dc, double angle, double cx, double cy, Action draw)
    {
        dc.PushTransform(new RotateTransform(angle, cx, cy));
        draw();
        dc.Pop();
    }

    private static readonly Brush Shadow = Pal.Brush(Color.FromArgb(0x50, 0, 0, 0));

    /** Un botón redondo con brillo arriba. */
    private static void Button3D(DrawingContext dc, double cx, double cy, double r, uint light, uint dark)
    {
        Circle(dc, Shadow, null, cx + 0.6, cy + 1.2, r);
        Circle(dc, new RadialGradientBrush(C(light), C(dark)) { GradientOrigin = new Point(0.35, 0.3), Center = new Point(0.4, 0.35) }, null, cx, cy, r);
    }

    // ---------------------------------------------------------------- Game Boy (1989): gris, vertical, esquina redondeada

    private static void DrawGameBoy(DrawingContext dc)
    {
        // Cuerpo gris claro con la famosa esquina de abajo a la derecha muy redondeada.
        dc.DrawGeometry(V(0xD6D7D1, 0xBDBEB8), P(0xA2A39D, 1), Corners(4, 2, 112, 190, 8, 8, 42, 8));
        // Rayas del borde de arriba (el interruptor de encendido).
        dc.DrawLine(P(0xA9AAA4, 1), new Point(8, 9), new Point(112, 9));
        Rr(dc, S(0xB0B1AB), null, 14, 3, 18, 3, 1.5);
        // Marco de la pantalla, gris oscuro, también con la esquina redondeada.
        dc.DrawGeometry(V(0x5D6070, 0x4C4F5D), null, Corners(12, 16, 96, 80, 6, 6, 20, 6));
        dc.DrawLine(new Pen(S(0x8C1C5E), 1.3), new Point(18, 22.5), new Point(102, 22.5));
        dc.DrawLine(new Pen(S(0x2D3088), 1.3), new Point(18, 25), new Point(102, 25));
        // Pantalla verde con un trocito de juego.
        Rr(dc, V(0xA4C40F, 0x8BAC0F), P(0x3E4250, 1.2), 30, 31, 60, 55, 1);
        var ink = S(0x306230);
        var mid = S(0x6E8E12);
        for (var i = 0; i < 6; i++) dc.DrawRectangle(ink, null, new Rect(31 + i * 10, 78, 9, 7));
        dc.DrawRectangle(mid, null, new Rect(64, 60, 10, 10));
        dc.DrawRectangle(ink, null, new Rect(65.5, 61.5, 7, 7));
        dc.DrawRectangle(ink, null, new Rect(40, 66, 6, 12));
        dc.DrawRectangle(ink, null, new Rect(39, 62, 8, 5));
        Circle(dc, mid, null, 80, 42, 4);
        // Piloto de las pilas.
        Circle(dc, new RadialGradientBrush(C(0xFF6B6B), C(0xC0141B)), null, 21, 52, 2.4);
        Rr(dc, S(0x6C7080), null, 17, 58, 8, 1.2, 0.6);
        // Rótulo (sin letras): una línea en relieve.
        Rr(dc, S(0xB3B4AE), null, 16, 101, 46, 4, 2);
        // Cruceta, A y B granates (en diagonal), Select y Start, y el altavoz.
        Dpad(dc, 30, 133, 13, 9, 0x26262A, 0xC5C6C0);
        Rotated(dc, -25, 90, 135, () => Rr(dc, S(0xC2C3BD), null, 69, 126, 42, 19, 9.5));
        Button3D(dc, 80, 140, 8.2, 0xB2306E, 0x7A1046);
        Button3D(dc, 100, 129, 8.2, 0xB2306E, 0x7A1046);
        Rotated(dc, -25, 46, 170, () => Rr(dc, S(0x8E8F99), null, 39, 168, 14, 4.5, 2.25));
        Rotated(dc, -25, 64, 170, () => Rr(dc, S(0x8E8F99), null, 57, 168, 14, 4.5, 2.25));
        for (var i = 0; i < 6; i++)
            Rotated(dc, -28, 96 + i * 3.6, 178, () => dc.DrawLine(P(0x9C9D97, 2.2), new Point(96 + i * 3.6, 169), new Point(96 + i * 3.6, 187)));
    }

    // ---------------------------------------------------------------- Game Boy Color (1998): morada, más pequeña

    private static void DrawGameBoyColor(DrawingContext dc)
    {
        // El puerto de infrarrojos arriba.
        Rr(dc, S(0x2A1B3A), null, 42, 1, 28, 7, 2);
        dc.DrawGeometry(V(0x7A4FB8, 0x4E2B80), P(0x3E2266, 1), Corners(4, 4, 104, 176, 12, 12, 32, 32));
        // Brillo del plástico.
        dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(0x38, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0), null,
            Corners(8, 8, 30, 160, 10, 4, 4, 24));
        // Marco negro y pantalla en color.
        Rr(dc, V(0x1D1B24, 0x121117), null, 10, 16, 92, 76, 9);
        Rr(dc, V(0x77C4F0, 0xC8ECFF), null, 24, 25, 64, 57, 1.5);
        Circle(dc, S(0xFFD84A), null, 76, 35, 5);
        dc.DrawRectangle(S(0x3FAE3F), null, new Rect(24, 70, 64, 12));
        dc.DrawRectangle(S(0x2E8A2E), null, new Rect(24, 70, 64, 2));
        dc.DrawRectangle(S(0xD9483B), null, new Rect(44, 56, 10, 14));
        dc.DrawRectangle(S(0xF2C29A), null, new Rect(45, 50, 8, 7));
        dc.DrawRectangle(S(0x3B5BD9), null, new Rect(62, 60, 12, 10));
        dc.DrawRectangle(S(0xFFFFFF), null, new Rect(30, 32, 14, 4));
        dc.DrawRectangle(S(0xFFFFFF), null, new Rect(34, 29, 8, 4));
        Circle(dc, new RadialGradientBrush(C(0xFF7070), C(0xB01020)), null, 17, 46, 2);
        // Cruceta, A y B morado oscuro, Select y Start, y el altavoz de puntos.
        Dpad(dc, 28, 122, 12, 8.5, 0x1E1A24, 0x5A3592);
        Button3D(dc, 76, 128, 8, 0x4A2C70, 0x2A1642);
        Button3D(dc, 94, 116, 8, 0x4A2C70, 0x2A1642);
        Rr(dc, S(0x2E1E48), null, 38, 156, 13, 4.5, 2.25);
        Rr(dc, S(0x2E1E48), null, 58, 156, 13, 4.5, 2.25);
        for (var row = 0; row < 3; row++)
        for (var col = 0; col < 3; col++)
            Circle(dc, S(0x3A2160), null, 84 + col * 5 + row * 1.5, 152 + row * 5, 1.4);
    }

    // ---------------------------------------------------------------- Game Boy Advance (2001): índigo, apaisada

    private static void DrawGameBoyAdvance(DrawingContext dc)
    {
        // Gatillos L y R detrás, arriba.
        Rr(dc, S(0x3A338A), null, 16, 3, 46, 14, 6);
        Rr(dc, S(0x3A338A), null, 138, 3, 46, 14, 6);
        // Cuerpo con los extremos redondos.
        Rr(dc, V(0x6457D6, 0x3F35A6), P(0x2F2885, 1), 6, 9, 188, 96, 44);
        Rr(dc, new LinearGradientBrush(Color.FromArgb(0x30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), null, 20, 12, 160, 30, 15);
        // Marco y pantalla.
        Rr(dc, V(0x2B2852, 0x1E1C3D), null, 56, 16, 88, 70, 7);
        Rr(dc, V(0xF6A05A, 0x6EC1F0), null, 64, 23, 72, 50, 1.5);
        Circle(dc, S(0xFFE27A), null, 118, 36, 6);
        dc.DrawRectangle(S(0x4A9B3B), null, new Rect(64, 63, 72, 10));
        dc.DrawRectangle(S(0x8B5A2B), null, new Rect(80, 52, 22, 6));
        dc.DrawRectangle(S(0xD9343B), null, new Rect(86, 42, 8, 10));
        Circle(dc, S(0x5BE05B), null, 62, 92, 1.8);
        // Cruceta a la izquierda; A y B a la derecha; Start y Select debajo; altavoz.
        Dpad(dc, 32, 52, 12, 8.5, 0x24224A, 0x5249BF);
        Button3D(dc, 172, 44, 8.4, 0xE4E1F6, 0xA9A3D6);
        Button3D(dc, 156, 58, 8.4, 0xE4E1F6, 0xA9A3D6);
        Circle(dc, S(0x2D2770), null, 30, 84, 3.4);
        Circle(dc, S(0x2D2770), null, 30, 95, 3.4);
        for (var row = 0; row < 3; row++)
        for (var col = 0; col < 4; col++)
            Circle(dc, S(0x332C86), null, 158 + col * 5, 80 + row * 5, 1.3);
    }

    // ---------------------------------------------------------------- PlayStation (1994): gris, vista de arriba y de lado

    private static void DrawPlayStation(DrawingContext dc)
    {
        const double left = 6, w = 188, top = 10, topH = 64, frontH = 44;
        const double frontTop = top + topH;
        var face = new StreamGeometry();
        using (var g = face.Open())
        {
            g.BeginFigure(new Point(left + 18, top), true, true);
            g.LineTo(new Point(left + w - 18, top), false, false);
            g.LineTo(new Point(left + w, frontTop), false, false);
            g.LineTo(new Point(left, frontTop), false, false);
        }
        face.Freeze();
        dc.DrawGeometry(V(0xE3E5EC, 0xCDD0DA), P(0xA9ADBC, 0.8), face);
        Rr(dc, V(0xBDC1CE, 0x9FA3B3), P(0x8A8FA1, 0.8), left, frontTop, w, frontH, 6);
        dc.DrawLine(P(0x8A8FA1, 1.2), new Point(left + 2, frontTop), new Point(left + w - 2, frontTop));
        // Tapa del disco: elipse hundida, la tapa y el eje.
        var cx = left + w * 0.52;
        var cy = top + topH * 0.52;
        dc.DrawEllipse(S(0x9DA2B4), null, new Point(cx, cy), 54, 25);
        dc.DrawEllipse(V(0xD5D8E1, 0xC2C6D2), null, new Point(cx, cy), 46, 20.5);
        dc.DrawEllipse(null, P(0xB1B5C3, 0.8), new Point(cx, cy), 36, 15.5);
        dc.DrawEllipse(S(0xA7ACBD), null, new Point(cx, cy), 9, 4.2);
        // Botones de abrir y de reiniciar, y el de encendido, a la izquierda.
        Circle(dc, V(0xB7BBC9, 0x9298AA), null, left + 26, top + 26, 5.2);
        Circle(dc, V(0xB7BBC9, 0x9298AA), null, left + 26, top + 44, 5.2);
        Circle(dc, S(0x52C48A), null, left + 38, top + 44, 1.6);
        // Delante: dos puertos de mando, dos ranuras de tarjeta de memoria.
        var py = frontTop + 13;
        Rr(dc, S(0x2B2F3F), null, left + 14, py, 30, 18, 3);
        Rr(dc, S(0x2B2F3F), null, left + 52, py, 30, 18, 3);
        Rr(dc, S(0x3C4152), null, left + 17, py + 3, 24, 4, 1);
        Rr(dc, S(0x3C4152), null, left + 55, py + 3, 24, 4, 1);
        Rr(dc, S(0x2B2F3F), null, left + 108, py + 5, 28, 6, 1.5);
        Rr(dc, S(0x2B2F3F), null, left + 142, py + 5, 28, 6, 1.5);
        // Rejillas laterales.
        for (var i = 0; i < 5; i++) dc.DrawLine(P(0x8E93A5, 1), new Point(left + 176 + i * 0.2, frontTop + 8 + i * 6), new Point(left + 184, frontTop + 8 + i * 6));
    }

    // ---------------------------------------------------------------- PSP (2004): negra y brillante, alargada

    private static void DrawPsp(DrawingContext dc)
    {
        // Gatillos L y R arriba.
        Rr(dc, S(0x4A4E58), null, 10, 8, 48, 8, 4);
        Rr(dc, S(0x4A4E58), null, 162, 8, 48, 8, 4);
        // Cuerpo negro brillante con los extremos redondos.
        Rr(dc, V(0x3A3D46, 0x101116), P(0x55596A, 0.8), 4, 11, 212, 82, 41);
        Rr(dc, new LinearGradientBrush(Color.FromArgb(0x2A, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), null, 30, 13, 160, 24, 12);
        // Pantalla ancha con un fondo de olas, como el menú de la consola.
        Rr(dc, S(0x050608), P(0x2B2E36, 0.8), 54, 18, 112, 66, 3);
        Rr(dc, V(0x2153A6, 0x0B1A3E), null, 58, 22, 104, 58, 1);
        var wave = new StreamGeometry();
        using (var g = wave.Open())
        {
            g.BeginFigure(new Point(58, 58), false, false);
            g.BezierTo(new Point(84, 44), new Point(120, 72), new Point(162, 50), true, true);
        }
        wave.Freeze();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xBF, 0xD8, 0xFF)), 1.4), wave);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), null, new Rect(66, 30, 18, 3));
        // Cruceta de cuatro botones sueltos y la palanca.
        Circle(dc, S(0x15161B), null, 30, 42, 16);
        var arrow = V(0x3A3D47, 0x22242B);
        var edge = P(0x5A5E6A, 0.6);
        Rr(dc, arrow, edge, 26, 28, 8, 9, 2);
        Rr(dc, arrow, edge, 26, 47, 8, 9, 2);
        Rr(dc, arrow, edge, 16, 38, 9, 8, 2);
        Rr(dc, arrow, edge, 35, 38, 9, 8, 2);
        Circle(dc, S(0x0E0F13), null, 30, 73, 8);
        Button3D(dc, 30, 73, 6, 0x50545F, 0x2A2C33);
        // △ ○ ✕ □ con sus colores.
        var bx = 190.0;
        var by = 42.0;
        Circle(dc, S(0x15161B), null, bx, by, 17);
        foreach (var (dx, dy) in new[] { (0.0, -10.5), (10.5, 0.0), (0.0, 10.5), (-10.5, 0.0) })
            Circle(dc, V(0x30333B, 0x1C1E24), P(0x4A4E58, 0.6), bx + dx, by + dy, 5.6);
        var tri = new StreamGeometry();
        using (var g = tri.Open())
        {
            g.BeginFigure(new Point(bx, by - 13.3), false, true);
            g.LineTo(new Point(bx + 2.7, by - 8.6), true, false);
            g.LineTo(new Point(bx - 2.7, by - 8.6), true, false);
        }
        tri.Freeze();
        dc.DrawGeometry(null, P(0x6FD3A6, 0.9), tri);
        Circle(dc, null, P(0xF06B6B, 0.9), bx + 10.5, by, 2.6);
        dc.DrawLine(P(0x7CA6F5, 0.9), new Point(bx - 2.3, by + 8.2), new Point(bx + 2.3, by + 12.8));
        dc.DrawLine(P(0x7CA6F5, 0.9), new Point(bx + 2.3, by + 8.2), new Point(bx - 2.3, by + 12.8));
        dc.DrawRectangle(null, P(0xF08BD0, 0.9), new Rect(bx - 12.8, by - 2.3, 4.6, 4.6));
        // Botones pequeños de abajo.
        foreach (var x in new[] { 70.0, 92.0, 118.0, 140.0 }) Rr(dc, S(0x2A2D35), P(0x4A4E58, 0.5), x, 87, 12, 3.6, 1.8);
        Circle(dc, S(0x3EA0FF), null, 186, 74, 1.4);
    }

    // ---------------------------------------------------------------- Recreativa (MAME): mueble con marquesina, pantalla y panel

    // ---------------------------------------------------------------- NEO-GEO AES (1990): consola negra y su mando de recreativa

    private static void DrawNeoGeo(DrawingContext dc, double pixelsPerDip)
    {
        // Consola: caja negra brillante, baja y ancha, con la ranura del cartucho arriba.
        Rr(dc, V(0x2C2C32, 0x0D0D10), P(0x3C3C44, 1), 8, 14, 204, 66, 9);
        Rr(dc, V(0x45454E, 0x24242A), null, 12, 16, 196, 12, 6);
        Rr(dc, S(0x050506), P(0x55555E, 0.8), 58, 18, 104, 6, 2);
        dc.DrawLine(P(0x1A1A1E, 1), new Point(14, 31), new Point(206, 31));
        // Rótulo «NEO·GEO» en blanco con el punto rojo.
        var face = new Typeface(new FontFamily("Arial Black, Segoe UI Black, Segoe UI"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
        void Word(string text, double x) =>
            dc.DrawText(new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 15, S(0xF4F4F6), pixelsPerDip), new Point(x, 40));
        Word("NEO", 20);
        Circle(dc, new RadialGradientBrush(C(0xFF6A6A), C(0xC8102E)), null, 61, 51, 3);
        Word("GEO", 67);
        // Rejilla de ventilación y piloto.
        for (var i = 0; i < 7; i++) Rr(dc, S(0x1C1C21), null, 140 + i * 8, 42, 4, 22, 2);
        Circle(dc, new RadialGradientBrush(C(0xFF7070), C(0xB0101A)), null, 197, 68, 2.4);

        // El mando de recreativa delante: palanca con bola roja y los botones A B C D (rojo, amarillo, verde y azul).
        Rr(dc, Shadow, null, 30, 82, 162, 46, 11);
        Rr(dc, V(0x33333A, 0x111114), P(0x4A4A52, 1), 28, 78, 162, 46, 11);
        Rr(dc, V(0x3E3E46, 0x26262C), null, 32, 80, 154, 10, 6);
        Circle(dc, S(0x0A0A0C), P(0x55555E, 0.8), 62, 104, 9);
        dc.DrawLine(new Pen(V(0xB8B8C0, 0x6E6E78), 3.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(62, 104), new Point(62, 90));
        Button3D(dc, 62, 88, 8, 0xFF6A6A, 0xB0101A);
        Button3D(dc, 104, 108, 6.5, 0xFF6B6B, 0xC21C24);
        Button3D(dc, 124, 103, 6.5, 0xFFE36B, 0xC9A010);
        Button3D(dc, 144, 100, 6.5, 0x7BE38A, 0x1E9A3A);
        Button3D(dc, 164, 99, 6.5, 0x74A8FF, 0x1F4FC8);
        Rr(dc, S(0x8A8A94), null, 140, 84, 12, 4, 2);
        Rr(dc, S(0x8A8A94), null, 158, 84, 12, 4, 2);
    }

    private static void DrawMegaDrive(DrawingContext dc, double pixelsPerDip)
    {
        // Consola: negra, ancha y baja, con el aro redondo en el centro (la ranura del cartucho dentro).
        Rr(dc, V(0x2A2A2E, 0x09090B), P(0x3A3A40, 1), 8, 12, 204, 70, 12);
        Rr(dc, V(0x38383E, 0x1A1A1E), null, 12, 14, 196, 40, 10);
        // Estrías a los lados del aro.
        for (var i = 0; i < 5; i++)
        {
            dc.DrawLine(P(0x060607, 1.4), new Point(18, 58 + i * 4.5), new Point(66, 58 + i * 4.5));
            dc.DrawLine(P(0x060607, 1.4), new Point(154, 58 + i * 4.5), new Point(202, 58 + i * 4.5));
        }
        // Interruptor (izquierda) y botón de reinicio (derecha), arriba.
        Rr(dc, S(0x050506), P(0x4A4A52, 0.7), 22, 26, 30, 9, 3);
        Rr(dc, V(0x9A9AA4, 0x5A5A64), null, 24, 27.5, 11, 6, 2);
        Rr(dc, S(0x050506), P(0x4A4A52, 0.7), 168, 26, 30, 9, 3);
        Rr(dc, V(0x9A9AA4, 0x5A5A64), null, 183, 27.5, 13, 6, 2);
        // El aro: base negra, anillo dorado con «16-BIT» y el hueco con la ranura.
        dc.DrawEllipse(V(0x2E2E34, 0x0C0C0E), P(0x46464E, 1), new Point(110, 44), 40, 30);
        dc.DrawEllipse(null, new Pen(new LinearGradientBrush(C(0xF6D77A), C(0xA8801E), 0), 3), new Point(110, 44), 34, 25);
        dc.DrawEllipse(V(0x141417, 0x050506), null, new Point(110, 44), 29, 21);
        Rr(dc, S(0x000000), P(0x55555E, 0.8), 84, 34, 52, 7, 2);
        var face = new Typeface(new FontFamily("Arial Black, Segoe UI Black, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
        var text = new FormattedText("16-BIT", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 8, new LinearGradientBrush(C(0xF6D77A), C(0xB8902A), 90), pixelsPerDip);
        dc.DrawText(text, new Point(110 - text.Width / 2, 46));
        // Piloto rojo y el control de volumen, delante a la izquierda.
        Circle(dc, new RadialGradientBrush(C(0xFF7070), C(0xB0101A)), null, 22, 74, 2.4);
        Rr(dc, S(0x050506), null, 30, 72, 22, 4, 2);
        Rr(dc, S(0x8A8A94), null, 36, 71, 5, 6, 1.5);

        // El mando de 3 botones delante: cruceta, Start y A B C en diagonal.
        void PadShape(Brush fill, Pen? pen, double dy)
        {
            var body = new CombinedGeometry(GeometryCombineMode.Union,
                new EllipseGeometry(new Point(80, 106 + dy), 24, 20),
                new CombinedGeometry(GeometryCombineMode.Union,
                    new EllipseGeometry(new Point(140, 106 + dy), 24, 20),
                    new RectangleGeometry(new Rect(80, 88 + dy, 60, 30), 8, 8)));
            dc.DrawGeometry(fill, pen, body);
        }
        PadShape(Shadow, null, 3);
        PadShape(V(0x34343A, 0x0E0E11), P(0x4A4A52, 1), 0);
        Dpad(dc, 78, 106, 9, 6.5, 0x1A1A1E, 0x050506);
        Rr(dc, V(0x5A5A64, 0x2E2E34), null, 103, 96, 14, 5, 2.5);
        Button3D(dc, 128, 114, 5.6, 0x55555E, 0x15151A);
        Button3D(dc, 141, 107, 5.6, 0x55555E, 0x15151A);
        Button3D(dc, 154, 100, 5.6, 0x55555E, 0x15151A);
    }

    private static void DrawArcade(DrawingContext dc)
    {
        // Mueble (con el canto naranja).
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            g.BeginFigure(new Point(14, 2), true, true);
            g.LineTo(new Point(116, 2), true, false);
            g.LineTo(new Point(118, 110), true, false);
            g.LineTo(new Point(120, 206), true, false);
            g.LineTo(new Point(10, 206), true, false);
            g.LineTo(new Point(12, 110), true, false);
        }
        body.Freeze();
        dc.DrawGeometry(V(0x2C2735, 0x16131C), new Pen(S(0xFF8A3D), 2.2), body);
        // Marquesina encendida, con un invasor.
        Rr(dc, V(0xFFE08A, 0xFF8A3D), null, 18, 7, 94, 24, 3);
        Rr(dc, new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)), null, 20, 8, 90, 6, 2);
        string[] invader = ["..#.....#..", "...#...#...", "..#######..", ".##.###.##.", "###########", "#.#######.#", "#.#.....#.#", "...##.##..."];
        for (var r = 0; r < invader.Length; r++)
        for (var col = 0; col < invader[r].Length; col++)
            if (invader[r][col] == '#') dc.DrawRectangle(S(0x5A1E00), null, new Rect(54 + col * 2, 11 + r * 2, 1.9, 1.9));
        // Pantalla con un trocito de matamarcianos.
        Rr(dc, S(0x0B0B0F), null, 18, 36, 94, 72, 6);
        Rr(dc, V(0x14224F, 0x1A0F33), null, 24, 42, 82, 58, 3);
        var star = S(0xC9D6FF);
        foreach (var (x, y) in new[] { (30.0, 48.0), (52.0, 46.0), (88.0, 52.0), (98.0, 70.0), (36.0, 80.0), (70.0, 60.0) })
            dc.DrawRectangle(star, null, new Rect(x, y, 1.2, 1.2));
        foreach (var x in new[] { 38.0, 52.0, 66.0, 80.0 })
        {
            dc.DrawRectangle(S(0x5BE05B), null, new Rect(x, 54, 7, 4));
            dc.DrawRectangle(S(0xFF5C7A), null, new Rect(x + 3, 64, 7, 4));
        }
        dc.DrawRectangle(S(0xFFD84A), null, new Rect(61, 90, 9, 4));
        dc.DrawRectangle(S(0xFFD84A), null, new Rect(64, 87, 3, 3));
        dc.DrawRectangle(S(0xFFFFFF), null, new Rect(65, 78, 1, 6));
        // Panel de mandos (sobresale): palanca roja y cuatro botones.
        var panel = new StreamGeometry();
        using (var g = panel.Open())
        {
            g.BeginFigure(new Point(8, 114), true, true);
            g.LineTo(new Point(122, 114), true, false);
            g.LineTo(new Point(127, 138), true, false);
            g.LineTo(new Point(3, 138), true, false);
        }
        panel.Freeze();
        dc.DrawGeometry(V(0x524761, 0x3A3245), P(0x241F2B, 0.8), panel);
        Circle(dc, S(0x1A171F), null, 30, 128, 6);
        dc.DrawLine(P(0x101010, 2.4), new Point(30, 128), new Point(29, 116));
        Button3D(dc, 29, 114, 6, 0xFF6A6A, 0xB0141B);
        Button3D(dc, 62, 126, 4.6, 0xFFE27A, 0xC99A00);
        Button3D(dc, 78, 122, 4.6, 0x7CF07C, 0x1E9A1E);
        Button3D(dc, 94, 126, 4.6, 0x7CB4FF, 0x1E5ACC);
        Button3D(dc, 110, 122, 4.6, 0xFF7CA8, 0xC0245A);
        // Puerta de las monedas, con las ranuras encendidas.
        Rr(dc, V(0x2A2531, 0x201C26), P(0x3E3746, 1), 36, 152, 58, 44, 3);
        Rr(dc, S(0xFF8A3D), null, 48, 160, 10, 15, 1.5);
        Rr(dc, S(0xFF8A3D), null, 72, 160, 10, 15, 1.5);
        dc.DrawLine(P(0x3A1A00, 1.2), new Point(53, 163), new Point(53, 172));
        dc.DrawLine(P(0x3A1A00, 1.2), new Point(77, 163), new Point(77, 172));
        Rr(dc, S(0x3E3746), null, 46, 184, 38, 3, 1.5);
    }
}
