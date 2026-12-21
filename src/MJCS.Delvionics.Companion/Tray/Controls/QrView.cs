using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

/// <summary>The private pairing QR code. Covered until the operator selects it, so it stays out of screenshots and streams.</summary>
internal sealed class QrView : Button
{
    private Image? code;

    internal QrView()
    {
        Text = "Show QR code";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>Show a code and take ownership of it. Null covers it again.</summary>
    internal void Set(Image? next)
    {
        code?.Dispose();
        code = next;
        Text = next is null ? "Show QR code" : "Hide QR code";
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        float s = Draw.Scale(this);
        RectangleF all = new(0, 0, Width, Height);
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        if (code is not null)
        {
            Draw.Box(g, all, 6 * s, Color.White, Color.White, Color.White, s);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(code, RectangleF.Inflate(all, -2 * s, -2 * s));
            g.PixelOffsetMode = PixelOffsetMode.Default;
        }
        else
        {
            Color ink = Enabled ? Theme.Accent : Theme.Muted;
            Draw.Box(g, all, 6 * s, Theme.Field, Theme.Field, Enabled ? Theme.Accent : Theme.Line, s);
            Draw.Icon(g, "qr", new RectangleF((Width - 54 * s) / 2, 36 * s, 54 * s, 54 * s), ink, 1.3f);
            Draw.Text(g, Enabled ? "Show QR code" : "No network chosen", Draw.Font(Theme.BodySize * s, true), Enabled ? Theme.Text : Theme.Disabled,
                new RectangleF(0, 100 * s, Width, 26 * s), StringAlignment.Center);
        }
        DeckButton.Focus(g, this, s, Focused && ShowFocusCues);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing) code?.Dispose();
        base.Dispose(disposing);
    }
}
