using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>A rounded container for related desktop settings, with an optional title band.</summary>
internal sealed class DesktopCard : Panel
{
    private readonly string title;
    private Color border = Theme.Line;
    private Color top = Theme.Panel;

    internal DesktopCard(string title = "")
    {
        this.title = title;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        if (title.Length != 0) AccessibleName = title;
    }

    /// <summary>X position of a vertical rule in design units, or zero for none.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Divider { get; init; }

    /// <summary>Height of the vertical rule's margin in design units.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int DividerMargin { get; init; } = 17;

    /// <summary>Tint the whole card, for the connection banner.</summary>
    internal void Tint(Color fill, Color edge)
    {
        if (top == fill && border == edge) return;
        (top, border) = (fill, edge);
        BackColor = fill;
        Invalidate(true);
    }

    /// <summary>Paint the surface, title band and rule.</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        float s = Draw.Scale(this);
        g.Clear(Parent?.BackColor ?? Theme.Background);
        Draw.Box(g, new RectangleF(0, 0, Width, Height), 9 * s, top, top, border, 1.2f * s);
        if (title.Length != 0)
        {
            RectangleF band = new(2 * s, 2 * s, Width - 4 * s, 40 * s);
            using (System.Drawing.Drawing2D.GraphicsPath path = Draw.Round(band, 8 * s))
            using (SolidBrush fill = new(Theme.Field))
                g.FillPath(fill, path);
            Draw.Text(g, title, Draw.Font(18 * s, true), Theme.Text, new RectangleF(20 * s, 2 * s, Width - 40 * s, 40 * s));
        }
        if (Divider == 0) return;
        using Pen pen = new(Theme.Rule, s);
        g.DrawLine(pen, Divider * s, DividerMargin * s, Divider * s, Height - DividerMargin * s);
    }
}
