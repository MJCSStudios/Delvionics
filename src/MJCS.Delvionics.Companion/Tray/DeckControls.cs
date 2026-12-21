using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>How a <see cref="DeckButton"/> is painted.</summary>
internal enum DeckButtonStyle
{
    /// <summary>Accent outline.</summary>
    Outline,
    /// <summary>One segment of the tab strip.</summary>
    Tab,
    /// <summary>Full-width row with an icon and a chevron.</summary>
    Row,
    /// <summary>Icon only, for the title bar.</summary>
    Chrome,
    /// <summary>Plain text and icon without a border.</summary>
    Link
}

/// <summary>A real button, so keyboard and screen readers work, with the Delvionics look.</summary>
internal sealed class DeckButton : Button
{
    private bool hover;
    private bool selected;
    private string detail = string.Empty;

    internal DeckButton(string text, string? icon = null, DeckButtonStyle style = DeckButtonStyle.Outline, float size = 15)
    {
        Text = text;
        Symbol = icon;
        Look = style;
        TextSize = Math.Max(size, Theme.BodySize);
        UseMnemonic = false;
        AccessibleName = text;
        if (style == DeckButtonStyle.Tab) AccessibleRole = AccessibleRole.PageTab;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    private string? Symbol { get; }
    private DeckButtonStyle Look { get; }
    private float TextSize { get; }

    /// <summary>Whether this tab is the open one.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }
    }

    /// <summary>Short warning at the right of a row.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Detail
    {
        get => detail;
        set
        {
            if (detail == value) return;
            detail = value;
            AccessibleDescription = value;
            Invalidate();
        }
    }

    /// <inheritdoc />
    protected override AccessibleObject CreateAccessibilityInstance() =>
        Look == DeckButtonStyle.Tab ? new TabAccessibleObject(this) : base.CreateAccessibilityInstance();

