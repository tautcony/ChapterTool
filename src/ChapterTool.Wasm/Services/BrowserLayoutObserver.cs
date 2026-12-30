using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Avalonia.UI.Views.Controls;

namespace ChapterTool.Wasm.Services;

/// <summary>Captures control bounds and interaction state for browser layout tests.</summary>
public static partial class BrowserLayoutObserver
{
    private const int MaximumVisualNodes = 4096;
    private const int MaximumTextLength = 512;
    private const int MaximumJsonLength = 1_048_576;
    private static MainView? mainView;

    internal static void Attach(MainView view) => mainView = view;

    [JSExport]
    public static string ReadLayout()
    {
        var root = mainView ?? throw new InvalidOperationException("The browser view is not initialized.");
        if (root.Bounds.Width <= 0 || root.Bounds.Height <= 0)
        {
            throw new InvalidOperationException("The browser view has no laid out bounds.");
        }

        var visuals = root.GetVisualDescendants().OfType<Control>().Prepend(root).ToArray();
        var occlusionRoot = visuals.FirstOrDefault(static control =>
            control.Name == "SettingsCloseConfirmationOverlay" && control.IsVisible)
            ?? visuals.FirstOrDefault(static control =>
                control.Name == "SessionReplacementOverlay" && control.IsVisible);
        var secondarySurfaceFrame = visuals.FirstOrDefault(static control =>
            control.Name == "SecondarySurfaceFrame" && control.IsVisible);
        if (secondarySurfaceFrame is not null
            && !visuals.Any(static control => control.Name == "StatusBar" && !control.IsHitTestVisible))
        {
            secondarySurfaceFrame = null;
        }
        occlusionRoot ??= secondarySurfaceFrame;
        var statusBar = visuals.FirstOrDefault(static control => control.Name == "StatusBar" && control.IsVisible);
        var openMenus = visuals
            .Select(static control => control.ContextMenu)
            .OfType<ContextMenu>()
            .Where(static menu => menu.IsOpen)
            .Distinct()
            .ToArray();
        var openFlyoutMenus = visuals
            .OfType<Button>()
            .Select(static button => button.Flyout)
            .OfType<MenuFlyout>()
            .Concat(visuals.OfType<SplitButton>()
                .Select(static button => button.Flyout)
                .OfType<MenuFlyout>())
            .Where(static menu => menu.IsOpen)
            .Distinct()
            .ToArray();
        var openFlyouts = visuals
            .OfType<Button>()
            .Select(static button => button.Flyout)
            .Concat(visuals.OfType<SplitButton>().Select(static button => button.Flyout))
            .OfType<Flyout>()
            .Where(static flyout => flyout.IsOpen)
            .Distinct()
            .ToArray();
        var flyoutTopLevels = openFlyouts
            .Select(static flyout => flyout.Content is Control content ? TopLevel.GetTopLevel(content) : null)
            .OfType<TopLevel>()
            .Distinct()
            .ToArray();
        var flyoutVisuals = flyoutTopLevels
            .SelectMany(static topLevel => topLevel.GetVisualDescendants().OfType<Control>().Prepend(topLevel))
            .Distinct()
            .ToArray();
        var allVisuals = visuals.Concat(flyoutVisuals).Distinct().ToArray();
        var openComboBoxes = allVisuals
            .OfType<ComboBox>()
            .Where(static combo => combo.IsDropDownOpen)
            .Distinct()
            .ToArray();
        var openPopups = allVisuals
            .OfType<Popup>()
            .Where(static popup => popup.IsOpen && popup.Child is not null)
            .Distinct()
            .ToArray();
        var entries = visuals.Select(control => (Control: control, CoordinateRoot: (Visual)root, UseScreenCoordinates: false))
            .Concat(openMenus.Select(menu => (Control: (Control)menu,
                CoordinateRoot: (Visual?)TopLevel.GetTopLevel(menu) ?? root,
                UseScreenCoordinates: true)))
            .Concat(openMenus.SelectMany(menu => Enumerable.Range(0, menu.ItemCount)
                .Select(menu.ContainerFromIndex)
                .OfType<MenuItem>()
                .Where(static item => item.IsVisible)
                .Select(control => (Control: (Control)control,
                    CoordinateRoot: (Visual?)TopLevel.GetTopLevel(control)
                        ?? (Visual?)TopLevel.GetTopLevel(menu)
                        ?? root,
                    UseScreenCoordinates: true))))
            .Concat(openFlyoutMenus.SelectMany(menu => menu.Items
                .OfType<MenuItem>()
                .Where(static item => item.IsVisible)
                .Select(control => (Control)control)
                .Select(control => (Control: control, CoordinateRoot: (Visual)root, UseScreenCoordinates: true))))
            .Concat(openFlyouts.SelectMany(FlyoutControls)
                .Where(static entry => entry.Control.IsVisible)
                .Select(static entry => (entry.Control, entry.CoordinateRoot, UseScreenCoordinates: true)))
            .Concat(openComboBoxes.SelectMany(combo => Enumerable.Range(0, combo.ItemCount)
                .Select(combo.ContainerFromIndex)
                .OfType<Control>()
                .Where(static item => item.IsVisible)
                .Select(control => (Control: (Control)control, CoordinateRoot:
                    (Visual?)TopLevel.GetTopLevel(control) ?? (Visual?)TopLevel.GetTopLevel(combo) ?? root,
                    UseScreenCoordinates: true))))
            .Concat(openPopups.SelectMany(popup => PopupControls(popup, root))
                .Where(static entry => entry.Control.IsVisible)
                .Select(static entry => (entry.Control, entry.CoordinateRoot, UseScreenCoordinates: true)))
            .DistinctBy(static entry => entry.Control)
            .Where(static entry => entry.Control.IsEffectivelyVisible)
            .Take(MaximumVisualNodes + 1)
            .ToArray();
        if (entries.Length > MaximumVisualNodes)
        {
            throw new InvalidOperationException("The browser layout exceeds the observer node limit.");
        }

        var canvasBounds = new Rect(0, 0, root.Bounds.Width, root.Bounds.Height);
        var focused = TopLevel.GetTopLevel(root)?.FocusManager?.GetFocusedElement();
        var controls = entries
            .Select(entry => CreateObservation(root, entry.Control, entry.CoordinateRoot, entry.UseScreenCoordinates, canvasBounds, focused, occlusionRoot, statusBar))
            .OfType<ControlObservation>()
            .ToArray();
        var snapshot = new LayoutSnapshot(
            new LayoutCanvas(canvasBounds.Width, canvasBounds.Height),
            controls);
        var json = JsonSerializer.Serialize(snapshot, LayoutJsonContext.Default.LayoutSnapshot);
        if (json.Length > MaximumJsonLength)
        {
            throw new InvalidOperationException("The browser layout exceeds the observer JSON limit.");
        }

        return json;
    }

