using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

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
