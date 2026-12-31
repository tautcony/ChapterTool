using ChapterTool.Contracts.Shortcuts;

namespace ChapterTool.Avalonia.Tests.ViewModels;

public sealed class ShortcutMappingTests
{
    [Fact]
    public void CatalogHasDeterministicPrimaryActionsAndClipGestures()
    {
        Assert.Equal(["load", "save", "reload", "previous-clip", "next-clip", "preview", "log", "insert", "delete", "undo", "redo"], ShortcutCatalog.All.Select(static action => action.Id));
    }

    [Theory]
    [InlineData("shift+ctrl+s", "Ctrl+Shift+S")]
    [InlineData(" f5 ", "F5")]
    [InlineData("Meta+S", "Meta+S")]
    [InlineData("", null)]
    public void GestureTextNormalizesAndRejectsReservedKeys(string input, string? expected)
    {
        Assert.Equal(expected, ShortcutGestureText.Normalize(input));
        Assert.Equal(expected is null ? ShortcutGestureStatus.Cleared : ShortcutGestureStatus.Valid, ShortcutGestureText.Validate(input));
    }

    [Fact]
    public void GestureDisplayUsesModifierSymbolsAfterParsing()
    {
        Assert.Equal("⌘+⇧+S", ShortcutGestureText.FormatForDisplay("Meta+Shift+S"));
        Assert.Equal("⌃+⌥+P", ShortcutGestureText.FormatForDisplay("Alt+Ctrl+P"));
        Assert.Equal("⌘+⇧+↵", ShortcutGestureText.FormatForDisplay("Shift+Meta+Return"));
        Assert.Equal("⌘+⇧+↵", ShortcutGestureText.FormatForDisplay("Shift+Cmd+Return"));
        Assert.Equal("⌃+↑", ShortcutGestureText.FormatForDisplay("Ctrl+Up"));
        Assert.Equal("⌥+⇞", ShortcutGestureText.FormatForDisplay("Alt+PageUp"));
        Assert.Equal("⌦", ShortcutGestureText.FormatForDisplay("Delete"));
        Assert.Equal("⎀", ShortcutGestureText.FormatForDisplay("Insert"));
        Assert.Equal("not-a-gesture", ShortcutGestureText.FormatForDisplay("not-a-gesture"));
    }

    [Fact]
    public void ConflictingRowsAreReported()
    {
        var rows = ShortcutConflictValidator.DefaultRowGestures().ToDictionary(static pair => pair.Key, static pair => pair.Value);
        rows[ShortcutCatalog.SaveId] = "Ctrl+R";

        var conflicts = ShortcutConflictValidator.FindConflicts(rows);

        Assert.Contains(ShortcutCatalog.SaveId, conflicts);
        Assert.Contains(ShortcutCatalog.ReloadId, conflicts);
    }

    [Fact]
    public void MacOpenAndSaveAliasesAreFixedAndConflictWithOtherRows()
    {
        var mapping = ShortcutMapping.Default;
        var rows = ShortcutConflictValidator.DefaultRowGestures().ToDictionary(static pair => pair.Key, static pair => pair.Value);
        rows[ShortcutCatalog.SaveId] = "Meta+O";

        Assert.Equal(ShortcutCatalog.LoadId, mapping.ActionForGesture("Meta+O"));
        Assert.Equal(ShortcutCatalog.SaveId, mapping.ActionForGesture("Meta+S"));
        Assert.Contains(ShortcutCatalog.LoadId, ShortcutConflictValidator.FindConflicts(rows));
        Assert.Contains(ShortcutCatalog.SaveId, ShortcutConflictValidator.FindConflicts(rows));
    }

    [Fact]
    public void ClearingOpenOrSaveRowKeepsItsFixedMacAlias()
    {
        var mapping = ShortcutMapping.Resolve(new ShortcutSettings
        {
            [ShortcutCatalog.LoadId] = string.Empty,
            [ShortcutCatalog.SaveId] = string.Empty
        });

        Assert.Equal(["Meta+O"], mapping.GesturesForAction(ShortcutCatalog.LoadId));
        Assert.Equal(["Meta+S"], mapping.GesturesForAction(ShortcutCatalog.SaveId));
        Assert.Null(mapping.ActionForGesture("Ctrl+O"));
        Assert.Null(mapping.ActionForGesture("Ctrl+S"));
    }

    [Fact]
    public void CustomMappingReplacesDefaultGesture()
    {
        var settings = new ShortcutSettings
        {
            [ShortcutCatalog.SaveId] = "Ctrl+Shift+S"
        };
        var mapping = ShortcutMapping.Resolve(settings);

        Assert.Equal(ShortcutCatalog.SaveId, mapping.ActionForGesture("Ctrl+Shift+S"));
        Assert.Null(mapping.ActionForGesture("Ctrl+S"));
    }

