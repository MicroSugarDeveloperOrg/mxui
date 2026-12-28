using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    private ControlLocalization? _controlLocalization;
    protected void RegisterControlText(BindableProperty property, string key) => SetControlText(property, key);
    protected void RegisterControlCulture(BindableProperty property) => (_controlLocalization ??= new(this)).Set(property, null, true);
    protected void RegisterControlTextRefresh(Action refresh) => (_controlLocalization ??= new(this)).Add(refresh);
    internal void SetControlText(BindableProperty property, string? key) => (_controlLocalization ??= new(this)).Set(property, key, false);
    internal void RefreshControlLocalization() => _controlLocalization?.Attach();
    private sealed class ControlLocalization : IDisposable
    {
        private readonly DrawingElement _owner;
        private readonly Dictionary<BindableProperty, (string? Key, bool Culture)> _properties = new();
        private readonly List<Action> _refresh = new();
        private IControlTextSource? _source;
        private bool _updating, _disposed;

        internal ControlLocalization(DrawingElement owner)
        {
            _owner = owner;
            owner.CaptureInheritedValue(DrawingControlText.SourceProperty);
        }

        internal void Set(BindableProperty property, string? key, bool culture)
        {
            if (key is null && !culture) { _properties.Remove(property); _owner.ClearValueFromProvider(property, this); }
            else _properties[property] = (key, culture);
            Attach();
        }
        internal void Add(Action refresh) { _refresh.Add(refresh); Attach(); }
        internal void Attach()
        {
            if (_disposed || _updating) return;
            if (_owner.IsDisposed) { Dispose(); return; }
            var source = _owner.LogicalRoot is DrawingScene || _owner.VisualRoot is DrawingScene ? DrawingControlText.SourceFor(_owner) : null;
            if (!ReferenceEquals(source, _source))
            { if (_source is not null) _source.Changed -= Changed; _source = source; if (_source is not null) _source.Changed += Changed; }
            Refresh();
        }
        private void Changed(object? sender, EventArgs args) => Refresh();
        private void Refresh()
        {
            if (_disposed || _updating || _owner.IsDisposed) return;
            _updating = true;
            try
            {
                var attached = _owner.LogicalRoot is DrawingScene || _owner.VisualRoot is DrawingScene;
                foreach (var pair in _properties.ToArray())
                {
                    if (!attached || pair.Value.Culture && _source is null) _owner.ClearValueFromProvider(pair.Key, this);
                    else _owner.SetValueFromProvider(pair.Key, pair.Value.Culture ? _source!.FormattingCulture.Name :
                        _source?.Get(pair.Value.Key!) ?? ControlTextResources.Get(pair.Value.Key!), BindableValuePriority.Localization, this);
                    if (_owner.IsDisposed) return;
                }
                if (attached) { foreach (var refresh in _refresh.ToArray()) { refresh(); if (_owner.IsDisposed) return; } _owner.InvalidateVisual(); }
            }
            finally { _updating = false; }
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true; if (_source is not null) _source.Changed -= Changed; _source = null;
            if (!_owner.IsDisposed) foreach (var property in _properties.Keys.ToArray()) _owner.ClearValueFromProvider(property, this);
            _properties.Clear(); _refresh.Clear();
        }
    }
}

