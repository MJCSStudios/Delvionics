using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

/// <summary>A drop-down list drawn on the dark palette.</summary>
internal sealed class DeckCombo : ComboBox
{
    internal DeckCombo()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Field;
        ForeColor = Theme.Text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        float s = Draw.Scale(this);
        Color ink = Enabled ? Theme.Text : Theme.Disabled;
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Box(e.Graphics, new RectangleF(0, 0, Width, Height), 6 * s, Theme.Field, Theme.Field, Focused ? Theme.Accent : Theme.Muted, 1.3f * s);
        Draw.Text(e.Graphics, SelectedItem as string ?? string.Empty, Draw.Font(15 * s), ink, new RectangleF(14 * s, 0, Width - 52 * s, Height));
        Draw.Icon(e.Graphics, "down", new RectangleF(Width - 32 * s, (Height - 20 * s) / 2, 20 * s, 20 * s), ink, 2);
    }

    /// <inheritdoc />
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        float s = Draw.Scale(this);
        using SolidBrush back = new((e.State & DrawItemState.Selected) != 0 ? Theme.Hover : Theme.Field);
        e.Graphics.FillRectangle(back, e.Bounds);
        Draw.Text(e.Graphics, Items[e.Index] as string ?? string.Empty, Draw.Font(15 * s), Theme.Text,
            new RectangleF(e.Bounds.X + 12 * s, e.Bounds.Y, e.Bounds.Width - 16 * s, e.Bounds.Height));
    }

    /// <inheritdoc />
    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }
}
