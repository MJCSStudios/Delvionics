using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Drawing;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>Shows the embedded licence texts that must accompany every copy of the app.</summary>
internal sealed class LicenseForm : Form
{
    private const string Prefix = "license/";
    private static LicenseForm? _current;

    private LicenseForm()
    {
        Text = "Delvionics licences and notices";
        Icon = Theme.AppIcon();
        ClientSize = new Size(760, 560);
        StartPosition = FormStartPosition.CenterScreen;
        TextBox text = new()
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None, MaxLength = 0, Text = ReadAll()
        };
        Controls.Add(text);
        Theme.Apply(this);
        text.Select(0, 0);
    }

    /// <summary>Open the window, or bring the open one forward.</summary>
    internal static void Open()
    {
        if (_current is null || _current.IsDisposed) _current = new LicenseForm();
        _current.Show();
        _current.Activate();
    }

    /// <summary>All embedded texts in order, each under its component name.</summary>
    internal static string ReadAll()
    {
        Assembly assembly = typeof(LicenseForm).Assembly;
        StringBuilder all = new();
        foreach (string name in assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using StreamReader reader = new(assembly.GetManifestResourceStream(name)!);
            all.Append("=== ").Append(name[(Prefix.Length + 2)..]).Append(" ===\n\n").Append(reader.ReadToEnd().Trim()).Append("\n\n\n");
        }
        return all.ToString().ReplaceLineEndings("\r\n");
    }
}
