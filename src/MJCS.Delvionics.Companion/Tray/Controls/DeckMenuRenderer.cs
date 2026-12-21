using System.Drawing;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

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
