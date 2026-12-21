#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
#:property GenerateDocumentationFile=false
#:property PublishAot=false
#:property PublishTrimmed=false

// Regenerates the original Delvionics Gauge D icons for the PWA and the Windows tray.
// Usage from the repository root: dotnet run tools/GenerateIcons.cs
// Output is committed so normal builds never need this tool.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string web = Path.Combine(root, "src", "MJCS.Delvionics.Companion", "wwwroot", "icons");
string ico = Path.Combine(root, "src", "MJCS.Delvionics.Companion", "Delvionics.ico");
Directory.CreateDirectory(web);

SavePng(Render(192, maskable: false), Path.Combine(web, "icon-192.png"));
SavePng(Render(512, maskable: false), Path.Combine(web, "icon-512.png"));
SavePng(Render(512, maskable: true), Path.Combine(web, "maskable-512.png"));
SavePng(Render(180, maskable: true), Path.Combine(web, "apple-touch-icon.png"));
WriteIco(ico, [16, 20, 24, 32, 40, 48, 64, 256]);
Console.WriteLine($"Icons written to {web} and {ico}");

/// <summary>Draws the Gauge D mark (design/logos/delvionics-mark.svg) on the dashboard's dark palette.</summary>
static Bitmap Render(int size, bool maskable)
{
    Bitmap bitmap = new(size, size, PixelFormat.Format32bppArgb);
    using Graphics g = Graphics.FromImage(bitmap);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    g.Clear(Color.Transparent);

    float s = size;
    RectangleF tile = maskable ? new RectangleF(0, 0, s, s) : new RectangleF(s * 0.03f, s * 0.03f, s * 0.94f, s * 0.94f);
    using (GraphicsPath shape = maskable ? Rect(tile) : Rounded(tile, s * 0.22f))
    using (LinearGradientBrush fill = new(tile, Color.FromArgb(0x14, 0x26, 0x33), Color.FromArgb(0x08, 0x0e, 0x13), 90f))
    {
        g.FillPath(fill, shape);
        if (!maskable && size >= 32)
        {
            using Pen edge = new(Color.FromArgb(0x25, 0x36, 0x41), Math.Max(1f, s * 0.012f));
            g.DrawPath(edge, shape);
        }
    }

    // Maskable icons keep the mark inside the central 80% safe zone. Tiny icons use more of the tile.
    float mark = maskable ? s * 0.56f : size < 32 ? s * 0.84f : s * 0.70f;
    g.TranslateTransform((s - mark) / 2f + mark * 0.015f, (s - mark) / 2f);
    g.ScaleTransform(mark / 96f, mark / 96f);
    using SolidBrush white = new(Color.FromArgb(0xed, 0xf7, 0xfa));
    using SolidBrush teal = new(Color.FromArgb(0x54, 0xe3, 0xda));
    using SolidBrush amber = new(Color.FromArgb(0xff, 0xb3, 0x54));
    g.FillRectangle(white, 12, 4, 14, 88);
    // Gaps thinner than a pixel only blur the dial, so tiny icons join the segments into one arc.
    (int Start, int Sweep)[] segments = size < 32 ? [(-86, 172)] : [(-86, 30), (-50, 30), (-14, 30), (22, 30), (56, 30)];
    foreach ((int start, int sweep) in segments)
    {
        using GraphicsPath segment = new();
        segment.AddArc(34 - 47, 48 - 47, 94, 94, start, sweep);
        segment.AddArc(34 - 33, 48 - 33, 66, 66, start + sweep, -sweep);
        segment.CloseFigure();
        g.FillPath(teal, segment);
    }
    g.FillPolygon(amber, new PointF[] { new(26, 41), new(62, 24), new(26, 57) });
    return bitmap;
}

static GraphicsPath Rect(RectangleF r)
{
    GraphicsPath path = new();
    path.AddRectangle(r);
    return path;
}

static GraphicsPath Rounded(RectangleF r, float radius)
{
    float d = radius * 2;
    GraphicsPath path = new();
    path.AddArc(r.X, r.Y, d, d, 180, 90);
    path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
    path.CloseFigure();
    return path;
}

static void SavePng(Bitmap bitmap, string path)
{
    using (bitmap) bitmap.Save(path, ImageFormat.Png);
}

/// <summary>Write 32-bit DIB frames for small sizes and a PNG frame at 256 px, as Windows expects.</summary>
static void WriteIco(string path, int[] sizes)
{
    List<byte[]> frames = [];
    foreach (int size in sizes)
    {
        using Bitmap bitmap = Render(size, maskable: false);
        frames.Add(size >= 256 ? Png(bitmap) : Dib(bitmap));
    }
    using FileStream file = File.Create(path);
    using BinaryWriter writer = new(file);
    writer.Write((ushort)0);
    writer.Write((ushort)1);
    writer.Write((ushort)sizes.Length);
    int offset = 6 + 16 * sizes.Length;
    for (int i = 0; i < sizes.Length; i++)
    {
        writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(frames[i].Length);
        writer.Write(offset);
        offset += frames[i].Length;
    }
    foreach (byte[] frame in frames) writer.Write(frame);
}

static byte[] Png(Bitmap bitmap)
{
    using MemoryStream stream = new();
    bitmap.Save(stream, ImageFormat.Png);
    return stream.ToArray();
}

static byte[] Dib(Bitmap bitmap)
{
    int w = bitmap.Width, h = bitmap.Height;
    int maskStride = (w + 31) / 32 * 4;
    using MemoryStream stream = new();
    using BinaryWriter writer = new(stream);
    writer.Write(40);
    writer.Write(w);
    writer.Write(h * 2);
    writer.Write((ushort)1);
    writer.Write((ushort)32);
    writer.Write(0);
    writer.Write(w * h * 4 + maskStride * h);
    writer.Write(0);
    writer.Write(0);
    writer.Write(0);
    writer.Write(0);
    BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    try
    {
        byte[] row = new byte[w * 4];
        // DIB rows are stored bottom-up in BGRA order, which matches Format32bppArgb in memory.
        for (int y = h - 1; y >= 0; y--)
        {
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
            writer.Write(row);
        }
    }
    finally
    {
        bitmap.UnlockBits(data);
    }
    // The alpha channel carries transparency, so the AND mask stays empty.
    writer.Write(new byte[maskStride * h]);
    return stream.ToArray();
}