/// <summary>Theme-independent resource keys for template text and accessible names.
/// Contributions sit below all themes, styles, template bindings and user local values.</summary>
public static class DrawingControlText
{
    public static readonly BindableProperty<DrawingElement,IControlTextSource?> SourceProperty = BindableProperty<DrawingElement,IControlTextSource?>.CreateAttached("Source",null,
        inherits:true,propertyChanged:static(target,_,_)=>target.RefreshControlLocalization());
    public static IControlTextSource? GetSource(DrawingElement target)=>target.GetValue(SourceProperty);
    public static void SetSource(DrawingElement target,IControlTextSource? source)=>target.SetValue(SourceProperty,source);
    public static IControlTextSource? SourceFor(IDrawingElement element)=>(element as DrawingElement)?.GetValue(SourceProperty)??ControlTextResources.For(ApplicationFor(element));
    internal static IMxuiApplication? ApplicationFor(IDrawingElement element) =>
        (DrawingTree.GetLogicalRoot(element) as DrawingScene ?? DrawingTree.GetVisualRoot(element) as DrawingScene)?.Application;
    public static string Get(IDrawingElement element, string key, IReadOnlyDictionary<string, object?>? arguments = null)
        => SourceFor(element)?.Get(key,arguments)??ControlTextResources.Get(key, ApplicationFor(element), arguments);
    public static readonly BindableProperty<DrawingElement, string?> TextKeyProperty = BindableProperty<DrawingElement, string?>.CreateAttached("TextKey", null,
        propertyChanged: static (target, _, key) => target.SetControlText(target is DrawingTextBlock ? DrawingTextBlock.TextProperty :
            throw new ArgumentException("TextKey requires a DrawingTextBlock."), key));
    public static readonly BindableProperty<DrawingElement, string?> ContentKeyProperty = BindableProperty<DrawingElement, string?>.CreateAttached("ContentKey", null,
        propertyChanged: static (target, _, key) => target.SetControlText(target is DrawingContentControl ? DrawingContentControl.ContentProperty :
            throw new ArgumentException("ContentKey requires a DrawingContentControl."), key));
    public static readonly BindableProperty<DrawingElement, string?> AutomationNameKeyProperty = BindableProperty<DrawingElement, string?>.CreateAttached("AutomationNameKey", null,
        propertyChanged: static (target, _, key) => target.SetControlText(NamePropertyFor(target), key));
    public static readonly BindableProperty<DrawingElement, string?> PlaceholderKeyProperty = BindableProperty<DrawingElement, string?>.CreateAttached("PlaceholderKey", null,
        propertyChanged: static (target, _, key) => target.SetControlText(target switch
        { DrawingTextBox => DrawingTextBox.PlaceholderProperty, DrawingComboBox => DrawingComboBox.PlaceholderTextProperty,
          DrawingPickerBase => DrawingPickerBase.PlaceholderTextProperty, _ => throw new ArgumentException("This control has no placeholder property.") }, key));
    public static string? GetPlaceholderKey(DrawingElement target) => target.GetValue(PlaceholderKeyProperty);
    public static void SetPlaceholderKey(DrawingElement target, string? key) => target.SetValue(PlaceholderKeyProperty, key);
    private static BindableProperty NamePropertyFor(DrawingElement target) => target switch
    {
        DrawingDataGrid => DrawingDataGrid.AutomationNameProperty,
        DrawingListBoxItem => DrawingListBoxItem.AutomationNameProperty,
        DrawingListBox => DrawingListBox.AutomationNameProperty,
        DrawingMultiSelect => DrawingMultiSelect.AutomationNameProperty,
        DrawingSpin => DrawingSpin.AutomationNameProperty,
        DrawingAvatar => DrawingAvatar.AlternativeTextProperty,
        DrawingImageView => DrawingImageView.AlternativeTextProperty,
        DrawingNumericUpDown => DrawingNumericUpDown.AutomationNameProperty,
        DrawingRangeBase => DrawingRangeBase.AutomationNameProperty,
        DrawingColorGradientBar => DrawingColorGradientBar.AutomationNameProperty,
        DrawingColorSpectrum => DrawingColorSpectrum.AutomationNameProperty,
        DrawingTextBox => DrawingTextBox.AutomationNameProperty,
        DrawingButton => DrawingButton.AutomationNameProperty,
        DrawingExpander => DrawingExpander.AutomationNameProperty,
        DrawingScrollViewer => DrawingScrollViewer.AutomationNameProperty,
        DrawingTreeViewRow => DrawingTreeViewRow.AutomationNameProperty,
        DrawingTreeView => DrawingTreeView.AutomationNameProperty,
        DrawingTreeSelect => DrawingTreeSelect.AutomationNameProperty,
        _ => throw new ArgumentException("This control has no framework accessible-name property.", nameof(target)),
    };
    public static string? GetTextKey(DrawingElement target) => target.GetValue(TextKeyProperty);
    public static void SetTextKey(DrawingElement target, string? key) => target.SetValue(TextKeyProperty, key);
    public static string? GetContentKey(DrawingElement target) => target.GetValue(ContentKeyProperty);
    public static void SetContentKey(DrawingElement target, string? key) => target.SetValue(ContentKeyProperty, key);
    public static string? GetAutomationNameKey(DrawingElement target) => target.GetValue(AutomationNameKeyProperty);
    public static void SetAutomationNameKey(DrawingElement target, string? key) => target.SetValue(AutomationNameKeyProperty, key);
}
