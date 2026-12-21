using MJCS.Delvionics.Companion.Tray;
using System.Windows.Forms;

namespace MJCS.Delvionics.Tests;

/// <summary>Exercise real dialog controls, validation, cancellation and secret clearing without manual input.</summary>
[Collection(DesktopCollection.Name)]
public sealed class DialogTests
{
    /// <summary>Invalid input keeps the dialog open and explains how to correct it.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tab\there")]
    [InlineData("non-ASCII é")]
    public void PassphraseRejectsInvalidInput(string value) => WinFormsTest.Run(() =>
    {
        using PassphraseForm form = new("Synthetic lookup failure");
        WinFormsTest.Show(form);
        TextBox input = Assert.Single(WinFormsTest.Descendants(form).OfType<TextBox>());
        Assert.True(input.UseSystemPasswordChar);
        Assert.Equal(128, input.MaxLength);
        Assert.Contains(WinFormsTest.Descendants(form), control => control.Text == "Synthetic lookup failure");
        input.Text = value;
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(DialogResult.None, form.DialogResult);
        Assert.Contains(WinFormsTest.Descendants(form), control => control.Text.Contains("printable ASCII"));
        input.Text = "corrected";
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(DialogResult.OK, form.DialogResult);
    });

    /// <summary>Boundary-length passphrases are accepted, trimmed and removed from the control after one read.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(128)]
    public void PassphraseCanOnlyBeTakenOnce(int length) => WinFormsTest.Run(() =>
    {
        using PassphraseForm form = new();
        WinFormsTest.Show(form);
        TextBox input = Assert.Single(WinFormsTest.Descendants(form).OfType<TextBox>());
        input.Text = new string('x', length);
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(DialogResult.OK, form.DialogResult);
        Assert.Equal(new string('x', length), form.TakePassphrase());
        Assert.Equal(string.Empty, input.Text);
        Assert.Equal(string.Empty, form.TakePassphrase());
    });

    /// <summary>Programmatic overlength input is rejected even though interactive typing is already limited.</summary>
    [Fact]
    public void PassphraseRejectsOverlengthInput() => WinFormsTest.Run(() =>
    {
        using PassphraseForm form = new();
        WinFormsTest.Show(form);
        Assert.Single(WinFormsTest.Descendants(form).OfType<TextBox>()).Text = new string('x', 129);
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(DialogResult.None, form.DialogResult);
        Assert.Contains(WinFormsTest.Descendants(form), control => control.Text.Contains("printable ASCII"));
    });

    /// <summary>The registry's maximum name length is also enforced by the dialog.</summary>
    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public void RenameHonorsLengthBoundary(int length, bool valid) => WinFormsTest.Run(() =>
    {
        using RenameForm form = new("Original");
        WinFormsTest.Show(form);
        Assert.Single(WinFormsTest.Descendants(form).OfType<TextBox>()).Text = new string('x', length);
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(valid ? DialogResult.OK : DialogResult.None, form.DialogResult);
    });

    /// <summary>Retry and Cancel remain distinct from connecting, and lookup errors are displayed.</summary>
    [Theory]
    [InlineData("Read game profile again", DialogResult.Retry)]
    [InlineData("Cancel", DialogResult.Cancel)]
    public void PassphraseNavigationReturnsTheRequestedResult(string buttonText, DialogResult expected) => WinFormsTest.Run(() =>
    {
        using PassphraseForm form = new();
        WinFormsTest.Show(form);
        form.ShowError("Profile not available");
        Assert.Contains(WinFormsTest.Descendants(form), control => control.Text == "Profile not available");
        Assert.Single(WinFormsTest.Descendants(form).OfType<Button>(), button => button.Text == buttonText).PerformClick();
        Assert.Equal(expected, form.DialogResult);
    });

    /// <summary>Rename validation uses the registry's rules and accepts a corrected, trimmed label.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Phone<script>")]
    [InlineData("Phone\nTwo")]
    public void RenameRejectsInvalidNamesAndAcceptsCorrection(string value) => WinFormsTest.Run(() =>
    {
        using RenameForm form = new("Current browser");
        WinFormsTest.Show(form);
        TextBox input = Assert.Single(WinFormsTest.Descendants(form).OfType<TextBox>());
        Assert.Equal("Current browser", input.Text);
        Assert.Equal(40, input.MaxLength);
        input.Text = value;
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(DialogResult.None, form.DialogResult);
        Assert.Contains(WinFormsTest.Descendants(form), control => control.Text.StartsWith("Use up to 40"));
        input.Text = "  Tablet (Living-room)_2.0  ";
        Assert.IsType<Button>(form.AcceptButton).PerformClick();
        Assert.Equal(DialogResult.OK, form.DialogResult);
        Assert.Equal("Tablet (Living-room)_2.0", form.NewName);
    });

    /// <summary>The modal wrapper returns the chosen label only on Save; Cancel leaves the caller unchanged.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RenameAskHonorsSaveAndCancel(bool save) => WinFormsTest.Run(() =>
    {
        using Form owner = new();
        WinFormsTest.Show(owner);
        using System.Windows.Forms.Timer automation = new() { Interval = 20 };
        automation.Tick += (_, _) =>
        {
            RenameForm? form = Application.OpenForms.OfType<RenameForm>().FirstOrDefault();
            if (form is null) return;
            automation.Stop();
            form.Opacity = 0;
            Assert.Single(WinFormsTest.Descendants(form).OfType<TextBox>()).Text = "  New browser  ";
            Assert.IsType<Button>(save ? form.AcceptButton : form.CancelButton).PerformClick();
        };
        automation.Start();
        Assert.Equal(save ? "New browser" : null, RenameForm.Ask(owner, "Original"));
    });
}