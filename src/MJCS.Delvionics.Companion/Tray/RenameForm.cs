using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>Ask for a new remembered-browser label using the same rules as the device registry.</summary>
internal sealed class RenameForm : Form
{
    private readonly TextBox input = new() { MaxLength = DeviceLabels.MaxLength, Width = 320 };
    private readonly Label error = Theme.Note();

    internal RenameForm(string current)
    {
        Text = "Rename browser";
        Icon = Theme.AppIcon();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new Padding(16);

        input.Text = current;
        FlowLayoutPanel layout = new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(Theme.Note("Up to 40 letters, numbers, spaces or ._()-"));
        layout.Controls.Add(input);
        error.ForeColor = Theme.Danger;
        layout.Controls.Add(error);
        Button save = new() { Text = "Save" };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (!DeviceLabels.IsValidName(input.Text))
            {
                error.Text = "Use up to 40 letters, numbers, spaces or ._()-";
                return;
            }
            DialogResult = DialogResult.OK;
        };
        FlowLayoutPanel buttons = new() { AutoSize = true };
        buttons.Controls.AddRange([save, cancel]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
        Theme.Apply(this);
    }

    /// <summary>The trimmed new name.</summary>
    internal string NewName => input.Text.Trim();

    /// <summary>Show the dialog and return the new name, or null when cancelled.</summary>
    internal static string? Ask(IWin32Window owner, string current)
    {
        using RenameForm form = new(current);
        return form.ShowDialog(owner) == DialogResult.OK ? form.NewName : null;
    }
}