    private static ControlObservation? CreateObservation(
        MainView root,
        Control control,
        Visual coordinateRoot,
        bool useScreenCoordinates,
        Rect canvasBounds,
        IInputElement? focused,
        Control? modalSurface,
        Control? statusBar)
    {
        if (control is ContextMenu contextMenu)
        {
            return CreateContextMenuObservation(root, contextMenu, canvasBounds, focused);
        }

        var id = AutomationProperties.GetAutomationId(control);
        var name = AutomationProperties.GetName(control);
        name ??= control switch
        {
            MenuItem menuItem => HeaderText(menuItem.Header),
            ContentControl contentControl => ContentControlText(contentControl),
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var statusBarRemainsVisible = modalSurface?.Name == "SecondarySurfaceFrame"
            && statusBar is not null
            && IsWithin(control, statusBar);
        var occluded = modalSurface is not null
            && !statusBarRemainsVisible
            && !IsWithinOccludedLayer(control, modalSurface);

        var bounds = TransformToCanvas(root, coordinateRoot, control, new Rect(control.Bounds.Size), useScreenCoordinates);
        if (bounds is null)
        {
            return Observe(control, id, name, false, null, null, focused);
        }

        var clipped = bounds.Value.Intersect(canvasBounds);
        var ancestorsVisible = true;
        for (Visual? ancestor = control; ancestor is not null && !ReferenceEquals(ancestor, root); ancestor = ancestor.GetVisualParent())
        {
            if (ancestor is not Control clippingControl)
            {
                continue;
            }

            ancestorsVisible &= clippingControl.IsVisible;

            if (clippingControl.ClipToBounds)
            {
                var ancestorBounds = TransformToCanvas(root, coordinateRoot, clippingControl, new Rect(clippingControl.Bounds.Size), useScreenCoordinates);
                if (ancestorBounds is { } value)
                {
                    clipped = clipped.Intersect(value);
                }
            }

            if (clippingControl.Clip is { } clip)
            {
                var clipBounds = TransformToCanvas(root, coordinateRoot, clippingControl, clip.Bounds, useScreenCoordinates);
                if (clipBounds is { } value)
                {
                    clipped = clipped.Intersect(value);
                }
            }
        }

        var visible = !occluded && ancestorsVisible && root.IsVisible && bounds.Value.Width > 0 && bounds.Value.Height > 0 && clipped.Width > 0 && clipped.Height > 0;
        return Observe(control, id, name, visible, ToLayoutRect(bounds.Value), visible ? ToLayoutRect(clipped) : null, focused);
    }

    private static ControlObservation? CreateContextMenuObservation(
        MainView root,
        ContextMenu menu,
        Rect canvasBounds,
        IInputElement? focused)
    {
        var id = AutomationProperties.GetAutomationId(menu);
        var name = AutomationProperties.GetName(menu);
        if (!menu.IsOpen || (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(name)))
        {
            return null;
        }

        var items = Enumerable.Range(0, menu.ItemCount)
            .Select(menu.ContainerFromIndex)
            .OfType<MenuItem>()
            .Where(static item => item.IsVisible && item.Bounds.Width > 0 && item.Bounds.Height > 0)
            .ToArray();
        var popupTopLevel = items
            .Select(TopLevel.GetTopLevel)
            .FirstOrDefault(static topLevel => topLevel is not null);
        Rect? bounds = null;
        if (popupTopLevel is not null
            && !ReferenceEquals(popupTopLevel, TopLevel.GetTopLevel(root)))
        {
            // ContextMenu is a logical popup owner. Its PopupRoot supplies the rendered menu bounds.
            // Map that popup through screen coordinates so the surface and its item hit targets share
            // the same canvas projection, including when the popup is placed by a separate TopLevel.
            bounds = TransformToCanvas(
                root,
                popupTopLevel,
                popupTopLevel,
                new Rect(popupTopLevel.Bounds.Size),
                useScreenCoordinates: true);
        }

        if (bounds is null)
        {
            foreach (var item in items)
            {
                var itemTopLevel = (Visual?)TopLevel.GetTopLevel(item) ?? root;
                var itemBounds = TransformToCanvas(
                    root,
                    itemTopLevel,
                    item,
                    new Rect(item.Bounds.Size),
                    useScreenCoordinates: !ReferenceEquals(itemTopLevel, root));
                if (itemBounds is { } value)
                {
                    bounds = bounds is { } current ? current.Union(value) : value;
                }
            }
        }

        if (bounds is null)
        {
            return Observe(menu, id, name, false, null, null, focused);
        }

        var clipped = bounds.Value.Intersect(canvasBounds);
        var visible = clipped.Width > 0 && clipped.Height > 0;
        return Observe(
            menu,
            id,
            name,
            visible,
            ToLayoutRect(bounds.Value),
            visible ? ToLayoutRect(clipped) : null,
            focused);
    }

    private static Rect? TransformToCanvas(
        MainView canvas,
        Visual coordinateRoot,
        Visual visual,
        Rect bounds,
        bool useScreenCoordinates = false)
    {
        if (!useScreenCoordinates
            && ReferenceEquals(TopLevel.GetTopLevel(visual), TopLevel.GetTopLevel(canvas))
            && visual.TransformToVisual(canvas) is { } canvasTransform)
        {
            return TransformBounds(canvasTransform, bounds);
        }

        if (useScreenCoordinates)
        {
            return BoundsFromPoints(
                canvas.PointToClient(visual.PointToScreen(bounds.TopLeft)),
                canvas.PointToClient(visual.PointToScreen(bounds.TopRight)),
                canvas.PointToClient(visual.PointToScreen(bounds.BottomLeft)),
                canvas.PointToClient(visual.PointToScreen(bounds.BottomRight)));
        }

        if (ReferenceEquals(coordinateRoot, canvas))
        {
            return null;
        }

        var popupTransform = visual.TransformToVisual(coordinateRoot);
        if (popupTransform is null)
        {
            return null;
        }

        var popupBounds = TransformBounds(popupTransform.Value, bounds);
        var topLeft = canvas.PointToClient(coordinateRoot.PointToScreen(popupBounds.TopLeft));
        var topRight = canvas.PointToClient(coordinateRoot.PointToScreen(popupBounds.TopRight));
        var bottomLeft = canvas.PointToClient(coordinateRoot.PointToScreen(popupBounds.BottomLeft));
        var bottomRight = canvas.PointToClient(coordinateRoot.PointToScreen(popupBounds.BottomRight));
        return BoundsFromPoints(topLeft, topRight, bottomLeft, bottomRight);
    }

    private static string? HeaderText(object? header) => header switch
    {
        string text => text,
        TextBlock textBlock => textBlock.Text,
        _ => header?.ToString(),
    };

    private static string? ContentControlText(ContentControl contentControl) =>
        contentControl.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(static block => block.IsVisible && !string.IsNullOrWhiteSpace(block.Text))?.Text
        ?? contentControl.Content switch
        {
            string text => text,
            TextBlock textBlock => textBlock.Text,
            _ => null,
        };

    private static IEnumerable<(Control Control, Visual CoordinateRoot)> PopupControls(Popup popup, Visual fallbackRoot)
    {
        if (popup.Child is not { } child)
        {
            yield break;
        }

        var coordinateRoot = (Visual?)TopLevel.GetTopLevel(child) ?? fallbackRoot;
        yield return (child, coordinateRoot);
        foreach (var control in child.GetVisualDescendants().OfType<Control>())
        {
            yield return (control, coordinateRoot);
        }
    }

    private static IEnumerable<(Control Control, Visual CoordinateRoot)> FlyoutControls(Flyout flyout)
    {
        if (flyout.Content is not Control content)
        {
            yield break;
        }

        var coordinateRoot = (Visual?)TopLevel.GetTopLevel(content) ?? content;
        yield return (content, coordinateRoot);
        foreach (var control in content.GetVisualDescendants().OfType<Control>())
        {
            yield return (control, coordinateRoot);
        }
    }

    private static Rect BoundsFromPoints(Point topLeft, Point topRight, Point bottomLeft, Point bottomRight)
    {
        var left = Math.Min(Math.Min(topLeft.X, topRight.X), Math.Min(bottomLeft.X, bottomRight.X));
        var top = Math.Min(Math.Min(topLeft.Y, topRight.Y), Math.Min(bottomLeft.Y, bottomRight.Y));
        var right = Math.Max(Math.Max(topLeft.X, topRight.X), Math.Max(bottomLeft.X, bottomRight.X));
        var bottom = Math.Max(Math.Max(topLeft.Y, topRight.Y), Math.Max(bottomLeft.Y, bottomRight.Y));
        return new Rect(left, top, right - left, bottom - top);
    }

    private static ControlObservation Observe(
        Control control,
        string? id,
        string? name,
        bool visible,
        LayoutRect? bounds,
        LayoutRect? clipped,
        IInputElement? focused)
    {
        var text = control switch
        {
            TextBlock block => block.Text,
            Button button when button.Content is string content => content,
            Button button when button.Content is TextBlock content => content.Text,
            _ => null,
        };
        var value = control switch
        {
            TextBox textBox => textBox.Text,
            ExpressionEditor expressionEditor => expressionEditor.Text,
            NumericUpDown numeric when numeric.Value is { } number => number.ToString(CultureInfo.InvariantCulture),
            ComboBox combo when visible => combo.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(block => block.IsVisible)?.Text ?? combo.SelectedItem?.ToString(),
            _ => null,
        };
        return new ControlObservation(
            id ?? string.Empty,
            Limit(name),
            Limit(ToolTip.GetTip(control) as string),
            control.GetType().Name,
            control.IsEffectivelyEnabled,
            visible,
            bounds,
            clipped,
            Limit(text),
            Limit(value),
            control is ToggleButton toggle ? toggle.IsChecked : null,
            SelectedFor(control),
            IsFocused(control, focused));
    }

    private static bool IsWithinOccludedLayer(Control control, Control modalSurface)
    {
        if (IsWithin(control, modalSurface))
        {
            return true;
        }

        var popup = control.GetVisualAncestors().OfType<Popup>().FirstOrDefault();
        if (popup?.PlacementTarget is Visual placementTarget && IsWithin(placementTarget, modalSurface))
        {
            return true;
        }

        var logicalAncestors = (control as ILogical)?.GetLogicalAncestors() ?? [];
        if (logicalAncestors.OfType<Popup>().Any(logicalPopup =>
            logicalPopup.PlacementTarget is Visual logicalPlacementTarget
            && IsWithin(logicalPlacementTarget, modalSurface)))
        {
            return true;
        }

        return logicalAncestors.OfType<ComboBox>().Any(comboBox =>
            comboBox.IsDropDownOpen && IsWithin(comboBox, modalSurface));
    }

    private static bool IsWithin(Visual visual, Visual ancestor) =>
        ReferenceEquals(visual, ancestor)
        || visual.GetVisualAncestors().Any(candidate => ReferenceEquals(candidate, ancestor));

    private static bool IsFocused(Control control, IInputElement? focused) =>
        ReferenceEquals(control, focused)
        || (focused is Visual focusedVisual && control.GetVisualDescendants().Any(visual => ReferenceEquals(visual, focusedVisual)));

    private static bool? SelectedFor(Control control)
    {
        for (Visual? visual = control; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is DataGridRow row)
            {
                return row.IsSelected;
            }

            if (visual is ListBoxItem item)
            {
                return item.IsSelected;
            }
        }

        return null;
    }

