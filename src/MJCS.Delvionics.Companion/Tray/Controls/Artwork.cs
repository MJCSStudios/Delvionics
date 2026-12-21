using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

/// <summary>Any static artwork, painted in design units.</summary>
internal sealed class Artwork : Control
{
    private readonly Action<Graphics, RectangleF> paint;

    internal Artwork(Action<Graphics, RectangleF> paint)
    {
        this.paint = paint;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);
        paint(e.Graphics, new RectangleF(0, 0, Width, Height));
    }
}
