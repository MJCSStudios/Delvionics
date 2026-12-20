using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Tray;

/// <summary>Dark navy palette for the desktop window, its dialogs and the tray menu.</summary>
internal static class Theme
{
    /// <summary>Minimum body text size in 96-DPI pixels, shared by custom labels and buttons.</summary>
    internal const float BodySize = 15;

    internal static readonly Color Background = Color.FromArgb(0x02, 0x0a, 0x14);
    internal static readonly Color Panel = Color.FromArgb(0x09, 0x15, 0x20);
    internal static readonly Color Field = Color.FromArgb(0x10, 0x20, 0x2d);
    internal static readonly Color Line = Color.FromArgb(0x26, 0x38, 0x48);
    internal static readonly Color Text = Color.FromArgb(0xed, 0xf7, 0xfa);
    internal static readonly Color Muted = Color.FromArgb(0xbc, 0xcb, 0xd6);
    internal static readonly Color Accent = Color.FromArgb(0x1f, 0xd3, 0xe6);
    internal static readonly Color Hover = Color.FromArgb(0x0d, 0x3b, 0x4c);
    internal static readonly Color Selected = Color.FromArgb(0x08, 0x2a, 0x38);
    internal static readonly Color Rule = Color.FromArgb(0x3d, 0x52, 0x62);
    internal static readonly Color Live = Color.FromArgb(0x4d, 0xe8, 0x6c);
    internal static readonly Color Warning = Color.FromArgb(0xff, 0xb3, 0x54);
    internal static readonly Color Danger = Color.FromArgb(0xff, 0x69, 0x69);

    /// <summary>Load the embedded application icon at the requested size, or the default size when empty.</summary>
    internal static Icon AppIcon(Size size = default)
    {
        using Stream stream = typeof(Theme).Assembly.GetManifestResourceStream("MJCS.Delvionics.Delvionics.ico")
            ?? throw new InvalidOperationException("Missing embedded icon.");
        return size.IsEmpty ? new Icon(stream) : new Icon(stream, size);
    }

    /// <summary>Apply dark colors to a form and its children. Buttons use a flat outline style.</summary>
    internal static void Apply(Control root)
    {
        // Containers and labels inherit ambient colors, so explicit accent or muted label colors survive.
        if (root is Form)
        {
            root.Font = new Font("Segoe UI", 11.25f, GraphicsUnit.Point);
            root.BackColor = Background;
            root.ForeColor = Text;
        }
        foreach (Control control in root.Controls)
        {
            switch (control)
            {
                case Button button:
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderColor = Line;
                    button.FlatAppearance.MouseOverBackColor = Field;
                    button.BackColor = Panel;
                    button.ForeColor = Text;
                    button.UseVisualStyleBackColor = false;
                    button.AutoSize = true;
                    button.Padding = new Padding(8, 3, 8, 3);
                    button.Paint += PaintDisabledText;
                    break;
                case TextBox or ComboBox or ListView:
                    control.BackColor = Field;
                    control.ForeColor = Text;
                    break;
            }
            Apply(control);
        }
    }

    /// <summary>Windows draws disabled button text almost black on this palette. Redraw it in readable gray.</summary>
    private static void PaintDisabledText(object? sender, PaintEventArgs e)
    {
        if (sender is not Button { Enabled: false } button) return;
        Rectangle inner = Rectangle.Inflate(button.ClientRectangle, -2, -2);
        using SolidBrush brush = new(button.BackColor);
        e.Graphics.FillRectangle(brush, inner);
        TextRenderer.DrawText(e.Graphics, button.Text, button.Font, inner, Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    /// <summary>A section heading in the accent color.</summary>
    internal static Label Heading(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Accent, Margin = new Padding(0, 12, 0, 4),
        Font = new Font("Segoe UI", 11.25f, FontStyle.Bold, GraphicsUnit.Point)
    };

    /// <summary>Secondary explanatory text that wraps within its column.</summary>
    internal static Label Note(string text = "") => new()
    {
        Text = text, AutoSize = true, UseMnemonic = false, ForeColor = Muted, MaximumSize = new Size(640, 0), Margin = new Padding(0, 2, 0, 4)
    };
}
