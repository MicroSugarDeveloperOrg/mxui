using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Conservative proof that settled passive template values may be shared.
/// Unknown style behavior keeps the authoritative per-item factory.</summary>
internal static class DrawingTemplateLayoutStyles
{
    private static readonly HashSet<BindableProperty> Supported = new()
    {
        DrawingElement.WidthProperty, DrawingElement.HeightProperty, DrawingElement.MinWidthProperty,
        DrawingElement.MinHeightProperty, DrawingElement.MaxWidthProperty, DrawingElement.MaxHeightProperty,
        DrawingElement.MarginProperty, DrawingElement.HorizontalAlignmentProperty, DrawingElement.VerticalAlignmentProperty,
        DrawingElement.BackgroundProperty, DrawingElement.BorderBrushProperty, DrawingElement.BorderThicknessProperty,
        DrawingElement.CornerRadiusProperty, DrawingElement.ClipToBoundsProperty, DrawingElement.OpacityProperty,
        DrawingElement.IsVisibleProperty, DrawingElement.IsHitTestVisibleProperty,
        DrawingElement.FontFamilyProperty, DrawingElement.FontSizeProperty, DrawingElement.FontWeightProperty,
        DrawingElement.FontStyleProperty, DrawingElement.FlowDirectionProperty,
        DrawingContentPresenter.PaddingProperty, DrawingStack.OrientationProperty, DrawingStack.SpacingProperty,
        DrawingGrid.RowProperty, DrawingGrid.ColumnProperty, DrawingGrid.RowSpanProperty, DrawingGrid.ColumnSpanProperty,
        DrawingGrid.RowSpacingProperty, DrawingGrid.ColumnSpacingProperty,
        DrawingTextBlock.TextProperty, DrawingTextBlock.ForegroundProperty, DrawingTextBlock.TextStyleProperty,
        DrawingTextBlock.WrappingProperty, DrawingTextBlock.TrimmingProperty, DrawingTextBlock.TextAlignmentProperty,
        DrawingTextBlock.DirectionProperty, DrawingTextBlock.MaxLinesProperty, DrawingTextBlock.LineHeightProperty,
        DrawingElement.BackgroundOriginProperty, DrawingElement.BackgroundClipProperty,
        DrawingElement.BackgroundPositionProperty, DrawingElement.BackgroundSizeProperty, DrawingElement.BackgroundRepeatProperty,
        DrawingCssBackground.PositionXProperty, DrawingCssBackground.PositionYProperty,
        DrawingCssBackground.ImageProperty, DrawingCssBackground.ColorProperty
    };
    private static readonly HashSet<BindableProperty> SelectionAppearance = new()
    {
        DrawingTextBlock.SelectionBrushProperty, DrawingTextBlock.SelectionHandleBrushProperty,
        DrawingTextBlock.SelectionHandlePresenterProperty, DrawingTextBlock.IsSelectionMagnifierEnabledProperty,
        DrawingTextBlock.IsSelectionHandlesEnabledProperty, DrawingTextBlock.SelectionHandleSizeProperty,
        DrawingTextBlock.SelectionHandleHitTestPaddingProperty
    };

    internal static IDrawingElement[] Collect(IDrawingElement root)
    {
        var nodes = new List<IDrawingElement>();
        void Visit(IDrawingElement node)
        {
            nodes.Add(node);
            if (node is IDrawingContainer container)
                foreach (var child in container.Children) Visit(child);
        }
        Visit(root); return nodes.ToArray();
    }

    internal static Dictionary<BindableProperty, object?> LocalValues(DrawingElement element)
        => Supported.Where(property => property.IsValidOwner(element.GetType()) && element.GetValueSource(property) == ValueSource.Local)
            .ToDictionary(property => property, property => element.GetValue(property));
    internal static BindableProperty? PropertyFor(DrawingElement element, string? name)
        => Supported.FirstOrDefault(property => property.Name == name && property.IsValidOwner(element.GetType()));

    private static bool Reject(string reason)
    { using (RenderPerformanceDiagnostics.Begin("Template.Layout.Rejected", reason)) { } return false; }

