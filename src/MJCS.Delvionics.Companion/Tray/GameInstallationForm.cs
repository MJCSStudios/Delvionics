using MJCS.Delvionics.Companion.GameIntegration;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>Choose and persist the custom game installation used by profile discovery.</summary>
internal sealed class GameInstallationForm : Form
{
    internal GameInstallationForm(string directory)
    {
        Text = "Star Citizen installation";
        Icon = Theme.AppIcon();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        FlowLayoutPanel layout = new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(Theme.Heading("Star Citizen installation"));
        layout.Controls.Add(Theme.Note("Choose the StarCitizen folder containing LIVE, PTU or EPTU. Leave blank to use the standard installation. The running game takes priority when its location is available."));
        TextBox input = new() { Text = GameProfile.Installation(directory) ?? string.Empty, Width = 420, AccessibleName = "Star Citizen installation folder" };
        layout.Controls.Add(input);
        Label error = Theme.Note();
        error.ForeColor = Theme.Danger;
        layout.Controls.Add(error);
        Button browse = new() { Text = "Browse…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using FolderBrowserDialog picker = new()
            {
                Description = "Choose the StarCitizen folder containing LIVE, PTU or EPTU",
                UseDescriptionForTitle = true, ShowNewFolderButton = false,
                SelectedPath = input.Text
            };
            if (picker.ShowDialog(this) == DialogResult.OK) input.Text = picker.SelectedPath;
        };
        Button reset = new() { Text = "Use default", AutoSize = true };
        reset.Click += (_, _) => input.Clear();
        Button save = new() { Text = "Save", AutoSize = true };
        save.Click += (_, _) =>
        {
            try
            {
                GameProfile.SaveInstallation(directory, input.Text);
                DialogResult = DialogResult.OK;
            }
            catch (Exception failure) when (failure is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                error.Text = failure is ArgumentException ? "Choose the StarCitizen folder containing LIVE, PTU or EPTU." : "Could not save the installation folder. Check folder permissions and try again.";
            }
        };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        FlowLayoutPanel buttons = new() { AutoSize = true };
        buttons.Controls.AddRange([browse, reset, save, cancel]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
        Theme.Apply(this);
    }
}
