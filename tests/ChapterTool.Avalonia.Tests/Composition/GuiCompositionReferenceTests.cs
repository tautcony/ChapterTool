using ChapterTool.Avalonia.UI.ViewModels;

namespace ChapterTool.Avalonia.Tests.Composition;

public sealed class GuiCompositionReferenceTests
{
    private static readonly string[] ForbiddenHostAssemblies =
    [
        "ChapterTool.Avalonia",
        "ChapterTool.Infrastructure",
        "ChapterTool"
    ];

    [Fact]
    public void Shared_ui_compiled_references_exclude_desktop_infrastructure_and_cli()
    {
        AssertHostBoundaries(typeof(MainWindowViewModel).Assembly.GetReferencedAssemblies());
    }

    private static void AssertHostBoundaries(IEnumerable<System.Reflection.AssemblyName> references)
    {
        var referencedNames = references
            .Select(static reference => reference.Name ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var forbidden in ForbiddenHostAssemblies)
        {
            Assert.DoesNotContain(forbidden, referencedNames);
        }
    }
}