    // A CSS solid background is expanded by the compiler into independently
    // cascading longhands and known composition factories. Its settled color is
    // the snapshot; image/layout paint and arbitrary value sources are not.
    private static bool SimpleBackground(DrawingElement target) =>
        target.GetValue(DrawingCssBackground.ImageProperty) is null &&
        target.GetValue(DrawingCssBackground.ColorProperty) is null or SolidColorBrush &&
        target.BackgroundOrigin.Count == 1 && target.BackgroundOrigin[0] == DrawingBrushBox.PaddingBox &&
        target.BackgroundClip.Count == 1 && target.BackgroundClip[0] == DrawingBrushBox.BorderBox &&
        DefaultPositions(target.BackgroundPosition) && DefaultSizes(target.BackgroundSize) && DefaultRepeat(target.BackgroundRepeat) &&
        DefaultPositions(target.GetValue(DrawingCssBackground.PositionXProperty)) && DefaultPositions(target.GetValue(DrawingCssBackground.PositionYProperty));

    private static bool DefaultPositions(object? value) => value is DrawingBrushList<DrawingBrushPosition> { Count: 1 } positions &&
        Zero(positions[0].X) && Zero(positions[0].Y);
    private static bool Zero(DrawingLength value) => value.Expression is null && value.Value == 0 && value.Offset == 0 && value.Em == 0 && value.Rem == 0;
    private static bool DefaultSizes(object? value) => value is DrawingBrushList<DrawingBrushSize> { Count: 1 } sizes &&
        sizes[0] is { Width: null, Height: null, Mode: DrawingBrushSizeMode.Explicit };
    private static bool DefaultRepeat(object? value) => value is DrawingBrushList<DrawingBrushRepeat> { Count: 1 } repeat &&
        repeat[0] is { X: DrawingBrushRepeatMode.Repeat, Y: DrawingBrushRepeatMode.Repeat };

    private static bool SolidInput(DrawingElement target, object? value, int depth = 0)
    {
        if (depth > 16) return false;
        return value switch
        {
            null or Color or SolidColorBrush => true,
            DrawingStyleLiteral literal => SolidInput(target, literal.Value, depth + 1),
            DrawingStyleResourceReference { Converter: null } resource =>
                !target.TryFindResource(resource.Key, target.ActualThemeVariant, out var resolved) || SolidInput(target, resolved, depth + 1),
            DrawingCssPaint { IsColorExpression: true } paint => paint.Inputs.All(input => SolidInput(target, input, depth + 1)),
            _ => false
        };
    }

    private static bool BackgroundSetter(DrawingElement target, DrawingStyleSetter setter)
    {
        if (!SimpleBackground(target)) return false;
        var property = setter.Property; var value = setter.Value;
        if (property == DrawingElement.BackgroundProperty) return ReferenceEquals(value, DrawingCssBackground.Instance);
        if (property == DrawingElement.BackgroundOriginProperty)
            return value is DrawingBrushList<DrawingBrushBox> { Count: 1 } origin && origin[0] == DrawingBrushBox.PaddingBox;
        if (property == DrawingElement.BackgroundClipProperty)
            return value is DrawingBrushList<DrawingBrushBox> { Count: 1 } clip && clip[0] == DrawingBrushBox.BorderBox;
        if (property == DrawingElement.BackgroundPositionProperty)
            return ReferenceEquals(value, DrawingCssBackgroundPosition.Instance) || DefaultPositions(value);
        if (property == DrawingCssBackground.PositionXProperty || property == DrawingCssBackground.PositionYProperty)
            return DefaultPositions(value is DrawingCssBackgroundAxis axis ? axis.Input : value);
        if (property == DrawingElement.BackgroundSizeProperty) return DefaultSizes(value);
        if (property == DrawingElement.BackgroundRepeatProperty) return DefaultRepeat(value);
        if (property == DrawingCssBackground.ImageProperty || property == DrawingCssBackground.ColorProperty)
            return value is DrawingCssBackgroundPart part && part.IsImage == (property == DrawingCssBackground.ImageProperty) && SolidInput(target, part.Input);
        return false;
    }

    internal static IEnumerable<DrawingStyleCollection> Collections(IDrawingElement root)
    {
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        for (IDrawingElement? node = root; node is not null && seen.Add(node); node = node.LogicalParent ?? node.TemplatedParent ?? node.VisualParent)
            if (node is DrawingElement element && element.ExistingStyles is { } styles) yield return styles;
        if (DrawingTree.GetVisualTreeRoot(root) is DrawingScene scene)
        {
            if (scene.Application is { } application) yield return application.Styles;
            foreach (var scope in scene.DataTemplateFallbackHosts.OfType<DrawingStyleScope>()) yield return scope.Styles;
        }
    }

