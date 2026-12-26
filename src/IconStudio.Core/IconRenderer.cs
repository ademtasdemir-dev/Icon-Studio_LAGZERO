using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IconStudio.Core;

/// <summary>Zeichnet Icons als Vektor in jeder Größe neu. Zeichenfläche: 256 x 256 Einheiten.</summary>
public static class IconRenderer
{
    public static readonly int[] IcoSizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];

    static readonly Color Ink = C("#141416");
    static readonly Color Paper = C("#FFFDF7");

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static SolidColorBrush B(string hex) => B(C(hex));
    static Pen P(Color c, double w)
    {
        var p = new Pen(B(c), w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze(); return p;
    }
    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static Geometry G(string d) { var g = Geometry.Parse(d); g.Freeze(); return g; }

    /// <summary>Fertiges Icon inklusive Ordner-Symbol.</summary>
    public static BitmapSource Render(IconSpec spec, int size)
    {
        if (spec.Style == IconStyle.Original && MotifLoader.Load(spec.Motif)?.Get(size) is { } p && p.PixelWidth == size && p.PixelHeight == size)
            return Overlay(p, RenderBadge(size));
        return Rasterize(dc => Draw(dc, spec, size), size);
    }

    /// <summary>Legt das Ordner-Zeichen pixelgenau auf ein vorhandenes Icon, ohne es neu zu skalieren.</summary>
    static BitmapSource Overlay(BitmapSource under, BitmapSource over)
    {
        int n = under.PixelWidth, st = n * 4;
        byte[] a = new byte[st * n], b = new byte[st * n];
        new FormatConvertedBitmap(under, PixelFormats.Pbgra32, null, 0).CopyPixels(a, st, 0);
        over.CopyPixels(b, st, 0);
        for (var i = 0; i < a.Length; i += 4)
            for (int c = 0, inv = 255 - b[i + 3]; c < 4; c++) a[i + c] = (byte)Math.Min(255, b[i + c] + (a[i + c] * inv + 127) / 255);
        var r = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, a, st);
        r.Freeze();
        return r;
    }

    /// <summary>Nur das gelbe Ordner-Symbol, für Tests und Vorschau.</summary>
    public static BitmapSource RenderBadge(int size) => Rasterize(dc => Badge(dc, size), size);

    /// <summary>Kachel mit einem Symbol ohne Ordner-Zeichen, für die Motivauswahl.</summary>
    public static BitmapSource RenderSymbol(SymbolKind k, int size) => Rasterize(dc =>
    {
        var c = C(Palette.DefaultFor(new Motif(MotifKind.Symbol, k)));
        dc.DrawRoundedRectangle(B(c), null, new Rect(0, 0, 256, 256), 40, 40);
        dc.PushTransform(new TranslateTransform(8, 16)); Symbol(dc, k, false, c); dc.Pop();
    }, size);

    public static BitmapSource Rasterize(Action<DrawingContext> draw, int size)
    {
        var f = size <= 64 ? 4 : 2;
        var big = size * f;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(big / 256.0, big / 256.0));
            draw(dc);
            dc.Pop();
        }
        var rtb = new RenderTargetBitmap(big, big, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(v);
        var src = new byte[big * big * 4];
        rtb.CopyPixels(src, big * 4, 0);
        var dst = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                for (var ch = 0; ch < 4; ch++)
                {
                    var sum = 0;
                    for (var j = 0; j < f; j++)
                        for (var i = 0; i < f; i++) sum += src[((y * f + j) * big + x * f + i) * 4 + ch];
                    dst[(y * size + x) * 4 + ch] = (byte)((sum + f * f / 2) / (f * f));
                }
        var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, dst, size * 4);
        bmp.Freeze();
        return bmp;
    }

    // ---------------------------------------------------------------- Aufbau

    static void Draw(DrawingContext dc, IconSpec s, int size, bool badge = true)
    {
        var img = s.Motif.Kind == MotifKind.Inhalt ? null : MotifLoader.Load(s.Motif);
        var pic = img?.Get(size);
        if (s.Style == IconStyle.Original && pic != null) Contain(dc, pic, new Rect(0, 0, 256, 256));
        else
        {
            var number = s.Style == IconStyle.Ringbuch && !string.IsNullOrWhiteSpace(s.Number) ? s.Number.Trim() : null;
            var c = new Ctx(img, pic, s.Motif.Kind == MotifKind.Inhalt ? Content.Parts(s.Motif) : null,
                // Fehlt das Bild inzwischen, bleibt ein neutrales Symbol statt einer leeren Fläche.
                s.Motif.Kind == MotifKind.Symbol ? s.Motif.Symbol : SymbolKind.Allgemein,
                C(s.Color ?? Palette.DefaultFor(s.Motif)), s.Color != null, number,
                // In kleinen Größen wäre Text nur Matsch.
                size > 40 && number == null && !string.IsNullOrWhiteSpace(s.Label) ? s.Label.Trim() : null, size);
            switch (s.Style)
            {
                case IconStyle.Comic: Comic(dc, c); break;
                case IconStyle.Foto: Foto(dc, c); break;
                case IconStyle.AppLogo: AppLogo(dc, c); break;
                case IconStyle.Ringbuch: Ringbuch(dc, c); break;
                default: Schlicht(dc, c); break;
            }
        }
        if (badge) Badge(dc, size);
    }

    sealed record Ctx(MotifImage? Img, BitmapSource? Pic, List<Content.Part>? Parts, SymbolKind Sym, Color Col, bool Chosen, string? Number, string? Label, int Size)
    {
        public bool IsPhoto => Pic != null && !Img!.IsLogo;
        public bool HasLabel => Label != null;
    }

    static void Comic(DrawingContext dc, Ctx c)
    {
        var w = c.Size <= 24 ? 16.0 : 11.5;
        var r = new Rect(w / 2, w / 2, 256 - w, 256 - w);
        dc.PushClip(new RectangleGeometry(r, 38, 38));
        dc.DrawRectangle(B(c.Pic == null && c.Parts == null || c.Chosen ? c.Col : C("#F3F4F6")), null, r);
        if (c.IsPhoto) dc.DrawImage(Vivid(c.Pic!), r);
        else if (c.Parts != null) Grid(dc, c, c.HasLabel ? new Rect(22, 72, 212, 162) : new Rect(22, 22, 212, 212), true);
        else if (c.Pic != null) Contain(dc, c.Pic, c.HasLabel ? new Rect(34, 70, 150, 142) : new Rect(34, 28, 176, 176));
        else Fit(dc, c.Sym, true, c.Col, c.HasLabel ? Below : Full);
        if (c.HasLabel) Label(dc, c.Label!, new Rect(0, 0, 256, 62), B(Ink), Brushes.White, 8);
        dc.Pop();
        dc.DrawRoundedRectangle(null, P(Ink, w), r, 38, 38);
    }

    static void Foto(DrawingContext dc, Ctx c)
    {
        // Wie ein Papierabzug: weißer Rand, feiner Schatten.
        for (var i = 3; i >= 1; i--) dc.DrawRoundedRectangle(B(Color.FromArgb(28, 0, 0, 0)), null, new Rect(6 - i, 7 - i, 244 + 2 * i, 244 + 2 * i), 14 + i, 14 + i);
        dc.DrawRoundedRectangle(Brushes.White, P(C("#C9CCD1"), 2), new Rect(6, 5, 244, 244), 14, 14);
        var r = new Rect(20, 19, 216, 216);
        dc.PushClip(new RectangleGeometry(r, 5, 5));
        var paint = c.Pic == null && c.Parts == null;
        if (paint) dc.DrawRectangle(new LinearGradientBrush(Mix(c.Col, Colors.White, .22), Mix(c.Col, Colors.Black, .12), 90), null, r);
        else dc.DrawRectangle(B("#E6E9ED"), null, r);
        if (c.IsPhoto) dc.DrawImage(c.Pic, r);
        else if (c.Parts != null) Grid(dc, c, c.HasLabel ? new Rect(28, 76, 200, 151) : new Rect(28, 27, 200, 200), false);
        else if (c.Pic != null) Contain(dc, c.Pic, c.HasLabel ? new Rect(44, 74, 134, 130) : new Rect(44, 38, 158, 158));
        else Fit(dc, c.Sym, false, c.Col, c.HasLabel ? new Rect(32, 74, 156, 130) : new Rect(39, 41, 168, 155));
        if (c.HasLabel) Label(dc, c.Label!, new Rect(20, 19, 216, 50), B(paint ? Mix(c.Col, Colors.Black, .38) : Color.FromArgb(205, 20, 22, 26)), Brushes.White);
        dc.Pop();
    }

    static void Schlicht(DrawingContext dc, Ctx c)
    {
        var r = new Rect(3, 3, 250, 250);
        var clip = new RectangleGeometry(r, 52, 52);
        dc.PushClip(clip);
        dc.DrawRectangle(B(c.Pic == null && c.Parts == null || c.Chosen ? c.Col : C("#2A2D33")), null, r);
        if (c.IsPhoto) dc.DrawImage(c.Pic, r);
        else if (c.Parts != null) Grid(dc, c, c.HasLabel ? new Rect(24, 72, 208, 160) : new Rect(24, 24, 208, 208), false);
        else if (c.Pic != null) Contain(dc, c.Pic, c.HasLabel ? new Rect(36, 74, 144, 138) : new Rect(40, 34, 164, 164));
        else Fit(dc, c.Sym, false, c.Col, c.HasLabel ? Below : Full);
        if (c.HasLabel) Label(dc, c.Label!, new Rect(3, 3, 250, 62), c.IsPhoto ? B(Color.FromArgb(190, 20, 22, 26)) : null, Brushes.White, 8);
        dc.Pop();
        if (c.IsPhoto) dc.DrawGeometry(null, P(Color.FromArgb(70, 0, 0, 0), 3), clip);
    }

    static void AppLogo(DrawingContext dc, Ctx c)
    {
        dc.DrawRoundedRectangle(B("#F6F7F9"), P(C("#B9BEC6"), 4), new Rect(4, 4, 248, 248), 52, 52);
        var area = c.HasLabel ? new Rect(28, 70, 156, 146) : new Rect(30, 26, 180, 180);
        if (c.Parts != null) Grid(dc, c, c.HasLabel ? new Rect(24, 72, 208, 160) : new Rect(24, 24, 208, 208), false);
        else if (c.Pic == null) Fit(dc, c.Sym, false, C("#F6F7F9"), c.HasLabel ? Below : Full, c.Col);
        else if (!c.IsPhoto) Contain(dc, c.Pic, area);
        else { dc.PushClip(new RectangleGeometry(area, 24, 24)); dc.DrawImage(Crop(c.Pic, area.Width / area.Height), area); dc.Pop(); }
        if (c.HasLabel) Label(dc, c.Label!, new Rect(6, 8, 244, 58), null, B(c.Pic == null && c.Parts == null ? Mix(c.Col, Colors.Black, .15) : C("#23252A")), 4);
    }

    static void Ringbuch(DrawingContext dc, Ctx c)
    {
        var tiny = c.Size <= 24;
        var w = tiny ? 14.0 : 11.0;
        var r = new Rect(10, w / 2, 246 - w / 2, 256 - w);
        dc.PushClip(new RectangleGeometry(r, 28, 28));
        dc.DrawRectangle(B(c.Pic == null ? "#F5EFE0" : "#F3F4F6"), null, r);
        if (c.IsPhoto) dc.DrawImage(c.Pic, new Rect(20, 5, 246, 246));
        else if (c.Parts != null) Grid(dc, c, c.HasLabel ? new Rect(56, 74, 184, 160) : new Rect(56, 20, 184, 214), true);
        else if (c.Pic != null) Contain(dc, c.Pic, c.HasLabel ? new Rect(56, 72, 140, 140) : new Rect(56, 34, 164, 164));
        else Fit(dc, c.Sym, true, c.Col, c.HasLabel ? new Rect(54, 72, 150, 136) : new Rect(55, 41, 172, 158));
        if (c.HasLabel) { dc.DrawRoundedRectangle(Brushes.White, P(Ink, 5), new Rect(62, 20, 176, 46), 8, 8); Label(dc, c.Label!, new Rect(66, 20, 168, 46), null, B(Ink)); }
        dc.DrawRectangle(B(c.Col), null, new Rect(10, 0, tiny ? 44 : 32, 256));
        if (!tiny) dc.DrawRectangle(B(Color.FromArgb(70, 0, 0, 0)), null, new Rect(42, 0, 4, 256));
        dc.Pop();
        dc.DrawRoundedRectangle(null, P(Ink, w), r, 28, 28);

        var rings = c.Size <= 24 ? 3 : c.Size <= 40 ? 4 : 6;
        var step = 256.0 / rings;
        var rh = tiny ? 24 : c.Size <= 40 ? 18 : 13;
        for (var i = 0; i < rings; i++)
            dc.DrawRoundedRectangle(B("#F5F5F5"), P(Ink, tiny ? 7 : 3.5), new Rect(2, step * (i + .5) - rh / 2.0, tiny ? 56 : 46, rh), rh / 2.0, rh / 2.0);

        if (c.Number == null) return;
        var rad = tiny ? 60.0 : c.Size <= 40 ? 50 : 42;
        var ctr = new Point(252 - rad, 4 + rad);
        dc.DrawEllipse(B(c.Col), P(Colors.White, tiny ? 9 : 8), ctr, rad - 4, rad - 4);
        TextIn(dc, c.Number, new Rect(ctr.X - rad * .68, ctr.Y - rad * .53, rad * 1.36, rad * 1.06), Brushes.White, true);
    }

    // ---------------------------------------------------------------- Bausteine

    static readonly Rect Full = new(22, 24, 196, 180), Below = new(18, 68, 180, 146);

    /// <summary>Symbol in einen Bereich einpassen. Seine eigene Fläche ist rund 196 x 180 mit Mitte bei 120, 114.</summary>
    static void Fit(DrawingContext dc, SymbolKind k, bool comic, Color bg, Rect a, Color? flat = null)
    {
        var f = Math.Min(a.Width / 196, a.Height / 180);
        dc.PushTransform(new MatrixTransform(f, 0, 0, f, a.X + a.Width / 2 - 120 * f, a.Y + a.Height / 2 - 114 * f));
        Symbol(dc, k, comic, bg, flat);
        dc.Pop();
    }

    /// <summary>Bis zu drei kleine Bilder; unten rechts bleibt der Platz für das Ordner-Zeichen.</summary>
    static void Grid(DrawingContext dc, Ctx c, Rect a, bool comic)
    {
        var g = c.Size <= 24 ? 16.0 : 9;
        double w = (a.Width - g) / 2, h = (a.Height - g) / 2;
        var cells = c.Parts!.Count switch
        {
            1 => new[] { a },
            2 => [new Rect(a.X, a.Y, w, a.Height), new Rect(a.X + w + g, a.Y, w, h)],
            _ => [new Rect(a.X, a.Y, w, h), new Rect(a.X + w + g, a.Y, w, h), new Rect(a.X, a.Y + h + g, w, h)]
        };
        for (var i = 0; i < cells.Length; i++)
        {
            var r = cells[i];
            var p = c.Parts[i];
            var photo = p.Photo == null ? null : MotifLoader.Load(new Motif(MotifKind.Foto, Path: p.Photo))?.Get(256);
            var col = C(Palette.DefaultFor(new Motif(MotifKind.Symbol, p.Kind)));
            dc.PushClip(new RectangleGeometry(r, 15, 15));
            if (photo != null) dc.DrawImage(Crop(comic ? Vivid(photo) : photo, r.Width / r.Height), r);
            else
            {
                dc.DrawRectangle(B(col), null, r);
                Fit(dc, p.Kind, comic, col, new Rect(r.X + 6, r.Y + 6, r.Width - 12, r.Height - 12));
            }
            dc.Pop();
            if (comic) dc.DrawRoundedRectangle(null, P(Ink, 6), r, 15, 15);
        }
    }

    static void Label(DrawingContext dc, string t, Rect r, Brush? band, Brush ink, double drop = 0)
    {
        if (band != null) dc.DrawRectangle(band, null, r);
        TextIn(dc, t, new Rect(r.X + r.Width * .09, r.Y + r.Height * .16 + drop, r.Width * .82, r.Height * .68), ink);
    }

    /// <summary>Schreibt Text so groß wie möglich mittig in den Bereich.</summary>
    static void TextIn(DrawingContext dc, string t, Rect a, Brush ink, bool tight = false)
    {
        var ft = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, tight ? FontWeights.Black : FontWeights.Bold, FontStretches.Normal), 100, ink, 1);
        var g = ft.BuildGeometry(new Point(0, 0));
        var b = g.Bounds;
        if (b.IsEmpty) return;
        // Ober- und Unterlängen einrechnen, damit „Bilder“ und „Programme“ gleich groß wirken.
        double top = tight ? b.Y : ft.Baseline - 73, height = tight ? b.Height : 95;
        var k = Math.Min(a.Height / height, a.Width / b.Width);
        var cy = tight ? top + height / 2 : ft.Baseline - 35;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, a.X + a.Width / 2 - (b.X + b.Width / 2) * k, a.Y + a.Height / 2 - cy * k));
        dc.DrawGeometry(ink, null, g);
        dc.Pop();
    }

    /// <summary>Mittiger Ausschnitt mit gewünschtem Seitenverhältnis.</summary>
    static BitmapSource Crop(BitmapSource s, double ratio)
    {
        int w = s.PixelWidth, h = s.PixelHeight;
        int cw = Math.Clamp((int)(h * ratio), 1, w), ch = Math.Clamp((int)(w / ratio), 1, h);
        return cw == w && ch == h ? s : new CroppedBitmap(s, new Int32Rect((w - cw) / 2, (h - ch) / 2, cw, ch));
    }

    /// <summary>Kachel ohne Ordner-Zeichen, für die Motivauswahl.</summary>
    public static BitmapSource RenderMotif(Motif m, int size) => Rasterize(dc => Draw(dc, new IconSpec(m, IconStyle.Schlicht), size, false), size);

    // ---------------------------------------------------------------- Ordner-Symbol

    static readonly Geometry FolderBack = G("M4,14 Q4,5 13,5 L35,5 Q39,5 42,8 L50,16 L87,16 Q96,16 96,25 L96,68 Q96,77 87,77 L13,77 Q4,77 4,68 Z");
    static readonly Geometry FolderFront = G("M4,36 Q4,28 12,28 L88,28 Q96,28 96,36 L96,68 Q96,77 87,77 L13,77 Q4,77 4,68 Z");

    /// <summary>Immer gleiches gelbes Ordner-Zeichen unten rechts. In kleinen Größen größer, damit es lesbar bleibt.</summary>
    static void Badge(DrawingContext dc, int size)
    {
        var w = size <= 24 ? 160.0 : size <= 40 ? 134 : 112;
        var k = w / 108;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, 256 - 104 * k, 256 - 85 * k));
        dc.DrawGeometry(Brushes.White, P(Colors.White, 15), FolderBack);
        dc.DrawGeometry(B("#E09A00"), P(C("#4A3200"), size <= 24 ? 7 : 5), FolderBack);
        dc.DrawGeometry(B("#FFCB3D"), P(C("#4A3200"), size <= 24 ? 5 : 4), FolderFront);
        dc.Pop();
    }

    // ---------------------------------------------------------------- Bilder

    static void Contain(DrawingContext dc, BitmapSource s, Rect a)
    {
        var k = Math.Min(a.Width / s.PixelWidth, a.Height / s.PixelHeight);
        double w = s.PixelWidth * k, h = s.PixelHeight * k;
        dc.DrawImage(s, new Rect(a.X + (a.Width - w) / 2, a.Y + (a.Height - h) / 2, w, h));
    }

    /// <summary>Kräftigere Farben für den Comic-Stil.</summary>
    static BitmapSource Vivid(BitmapSource s)
    {
        int w = s.PixelWidth, h = s.PixelHeight;
        var px = new byte[w * h * 4];
        new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
        for (var i = 0; i < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2], l = .114 * b + .587 * g + .299 * r;
            px[i] = F(b); px[i + 1] = F(g); px[i + 2] = F(r);
            byte F(double v) => (byte)Math.Clamp((l + (v - l) * 1.4 - 128) * 1.14 + 130, 0, 255);
        }
        var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        o.Freeze();
        return o;
    }

    // ---------------------------------------------------------------- Symbole

    /// <param name="comic">true: farbig mit Tuschekontur. false: einfarbig, Lücken in der Hintergrundfarbe.</param>
    static void Symbol(DrawingContext dc, SymbolKind k, bool comic, Color bg, Color? flat = null)
    {
        var main = flat ?? Colors.White;
        var pen = comic ? P(Ink, 8) : P(bg, 7);
        void S(Geometry g, string comicFill, bool on = true) => dc.DrawGeometry(comic ? B(comicFill) : B(on ? main : bg), pen, g);
        void F(Geometry g, string comicFill, bool on = false) => dc.DrawGeometry(comic ? B(comicFill) : B(on ? main : bg), null, g);
        static Geometry R(double x, double y, double w, double h, double r) { var g = new RectangleGeometry(new Rect(x, y, w, h), r, r); g.Freeze(); return g; }
        static Geometry E(double x, double y, double rx, double ry) { var g = new EllipseGeometry(new Point(x, y), rx, ry); g.Freeze(); return g; }

        // Blatt mit dem Namen der Dateisorte darauf
        void Page(string name, string c)
        {
            S(G("M50,36 Q50,24 62,24 L142,24 L186,68 L186,192 Q186,204 174,204 L62,204 Q50,204 50,192 Z"), "#FFFDF7");
            S(G("M142,24 L142,58 Q142,68 152,68 L186,68 Z"), "#B9C4D6");
            foreach (var y in new[] { 56, 78 }) F(R(70, y, 54, 9, 4), "#8A94A6");
            S(R(30, 100, 176, 72, 10), c, false);
            TextIn(dc, name, new Rect(40, 106, 156, 60), comic ? Brushes.White : B(main));
        }

        switch (k)
        {
            case SymbolKind.Bilder:
                S(R(34, 48, 172, 132, 14), "#FFFDF7");
                F(R(48, 62, 144, 104, 5), "#8FCBF0", true);
                F(E(84, 92, 15, 15), "#FFD24A");
                F(G("M48,166 L48,152 L92,112 L120,138 L148,104 L192,146 L192,166 Z"), "#4D8B3F");
                break;
            case SymbolKind.Musik:
                Geometry n = Geometry.Combine(E(78, 164, 27, 21), R(91, 62, 14, 104, 4), GeometryCombineMode.Union, null);
                n = Geometry.Combine(n, E(156, 146, 27, 21), GeometryCombineMode.Union, null);
                n = Geometry.Combine(n, R(169, 44, 14, 104, 4), GeometryCombineMode.Union, null);
                n = Geometry.Combine(n, G("M91,60 L183,38 L183,72 L91,94 Z"), GeometryCombineMode.Union, null);
                S(n, "#FFD24A");
                break;
            case SymbolKind.Dokumente:
                S(G("M58,40 Q58,30 68,30 L138,30 L178,70 L178,186 Q178,196 168,196 L68,196 Q58,196 58,186 Z"), "#FFFDF7");
                S(G("M138,30 L138,62 Q138,70 146,70 L178,70 Z"), "#B9C4D6");
                foreach (var y in new[] { 92, 116, 140, 164 }) F(R(78, y, y == 164 ? 44 : 80, 10, 5), "#5A6478");
                break;
            case SymbolKind.Videos:
                S(R(36, 92, 168, 100, 12), "#FFFDF7");
                dc.PushTransform(new RotateTransform(-10, 40, 92));
                S(R(36, 54, 168, 32, 6), "#2B2E35");
                foreach (var x in new[] { 60, 108, 156 }) F(G($"M{x},58 L{x + 20},58 L{x + 8},82 L{x - 12},82 Z"), "#FFFDF7");
                dc.Pop();
                F(G("M98,114 Q98,108 104,111 L146,137 Q151,141 146,145 L104,171 Q98,174 98,168 Z"), "#C8322B");
                break;
            case SymbolKind.Downloads:
                S(G("M40,132 Q40,126 46,126 L62,126 Q68,126 68,132 L68,164 L172,164 L172,132 Q172,126 178,126 L194,126 Q200,126 200,132 L200,182 Q200,192 190,192 L50,192 Q40,192 40,182 Z"), "#B9C4D6");
                S(G("M104,40 Q104,34 110,34 L130,34 Q136,34 136,40 L136,88 L162,88 Q172,88 165,96 L126,140 Q120,146 114,140 L75,96 Q68,88 78,88 L104,88 Z"), "#FFD24A");
                break;
            case SymbolKind.Archiv:
                S(R(44, 88, 152, 100, 10), "#D6AA6E");
                S(R(32, 50, 176, 44, 10), "#EBC487");
                S(R(92, 114, 56, 22, 8), "#FFFDF7", false);
                break;
            case SymbolKind.Bauen:
                Geometry gear = Gear(146, 92, 60, 46);
                S(Geometry.Combine(gear, E(146, 92, 20, 20), GeometryCombineMode.Exclude, null), "#FFD24A");
                dc.PushTransform(new RotateTransform(-45, 90, 146));
                S(R(74, 140, 104, 22, 8), "#BE8250");
                S(R(34, 112, 44, 78, 9), "#96A0AF");
                dc.Pop();
                break;
            case SymbolKind.Pdf: Page("PDF", "#C8322B"); break;
            case SymbolKind.Word: Page("Word", "#2B5FB4"); break;
            case SymbolKind.Excel: Page("Excel", "#2E7D4F"); break;
            case SymbolKind.Praesentation: Page("PPT", "#C4521F"); break;
            case SymbolKind.Text: Page("Text", "#5C6673"); break;
            case SymbolKind.Code:
                S(R(32, 44, 176, 140, 14), "#2B2E35");
                F(G("M96,82 L64,114 L96,146 L106,136 L84,114 L106,92 Z"), "#FFD24A");
                F(G("M144,82 L176,114 L144,146 L134,136 L156,114 L134,92 Z"), "#FFD24A");
                break;
            case SymbolKind.Programme:
                S(R(32, 44, 176, 140, 14), "#FFFDF7");
                F(R(44, 74, 152, 8, 3), "#5A6478");
                foreach (var x in new[] { 52, 72, 92 }) F(E(x, 62, 6, 6), "#C8322B");
                foreach (var (x, c) in new[] { (54, "#2F86C9"), (102, "#4D8B3F"), (150, "#D17A24") }) F(R(x, 104, 36, 36, 7), c);
                break;
            case SymbolKind.Ordner:
                S(G("M34,62 Q34,50 46,50 L92,50 Q98,50 102,55 L114,68 L194,68 Q206,68 206,80 L206,172 Q206,184 194,184 L46,184 Q34,184 34,172 Z"), "#FFD24A");
                break;
            default:
                S(Star(120, 116, 84, 38), "#FFFDF7");
                break;
        }
    }

    static Geometry Gear(double cx, double cy, double ro, double ri)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < 16; i++)
            {
                double a = i * Math.PI / 8, r = i % 2 == 0 ? ro : ri;
                foreach (var da in new[] { -.13, .13 })
                {
                    var p = new Point(cx + r * Math.Cos(a + da), cy + r * Math.Sin(a + da));
                    if (i == 0 && da < 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
                }
            }
        g.Freeze();
        return g;
    }

    static Geometry Star(double cx, double cy, double ro, double ri)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? ro : ri;
                var p = new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
            }
        g.Freeze();
        return g;
    }

    // ---------------------------------------------------------------- Programm-Icon

    /// <summary>Icon des Programms selbst: gelber Ordner mit L|Z auf dunkler Kachel.</summary>
    public static BitmapSource RenderAppIcon(int size) => Rasterize(dc =>
    {
        var tiny = size <= 24;
        dc.DrawRoundedRectangle(B("#101216"), null, new Rect(2, 2, 252, 252), 50, 50);
        var k = tiny ? 2.3 : 2.0;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, 128 - 50 * k, 128 - 41 * k));
        dc.DrawGeometry(B("#D99400"), null, FolderBack);
        dc.DrawGeometry(B("#FFCB3D"), null, FolderFront);
        dc.DrawGeometry(null, P(C("#101216"), 2.5), G("M4,28 L96,28"));
        if (!tiny)
        {
            var ink = B("#101216");
            dc.DrawGeometry(ink, null, G("M22,39 L28.5,39 L28.5,60 L41,60 L41,66 L22,66 Z"));
            dc.DrawGeometry(ink, null, G("M47.4,34 L52.6,34 L52.6,71 L47.4,71 Z"));
            dc.DrawGeometry(ink, null, G("M59,39 L79,39 L79,44.5 L67.5,60 L79.5,60 L79.5,66 L58.5,66 L58.5,60.5 L70,45 L59,45 Z"));
        }
        else dc.DrawGeometry(B("#101216"), null, G("M45,36 L55,36 L55,69 L45,69 Z"));
        dc.Pop();
    }, size);
}
