using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using Microsoft.Extensions.FileProviders;
using MJCS.Delvionics.Companion.Tray;

namespace MJCS.Delvionics.Tests;

/// <summary>Checks that the assembly carries everything the single-file build cannot read from disk.</summary>
public sealed class PortableTests
{
    /// <summary>Every web file is embedded with identical contents.</summary>
    [Fact]
    public void DashboardIsEmbedded()
    {
        string web = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        ManifestEmbeddedFileProvider files = new(typeof(CompanionHost).Assembly, "wwwroot");
        string[] paths = Directory.GetFiles(web, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(paths);
        foreach (string path in paths)
        {
            using Stream stream = files.GetFileInfo(Path.GetRelativePath(web, path).Replace('\\', '/')).CreateReadStream();
            using MemoryStream copy = new();
            stream.CopyTo(copy);
            Assert.Equal(File.ReadAllBytes(path), copy.ToArray());
        }
    }

    /// <summary>The licences that must accompany each copy are readable from the app.</summary>
    [Fact]
    public void LicencesAreEmbedded()
    {
        string text = LicenseForm.ReadAll();
        foreach (string expected in new[] { "Star Citizen Developer Terms and Licence", "Copyright Cloud Imperium Games",
            "Neither endorsed nor supported", "Delvionics contributors", "Third-party notices", "QRCoder", "Google Inc.", "Apache License", ".NET Foundation" })
            Assert.Contains(expected, text);
    }
}