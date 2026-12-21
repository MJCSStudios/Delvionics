using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>
/// Manual telemetry passphrase fallback. The text box masks input and is cleared as soon as the value is read.
/// <see cref="DialogResult.Retry"/> asks the caller to read the game profile again.
/// </summary>
internal sealed class PassphraseForm : Form
{
    private readonly TextBox input = new() { UseSystemPasswordChar = true, MaxLength = 128, Width = 420, Margin = new Padding(0, 4, 0, 4) };
    private readonly Label error = Theme.Note();

    internal PassphraseForm(string? reason = null)
    {
        Text = "MJCS Delvionics: telemetry passphrase";
        Icon = Theme.AppIcon();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = true;
        Padding = new Padding(16);

        FlowLayoutPanel layout = new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(Theme.Heading("Telemetry passphrase"));
        layout.Controls.Add(Theme.Note(reason ??
            "Delvionics has no telemetry passphrase. The dashboard runs without one, but shows no game data and cannot send actions."));
        layout.Controls.Add(Theme.Note(
            "In Star Citizen open Options → Comms, FOIP, VR & Head Tracking, enable telemetry and copy the telemetry passphrase. " +
            "Never enter your RSI account password. The value stays in this PC process and is not saved."));
        layout.Controls.Add(input);
        error.ForeColor = Theme.Danger;
        layout.Controls.Add(error);

        Button connect = new() { Text = "Connect", DialogResult = DialogResult.None };
        Button retry = new() { Text = "Read game profile again", DialogResult = DialogResult.Retry };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
        connect.Click += (_, _) =>
        {
            if (!GameClient.IsValidPassphrase(input.Text))
            {
                ShowError("Enter 1–128 printable ASCII characters.");
                return;
            }
            DialogResult = DialogResult.OK;
        };
        FlowLayoutPanel buttons = new() { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.AddRange([connect, retry, cancel]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = connect;
        CancelButton = cancel;
        Theme.Apply(this);
    }

    /// <summary>Show a validation or lookup message under the input.</summary>
    internal void ShowError(string message) => error.Text = message;

    /// <summary>Return the entered value once and clear the text box so it does not linger in the control.</summary>
    internal string TakePassphrase()
    {
        string value = input.Text.Trim();
        input.Clear();
        return value;
    }
}
