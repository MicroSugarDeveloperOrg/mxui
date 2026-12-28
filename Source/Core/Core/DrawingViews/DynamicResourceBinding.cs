using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A local-value expression that re-resolves a resource when its scope or dictionaries change.</summary>
public sealed class DynamicResourceBinding : BindingBase
{
    private readonly object _key;
    private readonly object? _theme;
    private readonly List<DrawingResourceDictionary> _subscriptions = new();
    private BindableObject? _target;
    private IDrawingElement? _element;
    private BindableProperty? _property;
    private bool _disposed;
    private IDrawingElement? _scope;

    /// <summary>Resolve resources in a drawing scope for a nonvisual bindable target.</summary>
    public DynamicResourceBinding(IDrawingElement scope, object key, object? theme) : this(key, theme)
        => _scope = scope ?? throw new ArgumentNullException(nameof(scope));

    public DynamicResourceBinding(object key, object? theme = null)
    {
        _key = key ?? throw new ArgumentNullException(nameof(key));
        _theme = theme;
        Mode = BindingMode.OneWay;
    }

    public object Key => _key;
    public object? Theme => _theme;

    internal override void ValidateTarget(BindableObject target, BindableProperty targetProperty)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DynamicResourceBinding));
        if (target is not IDrawingElement && _scope is null)
            throw new ArgumentException("Dynamic resources require an IDrawingElement target.", nameof(target));
        targetProperty.ValidateOwner(target);
        if (_target is not null && (!ReferenceEquals(_target, target) || !ReferenceEquals(_property, targetProperty)))
            throw new InvalidOperationException("This dynamic resource is already attached to another target property.");
    }

    internal override void Attach(BindableObject target, BindableProperty targetProperty)
    {
        ValidateTarget(target, targetProperty);
        if (_target is not null) return;
        _target = target;
        _element = _scope ?? (IDrawingElement)target;
        _property = targetProperty;
        _element.AncestryChanged += AncestryChanged;
        _target.PropertyChanged += TargetPropertyChanged;
        if (!ReferenceEquals(_element, _target) && _element is System.ComponentModel.INotifyPropertyChanged scope)
            scope.PropertyChanged += TargetPropertyChanged;
        RebuildSubscriptions();
        UpdateValue();
    }

    private void AncestryChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        RebuildSubscriptions();
        UpdateValue();
    }

    private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    {
        if (_disposed || !e.MayChangeLookup || (e.Key is not null && !Equals(e.Key, _key))) return;
        if (e.Theme is not null && !Equals(e.Theme, "default") && !Equals(e.Theme, _theme ?? (_element as IThemeVariantProvider)?.ActualThemeVariant.Key)) return;
        UpdateValue();
    }

    private void TargetPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_theme is null && e.PropertyName == "ThemeVariant") UpdateValue();
    }

    private void RebuildSubscriptions()
        => DrawingResourceSubscriptions.Update(_element, _subscriptions, ResourceChanged);

    private void UpdateValue()
    {
        if (_disposed || _target is null || _element is null || _property is null) return;
        if (_element.TryFindResource(_key, _theme, out var value))
            _target.SetValueFromBinding(_property, value, this);
        else
            _target.ResetValueFromBinding(_property, this);
    }

    public override void Dispose()
    {
        if (_disposed) return;
        var target = _target;
        var property = _property;
        if (property is not null && target?.ReleaseBinding(property, this) == true) return;
        _disposed = true;
        if (_element is not null) _element.AncestryChanged -= AncestryChanged;
        if (_target is not null) _target.PropertyChanged -= TargetPropertyChanged;
        if (!ReferenceEquals(_element, _target) && _element is System.ComponentModel.INotifyPropertyChanged scope)
            scope.PropertyChanged -= TargetPropertyChanged;
        foreach (var dictionary in _subscriptions) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
        _subscriptions.Clear();
        _target = null;
        _scope = null;
        _element = null;
        _property = null;
    }
}