    private static string? Limit(string? value) => value is null || value.Length <= MaximumTextLength
        ? value
        : value[..MaximumTextLength];

    private static Rect TransformBounds(Matrix transform, Rect rect)
    {
        var topLeft = transform.Transform(rect.TopLeft);
        var topRight = transform.Transform(rect.TopRight);
        var bottomLeft = transform.Transform(rect.BottomLeft);
        var bottomRight = transform.Transform(rect.BottomRight);
        var left = Math.Min(Math.Min(topLeft.X, topRight.X), Math.Min(bottomLeft.X, bottomRight.X));
        var top = Math.Min(Math.Min(topLeft.Y, topRight.Y), Math.Min(bottomLeft.Y, bottomRight.Y));
        var right = Math.Max(Math.Max(topLeft.X, topRight.X), Math.Max(bottomLeft.X, bottomRight.X));
        var bottom = Math.Max(Math.Max(topLeft.Y, topRight.Y), Math.Max(bottomLeft.Y, bottomRight.Y));
        return new Rect(left, top, right - left, bottom - top);
    }

    private static LayoutRect ToLayoutRect(Rect value) => new(value.X, value.Y, value.Width, value.Height);

    private sealed record LayoutSnapshot(LayoutCanvas Canvas, IReadOnlyList<ControlObservation> Controls);

    private sealed record LayoutCanvas(double Width, double Height);

    private sealed record ControlObservation(
        string Id,
        string? Name,
        string? ToolTip,
        string Type,
        bool Enabled,
        bool Visible,
        LayoutRect? Bounds,
        LayoutRect? ClipBounds,
        string? Text,
        string? Value,
        bool? Checked,
        bool? Selected,
        bool Focused);

    private sealed record LayoutRect(double X, double Y, double Width, double Height);

    /// <summary>Provides JSON metadata for browser layout snapshots.</summary>
    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(LayoutSnapshot))]
    private partial class LayoutJsonContext : JsonSerializerContext;
}
