using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared native/Skia example; no backend-specific template or item construction.</summary>
public partial class RenderSampleDataTemplates
{
    private readonly ObservableCollection<CompatibilityCaption> _items = new()
    {
        new() { Text = "First" }, new CompatibilityFeaturedCaption { Text = "Featured" }, new() { Text = "Third" }
    };
    private IDrawingItemsPanelTemplate? _horizontal;
    private int _sequence = 3;
    public RenderSampleDataTemplates()
    {
        InitializeModule();
        _horizontal = TemplateItems.ItemsPanel;
        TemplateItems.ItemsSource = _items;
        InlineItems.ItemsSource = _items;
        ImplicitItems.ItemsSource = _items;
        ScopedCaption.Content = _items[1];
        NativeCaption.Content = new CompatibilityNativeCaption();
        ApplicationCaption.Content = new CompatibilityApplicationCaption();
        InlineCaption.Content = _items[0];
        ThemeCaption.Content = _items[1];
        AddItem.Click += (_, _) => _items.Add(new CompatibilityCaption { Text = "Item " + ++_sequence });
        MoveItem.Click += (_, _) => { if (_items.Count > 1) _items.Move(0, _items.Count - 1); };
        SwapPanel.Click += (_, _) => TemplateItems.ItemsPanel = TemplateItems.ItemsPanel is null ? _horizontal : null;
        ChangeCaption.Click += (_, _) =>
        {
            _items[0].Text = "Updated " + ++_sequence;
            Resources["CaptionBrush"] = new SolidColorBrush((_sequence & 1) == 0 ? Color.FromHtml("#1677ff") : Color.FromHtml("#fa8c16"));
        };
        var localTemplate = ImplicitScope.DataTemplates[0];
        ToggleScope.Click += (_, _) =>
        {
            if (ImplicitScope.DataTemplates.Count == 0) ImplicitScope.DataTemplates.Add(localTemplate);
            else ImplicitScope.DataTemplates.Clear();
        };
    }
}
