using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>Vector drawing shared by the desktop controls. Sizes are 96-DPI units multiplied by the control's scale.</summary>
internal static class Draw
{
    private static readonly Dictionary<(float Size, bool Strong), Font> Fonts = [];

    // Icons on a 24 x 24 grid. M and L take a point, Z closes, O is a circle (x y r), R a rounded box (x y w h r).
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["check"] = "O 12 12 10 M 7.5 12.5 L 10.7 15.5 L 16.5 9",
        ["wait"] = "O 12 12 10 M 12 6.5 L 12 12 L 15.5 14.5",
        ["alert"] = "O 12 12 10 M 12 6.5 L 12 13 M 12 16.6 L 12 17",
        ["copy"] = "R 8 7 12 14 2 M 16 7 L 16 3 L 4 3 L 4 17 L 8 17",
        ["trash"] = "M 4 6 L 20 6 M 9 6 L 9 3 L 15 3 L 15 6 M 6 6 L 7 21 L 17 21 L 18 6 M 10 10 L 10 17 M 14 10 L 14 17",
        ["refresh"] = "M 20 4 L 20 9 L 15 9 M 20 9 L 17 6 L 12 4 L 7 6 L 4 11 M 4 20 L 4 15 L 9 15 M 4 15 L 7 18 L 12 20 L 17 18 L 20 13",
        ["tray"] = "M 12 3 L 12 15 M 7.5 10.5 L 12 15 L 16.5 10.5 M 3 15 L 3 21 L 21 21 L 21 15",
        ["phone"] = "R 6 2 12 20 2.5 M 11 19 L 13 19",
        ["tablet"] = "R 3.5 2 17 20 2 M 11 19 L 13 19",
        ["laptop"] = "R 4 5 16 11 1.5 M 2 19.5 L 22 19.5 L 20 16 L 4 16 Z",
        ["shield"] = "M 12 2.5 L 20 5.5 L 20 12 L 17 18 L 12 21.5 L 7 18 L 4 12 L 4 5.5 Z",
        ["ribbon"] = "O 12 8.5 6 O 12 8.5 2 M 8.5 13.5 L 7 21.5 L 12 18.5 L 17 21.5 L 15.5 13.5",
        ["key"] = "O 15.5 8.5 5.5 M 11.5 12.5 L 3 21 L 3 17.5 M 6.5 17.5 L 9 20 O 17 7 0.8",
        ["document"] = "M 5 2.5 L 14 2.5 L 19 7.5 L 19 21.5 L 5 21.5 Z M 14 2.5 L 14 7.5 L 19 7.5 M 8.5 12 L 15.5 12 M 8.5 16 L 15.5 16",
        ["qr"] = "R 3 3 7 7 1 R 14 3 7 7 1 R 3 14 7 7 1 M 14 14 L 14 17 M 18 14 L 21 14 M 21 18 L 21 21 L 17 21 L 17 18",
        ["right"] = "M 9 5 L 16 12 L 9 19",
        ["left"] = "M 15 5 L 8 12 L 15 19",
        ["down"] = "M 5 9 L 12 16 L 19 9",
        ["minimize"] = "M 4 12 L 20 12",
        ["close"] = "M 5 5 L 19 19 M 19 5 L 5 19"
    };

    /// <summary>Pixels per design unit on the control's current monitor.</summary>
    internal static float Scale(Control control) => control.FindForm() is StatusForm form
        ? form.LayoutScale : control.DeviceDpi / 96f * Theme.TextScale;

    /// <summary>A cached UI font in physical pixels, so text always matches the scaled layout.</summary>
    internal static Font Font(float pixels, bool strong = false)
    {
        if (!Fonts.TryGetValue((pixels, strong), out Font? font))
            Fonts[(pixels, strong)] = font = new Font(strong ? "Segoe UI Semibold" : "Segoe UI", pixels, GraphicsUnit.Pixel);
        return font;
    }

    /// <summary>A closed rounded rectangle.</summary>
    internal static GraphicsPath Round(RectangleF box, float radius)
    {
        GraphicsPath path = new();
        float d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(box.Width, box.Height)));
        path.AddArc(box.Left, box.Top, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Fill and outline a rounded box that stays inside the given bounds.</summary>
    internal static void Box(Graphics g, RectangleF bounds, float radius, Color top, Color bottom, Color border, float width)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bounds.Inflate(-width / 2 - 0.5f, -width / 2 - 0.5f);
        if (bounds.Width < 1 || bounds.Height < 1) return;
        using GraphicsPath path = Round(bounds, radius);
        using LinearGradientBrush fill = new(RectangleF.Inflate(bounds, 1, 1), top, bottom, 90f);
        using Pen pen = new(border, width);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }

    /// <summary>Draw literal text. Ampersands are never treated as access keys.</summary>
    internal static void Text(Graphics g, string text, Font font, Color color, RectangleF bounds,
        StringAlignment align = StringAlignment.Near, StringAlignment line = StringAlignment.Center, bool wrap = false)
    {
        TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping |
            TextFormatFlags.PreserveGraphicsTranslateTransform;
        flags |= wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine;
        flags |= align switch
        {
            StringAlignment.Center => TextFormatFlags.HorizontalCenter,
            StringAlignment.Far => TextFormatFlags.Right,
            _ => TextFormatFlags.Left
        };
        flags |= line switch
        {
            StringAlignment.Center => TextFormatFlags.VerticalCenter,
            StringAlignment.Far => TextFormatFlags.Bottom,
            _ => TextFormatFlags.Top
        };
        // Use the same native GDI renderer as standard WinForms labels and input fields.
        TextRenderer.DrawText(g, text, font, Rectangle.Round(bounds), color, flags);
    }

    /// <summary>Width of a single line, measured with the same renderer and padding as drawing.</summary>
    internal static float Measure(Graphics g, string text, Font font) =>
        TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;

    /// <summary>Stroke a named icon inside a square.</summary>
    internal static void Icon(Graphics g, string name, RectangleF box, Color color, float weight = 1.7f)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = Parse(Icons[name]);
        using Pen pen = new(color, weight) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        GraphicsState saved = g.Save();
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 24f, box.Height / 24f);
        g.DrawPath(pen, path);
        g.Restore(saved);
    }

    /// <summary>Build a path from the small command set described above the icons.</summary>
    private static GraphicsPath Parse(string commands)
    {
        GraphicsPath path = new();
        string[] tokens = commands.Split(' ');
        PointF last = default;
        int at = 0;
        float Next() => float.Parse(tokens[at++], CultureInfo.InvariantCulture);
        while (at < tokens.Length)
        {
            switch (tokens[at++])
            {
                case "M":
                    path.StartFigure();
                    last = new PointF(Next(), Next());
                    break;
                case "L":
                    PointF to = new(Next(), Next());
                    path.AddLine(last, to);
                    last = to;
                    break;
                case "Z":
                    path.CloseFigure();
                    break;
                case "O":
                    float x = Next(), y = Next(), r = Next();
                    path.AddEllipse(x - r, y - r, r * 2, r * 2);
                    break;
                case "R":
                    using (GraphicsPath rounded = Round(new RectangleF(Next(), Next(), Next(), Next()), Next()))
                        path.AddPath(rounded, false);
                    break;
            }
        }
        return path;
    }

    // Lettering of the Delvionics logo in SVG units, before its 12 degree slant. Letters are 40 units high.
    // Same geometry as design/logos/delvionics-wordmark.svg. "DEL" is white; the tail, "VIONICS", is teal.
    private const string WordStrokes = "M 5 0 L 25 0 L 35 10 L 35 30 L 25 40 L 5 40 Z M 89 0 L 58 0 L 58 40 L 89 40 M 58 20 L 84 20 M 107 -5 L 107 40 L 136 40";
    private const string TailStrokes = "M 195 -5 L 195 45 M 228 0 L 240 0 L 250 10 L 250 30 L 240 40 L 228 40 L 218 30 L 218 10 Z M 273 -5 L 273 45 M 303 -5 L 303 45 M 326 -5 L 326 45 M 380 0 L 359 0 L 349 10 L 349 30 L 359 40 L 380 40 M 430 0 L 406 0 L 398 8 L 398 12 L 406 20 L 417 20 L 425 28 L 425 32 L 417 40 L 393 40";
    private const string TailFills = "M 136 -5 L 147.2 -5 L 158 30 L 168.8 -5 L 180 -5 L 163.6 45 L 152.4 45 Z M 268 -5 L 280 -5 L 308 45 L 296 45 Z";

    /// <summary>The Gauge D mark on a 96 x 96 grid. Same geometry as design/logos/delvionics-mark.svg.</summary>
    internal static void Mark(Graphics g, RectangleF box)
    {
        Polygon(g, box, 96, 96, Color.FromArgb(0xed, 0xf7, 0xfa), [new(12, 4), new(26, 4), new(26, 92), new(12, 92)]);
        GraphicsState saved = g.Save();
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 96f, box.Height / 96f);
        using SolidBrush teal = new(Color.FromArgb(0x54, 0xe3, 0xda));
        foreach (int start in new[] { -86, -50, -14, 22, 56 })
        {
            using GraphicsPath segment = new();
            segment.AddArc(34 - 47, 48 - 47, 94, 94, start, 30);
            segment.AddArc(34 - 33, 48 - 33, 66, 66, start + 30, -30);
            segment.CloseFigure();
            g.FillPath(teal, segment);
        }
        g.Restore(saved);
        Polygon(g, box, 96, 96, Color.FromArgb(0xff, 0xb3, 0x54), [new(26, 41), new(62, 24), new(26, 57)]);
    }

    /// <summary>The DELVIONICS lettering. <paramref name="height"/> is the height of the 40-unit letter centre lines.</summary>
    internal static void Wordmark(Graphics g, float x, float y, float height)
    {
        GraphicsState saved = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(x, y);
        g.ScaleTransform(height / 40f, height / 40f);
        using Matrix slant = new(1, 0, -0.21256f, 1, 0, 0);
        g.MultiplyTransform(slant);
        Letters(WordStrokes, null, Color.FromArgb(0xed, 0xf7, 0xfa));
        Letters(TailStrokes, TailFills, Color.FromArgb(0x54, 0xe3, 0xda));
        g.Restore(saved);

        void Letters(string strokes, string? fills, Color color)
        {
            using Pen pen = new(color, 10) { MiterLimit = 6 };
            using SolidBrush brush = new(color);
            using GraphicsPath lines = Parse(strokes);
            g.DrawPath(pen, lines);
            if (fills is null) return;
            using GraphicsPath shapes = Parse(fills);
            g.FillPath(brush, shapes);
        }
    }

    /// <summary>Original, generic delta-wing craft on a 134 x 60 grid. It does not depict any game ship.</summary>
    internal static void Craft(Graphics g, RectangleF box, bool live)
    {
        Color Tone(int red, int green, int blue) => live ? Color.FromArgb(red, green, blue)
            : Color.FromArgb((red + 60) / 4, (green + 60) / 4, (blue + 80) / 4);
        Polygon(g, box, 134, 60, Tone(38, 92, 128), [new(0, 50), new(50, 20), new(62, 40), new(40, 48)]);
        Polygon(g, box, 134, 60, Tone(26, 66, 96), [new(134, 46), new(86, 18), new(74, 40), new(96, 46)]);
        Polygon(g, box, 134, 60, Tone(86, 164, 204), [new(0, 50), new(50, 20), new(54, 25), new(14, 48)]);
        Polygon(g, box, 134, 60, Tone(60, 126, 166), [new(134, 46), new(86, 18), new(82, 23), new(120, 44)]);
        Polygon(g, box, 134, 60, Tone(52, 116, 154), [new(50, 20), new(70, 4), new(68, 56), new(58, 52)]);
        Polygon(g, box, 134, 60, Tone(34, 82, 116), [new(70, 4), new(86, 18), new(80, 50), new(68, 56)]);
        Polygon(g, box, 134, 60, Tone(168, 226, 246), [new(70, 12), new(76, 22), new(70, 36), new(64, 22)]);
        Polygon(g, box, 134, 60, Tone(92, 214, 238), [new(40, 48), new(58, 46), new(58, 49), new(40, 51)]);
        Polygon(g, box, 134, 60, Tone(92, 214, 238), [new(80, 46), new(96, 46), new(96, 49), new(80, 49)]);
    }

    private static void Polygon(Graphics g, RectangleF box, float width, float height, Color color, PointF[] points)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using SolidBrush brush = new(color);
        g.FillPolygon(brush, [.. points.Select(p => new PointF(box.X + p.X * box.Width / width, box.Y + p.Y * box.Height / height))]);
    }

    /// <summary>Ask Windows 11 for rounded corners and a matching border. Older versions ignore it.</summary>
    internal static void RoundWindow(IntPtr handle, Color border)
    {
        int round = 2, color = ColorTranslator.ToWin32(border);
        _ = DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 34, ref color, sizeof(int));
    }

    /// <summary>Use the dark Windows scroll bar.</summary>
    internal static void DarkScroll(IntPtr handle) => _ = SetWindowTheme(handle, "DarkMode_Explorer", null);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string? application, string? ids);
}
