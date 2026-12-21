using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

/// <summary>An on/off switch with its label. It is a check box to the keyboard and to screen readers.</summary>
internal sealed class DeckToggle : CheckBox
{
    internal DeckToggle(string text)
    {
        Text = text;
        AutoSize = false;
        UseMnemonic = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        float s = Draw.Scale(this);
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Text(g, Text, Draw.Font(16 * s), Enabled ? Theme.Text : Theme.Disabled, new RectangleF(0, 0, Width - 70 * s, Height));
        RectangleF track = new(Width - 58 * s, (Height - 30 * s) / 2, 58 * s, 30 * s);
        Color fill = SystemInformation.HighContrast ? (Checked ? SystemColors.Highlight : SystemColors.Window)
            : !Enabled ? Theme.Line : Checked ? Theme.Accent : Theme.Line;
        Draw.Box(g, track, 15 * s, fill, fill, Checked && Enabled ? Theme.Accent : Theme.Muted, s);
        float knob = 22 * s;
        using SolidBrush brush = new(!Enabled ? Theme.Disabled : SystemInformation.HighContrast
            ? (Checked ? SystemColors.HighlightText : SystemColors.WindowText) : Color.White);
        g.FillEllipse(brush, Checked ? track.Right - knob - 4 * s : track.Left + 4 * s, track.Top + 4 * s, knob, knob);
        DeckButton.Focus(g, this, s, Focused && ShowFocusCues);
    }
}
