using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

public sealed class AntDesignMultiSelectPresenter : DrawingMultiSelectPresenter
{
    public static readonly BindableProperty<AntDesignMultiSelectPresenter, DrawingControlTheme?> TokenThemeProperty = BindableProperty<AntDesignMultiSelectPresenter, DrawingControlTheme?>.Create(nameof(TokenTheme), null,
        propertyChanged: static (presenter, _, _) => presenter.Synchronize());
    public DrawingControlTheme? TokenTheme { get => GetValue(TokenThemeProperty); set => SetValue(TokenThemeProperty, value); }
    public static readonly BindableProperty<AntDesignMultiSelectPresenter, double> TokenHeightProperty = BindableProperty<AntDesignMultiSelectPresenter, double>.Create(nameof(TokenHeight), 24d,
        propertyChanged: static (presenter, _, _) => presenter.Synchronize(), options: BindablePropertyOptions.AffectsMeasure);
    public double TokenHeight { get => GetValue(TokenHeightProperty); set => SetValue(TokenHeightProperty, value); }
    private readonly object _appearance = new();
    protected override void PrepareTag(DrawingTag tag)
    {
        if (TokenTheme is { } theme) tag.SetValueFromProvider(DrawingControl.ThemeProperty, theme, BindableValuePriority.ThemeTrigger, _appearance);
        else tag.ClearValueFromProvider(DrawingControl.ThemeProperty, _appearance);
        var compact = TokenHeight <= 16d;
        if (compact) { if (!tag.StyleClasses.Contains("compact")) tag.StyleClasses.Add("compact"); }
        else tag.StyleClasses.Remove("compact");
        var scope = Context?.Scope as DrawingElement;
        var tagFontSize = compact && (scope is null || !AntDesignMultiSelectLayout.HasExplicitFontSize(scope)) ? 12d : scope?.FontSize ?? 14d;
        tag.SetValueFromProvider(HeightProperty, TokenHeight, BindableValuePriority.ThemeTrigger, _appearance);
        tag.SetValueFromProvider(FontSizeProperty, tagFontSize, BindableValuePriority.ThemeTrigger, _appearance);
        tag.ClearValueFromProvider(DrawingTextElement.LineHeightProperty, _appearance);
        tag.SetValueFromProvider(DrawingContentControl.PaddingProperty, new Thickness(4, 0), BindableValuePriority.ThemeTrigger, _appearance);
        tag.SetValueFromProvider(BorderThicknessProperty, Thickness.Zero, BindableValuePriority.ThemeTrigger, _appearance);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var result = base.MeasureOverride(constraint);
        if (Slot(DrawingMultiSelectSlot.Overflow) is { } overflow)
            overflow.SetValueFromProvider(DrawingToolTip.TipProperty, HiddenCount > 0 ? string.Join(", ", HiddenEntries.Select(item => item.Text)) : null, BindableValuePriority.StyleTrigger, _appearance);
        return result;
    }
    protected override void OnDispose()
    {
        if (Slot(DrawingMultiSelectSlot.Overflow) is { IsDisposed: false } overflow) overflow.ClearValueFromProvider(DrawingToolTip.TipProperty, _appearance);
        base.OnDispose();
    }
}

public static class AntDesignMultiSelectTemplates
{
    public static IDrawingDataTemplate Option { get; } = new DrawingDataTemplate((item, host) =>
    {
        if (item is not DrawingMultiSelectOption option) return new DrawingTextBlock { Text = item?.ToString() };
        DrawingMultiSelect? owner = null;
        for (var node = host; node is not null; node = node.LogicalParent ?? node.VisualParent)
            if (node is DrawingMultiSelect select) { owner = select; break; }
        var grid = new DrawingGrid { IsHitTestVisible = false }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        DrawingElement label = owner?.ItemTemplate is { } template ? new DrawingDataContentPresenter { Content = option.Item, ContentTemplate = template, VerticalContentAlignment = VerticalAlignment.Center } :
            new DrawingTextBlock { Theme = null, Text = option.Text, VerticalAlignment = VerticalAlignment.Center, Trimming = MicroSugar.Mxui.Rendering.TextLayoutTrimming.CharacterEllipsis };
        // ItemsControl supplies the template's data scope, not the row presenter.
        // Resolve the actual row after attachment so disabled/theme/recycled-row
        // appearance is observed without capturing a former container.
        BindableProperty foreground = label is DrawingTextBlock ? DrawingTextBlock.ForegroundProperty : DrawingContentPresenter.ForegroundProperty;
        label.SetSourceBinding(foreground, DrawingSourceReference.Ancestor<DrawingListBoxItem>(1, DrawingAncestorTree.Visual),
            static source => ((DrawingListBoxItem)source).Foreground, nameof(DrawingListBoxItem.Foreground));
        var check = new AntDesignTagGlyph { IsCheck = true, Width = 12, Height = 12, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        check.SetDynamicResource(AntDesignTagGlyph.ForegroundProperty, "antd.primary");
        check.SetBinding(DrawingElement.IsVisibleProperty, new TypedBinding<DrawingMultiSelectOption, bool>(option, static source => source.IsSelected, nameof(DrawingMultiSelectOption.IsSelected)));
        DrawingGrid.SetColumn(check, 1); grid.Children.Add(label); grid.Children.Add(check); return grid;
    }, null);
}