    [Fact]
    public void DefaultHistoryGesturesCoverWindowsLinuxAndMacOS()
    {
        var mapping = ShortcutMapping.Default;

        Assert.Equal(ShortcutCatalog.UndoId, mapping.ActionForGesture("Ctrl+Z"));
        Assert.Equal(ShortcutCatalog.RedoId, mapping.ActionForGesture("Ctrl+Y"));
        Assert.Equal(ShortcutCatalog.RedoId, mapping.ActionForGesture("Ctrl+Shift+Z"));
        Assert.Equal(ShortcutCatalog.UndoId, mapping.ActionForGesture("Meta+Z"));
        Assert.Equal(ShortcutCatalog.RedoId, mapping.ActionForGesture("Meta+Shift+Z"));
    }

    [Fact]
    public void NormalizationDropsUnknownAndBackfillsMissingActions()
    {
        var normalized = ShortcutSettings.Normalize(new ShortcutSettings
        {
            ["unknown"] = "Ctrl+X",
            [ShortcutCatalog.SaveId] = "Ctrl+Shift+S"
        });

        Assert.DoesNotContain("unknown", normalized.Keys);
        Assert.Equal("Ctrl+Shift+S", normalized[ShortcutCatalog.SaveId]);
        Assert.Equal(ShortcutCatalog.Reload.DefaultGesture, normalized[ShortcutCatalog.ReloadId]);
    }

    [Theory]
    [InlineData("A", ShortcutGestureStatus.Reserved)]
    [InlineData("5", ShortcutGestureStatus.Reserved)]
    [InlineData("Enter", ShortcutGestureStatus.Reserved)]
    [InlineData("Ctrl+Ctrl+S", ShortcutGestureStatus.Malformed)]
    [InlineData("Hyper+S", ShortcutGestureStatus.Malformed)]
    [InlineData("Ctrl+UnknownKey", ShortcutGestureStatus.Malformed)]
    [InlineData("Ctrl+Alt+Meta+Shift+Extra+S", ShortcutGestureStatus.Malformed)]
    [InlineData("   ", ShortcutGestureStatus.Malformed)]
    public void GestureTextClassifiesReservedAndMalformedInputs(string input, ShortcutGestureStatus expected)
    {
        Assert.Equal(expected, ShortcutGestureText.Validate(input));
        Assert.False(ShortcutGestureText.IsValid(input));
        Assert.Null(ShortcutGestureText.Normalize(input));
    }

    [Fact]
    public void GestureTextHandlesAliasesKeyInspectionAndDisplaySymbols()
    {
        Assert.Equal("Ctrl+Escape", ShortcutGestureText.Normalize("ctrl+esc"));
        Assert.Equal("Ctrl+Delete", ShortcutGestureText.Normalize("ctrl+del"));
        Assert.Equal("S", ShortcutGestureText.KeyOf("Ctrl+Shift+S"));
        Assert.True(ShortcutGestureText.HasModifier("Ctrl+S"));
        Assert.False(ShortcutGestureText.HasModifier("F5"));
        Assert.Null(ShortcutGestureText.KeyOf("invalid"));
        Assert.False(ShortcutGestureText.HasModifier("invalid"));

        Assert.Equal("↓", ShortcutGestureText.FormatForDisplay("Down"));
        Assert.Equal("←", ShortcutGestureText.FormatForDisplay("Left"));
        Assert.Equal("→", ShortcutGestureText.FormatForDisplay("Right"));
        Assert.Equal("⇟", ShortcutGestureText.FormatForDisplay("PageDown"));
        Assert.Equal("⌃+⎋", ShortcutGestureText.FormatForDisplay("Ctrl+Escape"));
        Assert.Equal("⌃+⌫", ShortcutGestureText.FormatForDisplay("Ctrl+Backspace"));
        Assert.Equal("⌃+␠", ShortcutGestureText.FormatForDisplay("Ctrl+Space"));
    }

    [Fact]
    public void ShortcutSettingsComparesByValueAndFallsBackForNullGesture()
    {
        var first = ShortcutSettings.Normalize(new ShortcutSettings
        {
            [ShortcutCatalog.SaveId] = null!,
            [ShortcutCatalog.ReloadId] = string.Empty
        });
        var second = ShortcutSettings.Normalize(new ShortcutSettings
        {
            [ShortcutCatalog.ReloadId] = string.Empty
        });

        Assert.Equal(ShortcutCatalog.Save.DefaultGesture, first[ShortcutCatalog.SaveId]);
        Assert.True(first.IsCleared(ShortcutCatalog.ReloadId));
        Assert.False(first.IsCleared(ShortcutCatalog.SaveId));
        Assert.True(first.Equals(first));
        Assert.False(first.Equals(null));
        Assert.False(first.Equals(ShortcutSettings.Empty));
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.True(first.Equals((object)second));

        var different = new ShortcutSettings(first) { [ShortcutCatalog.SaveId] = "Ctrl+Shift+S" };
        Assert.NotEqual(first, different);
    }
}
