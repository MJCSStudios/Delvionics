using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

/// <summary>Single- or multi-line text that scales with the layout.</summary>
internal sealed class TextView : Control
{
    internal TextView(string text = "", float size = 15, bool strong = false, Color? color = null,
        StringAlignment align = StringAlignment.Near, bool wrap = false)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
        (Size1, Strong, Align, Wrap) = (Math.Max(size, Theme.BodySize), strong, align, wrap);
        ForeColor = color ?? Theme.Text;
        Text = text;
    }

    private float Size1 { get; }
    private bool Strong { get; }
    private StringAlignment Align { get; }
    internal bool Wrap { get; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool AnnounceChanges { get; init; }

    /// <inheritdoc />
    public override Size GetPreferredSize(Size proposedSize) =>
        TextRenderer.MeasureText(Text, Draw.Font(Size1 * Draw.Scale(this), Strong),
            new Size(Math.Max(1, proposedSize.Width), int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            (Wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine));

    /// <inheritdoc />
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        AccessibleName = Text;
        if (IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            if (AnnounceChanges) AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1);
        }
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);
        Draw.Text(e.Graphics, Text, Draw.Font(Size1 * Draw.Scale(this), Strong), ForeColor, ClientRectangle, Align,
            Wrap ? StringAlignment.Near : StringAlignment.Center, Wrap);
    }
}
