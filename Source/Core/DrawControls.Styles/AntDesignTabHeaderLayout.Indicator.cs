using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

// TabControl.IndicatorTemplate: when set, each header builds its own indicator from the template (shown while the header
// is selected, on the same content-facing edge) and the theme indicator is hidden.
public sealed partial class AntDesignTabHeaderLayout
{
    private IDrawingElement? _customIndicator;
    private IDrawingDataTemplate? _customTemplate;
    private DrawingToggleButton? _header;

    private void RefreshCustomIndicator()
    {
        var template = IsDisposed ? null : _owner?.IndicatorTemplate;
        var header = template is null ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingToggleButton;
        if (!ReferenceEquals(header, _header))
        {
            if (_header is not null) _header.PropertyChanged -= HeaderChanged;
            _header = header;
            if (header is not null) header.PropertyChanged += HeaderChanged;
        }
        if (!ReferenceEquals(template, _customTemplate))
        {
            if (_customIndicator is { } old) { _customIndicator = null; Children.Remove(old); old.Dispose(); }
            _customTemplate = template;
            if (template is not null && !IsDisposed)
            {
                var created = template.Create(header?.DataContext);
                created.IsHitTestVisible = false;
                _customIndicator = created;
                Children.Add(created);
            }
        }
        // Theme indicator only without a custom one.
        foreach (var child in Children)
            if (child is AntDesignMenuSelectionIndicator indicator)
            {
                if (_customIndicator is null) indicator.ClearValueFromProvider(IsVisibleProperty, _customAppearance);
                else indicator.SetValueFromProvider(IsVisibleProperty, false, BindableValuePriority.ThemeTrigger, _customAppearance);
            }
        UpdateCustomIndicatorVisibility();
        InvalidateMeasure();
    }

    private readonly object _customAppearance = new();
    private void HeaderChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(DrawingToggleButton.IsChecked)) UpdateCustomIndicatorVisibility(); }
    private void UpdateCustomIndicatorVisibility()
    { if (_customIndicator is { IsDisposed: false } custom) custom.IsVisible = _header is { IsChecked: true }; }
}