    internal static bool CanShare(IDrawingElement root, IReadOnlyList<Type> types,
        IReadOnlyCollection<BindableProperty> boundProperties)
    {
        // Only explicitly understood properties may bypass their ordinary setters. The surface
        // separately checks node ownership, concrete value types and its own presentation limits.
        if (boundProperties.Any(property => !Supported.Contains(property))) return Reject("binding-property");
        var nodes = Collect(root);
        if (nodes.Length != types.Count) return Reject("node-count");
        foreach (var collection in Collections(root))
            foreach (var style in collection)
                if (style is not IDrawingPassiveLayoutStyle || style is DrawingStyles nested && !Audited(nested)) return Reject("style-package:" + style.GetType().Name);
        var supported = true;
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i]; var type = node.GetType();
            if (type != types[i] || type != typeof(DrawingBorder) && type != typeof(DrawingGrid) &&
                type != typeof(DrawingStack) && type != typeof(DrawingTextBlock)) return Reject("node-type:" + type.Name);
            var element = (DrawingElement)node;
            if (element.IsDisposed || !element.IsHitTestVisible || element.Focusable || element.IsFocused || element.Transitions is not null ||
                element.FlowDirection != DrawingFlowDirection.LeftToRight ||
                element.GetValue(DrawingElement.EffectsProperty).Count != 0 || !element.RenderTransform.Equals(DrawingTransform.Identity) ||
                element.RenderTransformSource is not null || element.Clip is not null || element.ZIndex != 0 ||
                element.WidthLength is not null || element.HeightLength is not null || element.MinWidthLength is not null ||
                element.MinHeightLength is not null || element.MaxWidthLength is not null || element.MaxHeightLength is not null ||
                element.MarginLength is not null || element.PaddingLength is not null ||
                element.Background is not (null or SolidColorBrush) || element.BorderBrush is not (null or SolidColorBrush)) return Reject("element-properties:" + type.Name);
            if (!SimpleBackground(element)) return Reject("background-paint");
            if (node is DrawingTextBlock text && (text.IsSelectable || text.RichText is not null || text.ParagraphOptions is not null ||
                text.Language is not null || text.Trimming == TextLayoutTrimming.WordEllipsis ||
                text.Foreground is not (null or SolidColorBrush))) return Reject("text-properties");
            if (node is DrawingBorder border && (border.GetValue(DrawingBorder.BoxShadowProperty).Count != 0 || border.HorizontalContentAlignment != HorizontalAlignment.Stretch ||
                border.VerticalContentAlignment != VerticalAlignment.Stretch)) return Reject("border-properties");
            if (node is DrawingGrid grid && (grid.RowDefinitions.Any(row => row.MinHeight != 0 || row.MaxHeight != 0) ||
                grid.ColumnDefinitions.Any(column => column.MinWidth != 0 || column.MaxWidth != 0))) return Reject("grid-tracks");
            if (element.ExistingStyles is { } local && !Audited(local)) return Reject("node-style-package");
            if (node is DrawingControl control && DrawingStyleCascade.TryGet(control, out var cascade))
                foreach (var entry in cascade!.LayoutStyleSheets)
                    foreach (var rule in entry.Sheet.Rules)
                    {
                        if (!rule.Selector.CanMatchType(type)) continue;
                        var match = rule.Selector.PassiveLayoutMatch(control, entry.Scope);
                        if (match == false) continue;
                        if (match is null || rule.Animations.Count != 0 || rule.CssMotion is not null || rule.Variables.Count != 0)
                        { Reject("selector-or-motion:" + rule.Selector); supported = false; continue; }
                        foreach (var setter in rule.Setters)
                        {
                            if (!setter.Property.IsValidOwner(type))
                            { Reject("setter-owner:" + setter.Property.Name); supported = false; continue; }
                            // These properties have no paint, geometry or input effect
                            // while selection is disabled. A later IsSelectable change
                            // invalidates qualification and uses the ordinary factory.
                            var inactiveSelection = element is DrawingTextBlock { IsSelectable: false } && SelectionAppearance.Contains(setter.Property);
                            if (!BackgroundSetter(element, setter) && (!Supported.Contains(setter.Property) && !inactiveSelection ||
                                setter.Value is IBindableValueFactory or DrawingStyleVariableReference ||
                                setter.Value is DrawingStyleResourceReference { Converter: not null }))
                            { Reject("setter:" + setter.Property.Name); supported = false; }
                        }
                    }
        }
        return supported;
    }

    private static bool Audited(IEnumerable<IDrawingStyle> styles)
        => styles.All(style => style is IDrawingPassiveLayoutStyle && (style is not DrawingStyles nested || Audited(nested)));
}
