using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray.Controls;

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