    private sealed class TabAccessibleObject(DeckButton owner) : Control.ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.PageTab;
        public override string? DefaultAction => "Switch section";
        public override void DoDefaultAction() => owner.PerformClick();
        public override AccessibleStates State => base.State | AccessibleStates.Selectable |
            (owner.Selected ? AccessibleStates.Selected : AccessibleStates.None);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Look == DeckButtonStyle.Tab && e.KeyCode is Keys.Left or Keys.Right or Keys.Home or Keys.End && Parent is not null)
        {
            DeckButton[] tabs = Parent.Controls.OfType<DeckButton>().Where(button => button.Look == DeckButtonStyle.Tab)
                .OrderBy(button => button.Left).ToArray();
            int current = Array.IndexOf(tabs, this);
            int next = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? tabs.Length - 1
                : (current + (e.KeyCode == Keys.Right ? 1 : tabs.Length - 1)) % tabs.Length;
            tabs[next].Focus();
            tabs[next].PerformClick();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        base.OnKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        base.OnMouseEnter(e);
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        base.OnMouseLeave(e);
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        float s = Draw.Scale(this);
        bool lit = hover && Enabled;
        RectangleF all = new(0, 0, Width, Height);
        g.Clear(Parent?.BackColor ?? Theme.Background);
        Color ink = Enabled ? Theme.Text : Theme.Disabled;
        Font font = Draw.Font(TextSize * s, Look is DeckButtonStyle.Outline || Look == DeckButtonStyle.Tab && selected);
        if (Look == DeckButtonStyle.Tab && Parent is Control strip)
        {
            // Paint this tab's slice of the strip, so the strip keeps its rounded outline behind the buttons.
            g.Clear(Theme.Background);
            Draw.Box(g, new RectangleF(-Left, -Top, strip.Width, strip.Height), 9 * s, Theme.Panel, Theme.Panel, Theme.Line, 1.2f * s);
            DeckButton? before = strip.Controls.OfType<DeckButton>().FirstOrDefault(tab => tab.Right == Left);
            if (before is { Selected: false } && !selected)
            {
                using Pen rule = new(Theme.Line, s);
                g.DrawLine(rule, 0, 2 * s, 0, Height - 3 * s);
            }
        }
        switch (Look)
        {
            case DeckButtonStyle.Outline:
                Draw.Box(g, all, 7 * s, lit ? Theme.Hover : Theme.Field, lit ? Theme.Hover : Theme.Panel, Enabled ? Theme.Accent : Theme.Line, 1.5f * s);
                break;
            case DeckButtonStyle.Tab when selected:
                Draw.Box(g, all, 9 * s, Theme.Hover, Theme.Selected, Theme.Accent, 2 * s);
                break;
            case DeckButtonStyle.Tab or DeckButtonStyle.Chrome when lit:
                Draw.Box(g, RectangleF.Inflate(all, -2 * s, -2 * s), 7 * s, Theme.Field, Theme.Field, Theme.Field, s);
                break;
            case DeckButtonStyle.Row:
                Draw.Box(g, all, 7 * s, lit ? Theme.Hover : Theme.Field, lit ? Theme.Hover : Theme.Panel, Theme.Line, s);
                break;
        }
        if (Look == DeckButtonStyle.Row)
        {
            Draw.Icon(g, Symbol!, new RectangleF(22 * s, (Height - 24 * s) / 2, 24 * s, 24 * s), ink);
            Draw.Text(g, Text, font, ink, new RectangleF(68 * s, 0, (detail.Length == 0 ? Width - 116 * s : Width - 190 * s), Height));
            Draw.Text(g, detail, Draw.Font(Theme.BodySize * s), Theme.Warning, new RectangleF(Width - 170 * s, 0, 126 * s, Height), StringAlignment.Far);
            Draw.Icon(g, "right", new RectangleF(Width - 38 * s, (Height - 20 * s) / 2, 20 * s, 20 * s), ink, 2);
        }
        else if (Text.Length == 0 || Look == DeckButtonStyle.Chrome)
        {
            float size = 18 * s;
            Draw.Icon(g, Symbol!, new RectangleF((Width - size) / 2, (Height - size) / 2, size, size), lit ? Theme.Accent : ink);
        }
        else
        {
            float icon = Symbol is null ? 0 : (TextSize + 4) * s, gap = Symbol is null ? 0 : 9 * s;
            float text = Math.Min(Draw.Measure(g, Text, font) + 2, Width - icon - gap - 8 * s);
            float left = Look == DeckButtonStyle.Link ? 2 * s : (Width - icon - gap - text) / 2;
            if (Symbol is not null) Draw.Icon(g, Symbol, new RectangleF(left, (Height - icon) / 2, icon, icon), ink, 1.9f);
            Draw.Text(g, Text, font, Look != DeckButtonStyle.Link ? ink : lit ? Theme.Accent : Theme.Muted, new RectangleF(left + icon + gap, 0, text + 2, Height));
        }
        Focus(g, this, s, Focused && ShowFocusCues);
    }

    /// <summary>Keyboard focus ring.</summary>
    internal static void Focus(Graphics g, Control control, float s, bool show)
    {
        if (!show) return;
        using GraphicsPath path = Draw.Round(new RectangleF(4 * s, 4 * s, control.Width - 8 * s, control.Height - 8 * s), 5 * s);
        using Pen pen = new(Theme.Text, s) { DashStyle = DashStyle.Dot };
        g.DrawPath(pen, path);
    }
}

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

/// <summary>A panel with the dark Windows scroll bar.</summary>
internal sealed class DeckPage : Panel
{
    internal DeckPage()
    {
        AutoScroll = true;
        BackColor = Theme.Background;
        DoubleBuffered = true;
    }

    /// <inheritdoc />
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Draw.DarkScroll(Handle);
    }
}

/// <summary>Rounded dark look for the notification-area menu.</summary>
internal sealed class DeckMenuRenderer : ToolStripRenderer
{
    /// <summary>Apply the look to a menu.</summary>
    internal static void Style(ContextMenuStrip menu)
    {
        menu.Renderer = new DeckMenuRenderer();
        menu.Font = new Font("Segoe UI", 11f);
        menu.BackColor = Theme.Panel;
        menu.ForeColor = Theme.Text;
        menu.ShowImageMargin = false;
        menu.Padding = new Padding(8, 8, 8, 8);
        menu.HandleCreated += (_, _) => Draw.RoundWindow(menu.Handle, Theme.Muted);
    }

    /// <inheritdoc />
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Theme.Panel);

    /// <inheritdoc />
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item is { Selected: true, Enabled: true })
            Draw.Box(e.Graphics, new RectangleF(3, 1, e.Item.Width - 6, e.Item.Height - 2), 6, Theme.Hover, Theme.Hover, Theme.Hover, 1);
    }

    /// <inheritdoc />
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Disabled;
        base.OnRenderItemText(e);
    }

    /// <inheritdoc />
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using Pen pen = new(Theme.Muted);
        e.Graphics.DrawLine(pen, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
    }
}
