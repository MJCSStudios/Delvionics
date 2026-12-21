namespace MJCS.Delvionics.Tests;

/// <summary>Keep WinForms tests on one collection because desktop controls share process-wide font and theme caches.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DesktopCollection
{
    /// <summary>The shared collection for tests that create desktop controls or application contexts.</summary>
    public const string Name = "Desktop";
}