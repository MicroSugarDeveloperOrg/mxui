using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Markups;

/// <summary>An optional-library resource extension. Prefixed usage does not replace built-in XAML resource syntax.</summary>
public class ResourceExtension : MarkupExtension
{
    public string Key { get; set; } = "";
    /// <summary>Optional typed resource key, such as a control Type. Key remains the string shorthand.</summary>
    public object? ResourceKey { get; set; }
    public bool IsDynamic { get; set; }
    public ResourceExtension() { }
    public ResourceExtension(string key) => Key = key;
    public override object? ProvideValue(IServiceProvider serviceProvider)
    {
        var key = ResourceKey ?? Key;
        if (key is null || key is string text && string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("A resource key is required.", nameof(Key));
        if (IsDynamic)
        {
            var observable = serviceProvider.GetService(typeof(IResourceObservable)) as IResourceObservable
                ?? throw new NotSupportedException("This host has no observable resource service.");
            return new Source(observable, key);
        }
        return MarkupRuntime.Resource<object?>(serviceProvider, key);
    }
    private sealed class Source(IResourceObservable observable, object key) : IBindableValueSource
    { public IDisposable Subscribe(Action<bool, object?> publish) => observable.Subscribe(key, publish); }
}

internal sealed class ResourceWatch : IDisposable
{
    private readonly IDrawingElement _element;
    private readonly object _key;
    private readonly Action<bool, object?> _publish;
    private readonly List<DrawingResourceDictionary> _dictionaries = new();
    private bool _disposed;
    private ResourceWatch(IDrawingElement element, object key, Action<bool, object?> publish)
    { _element = element; _key = key; _publish = publish; }
    internal static ResourceWatch Create(IDrawingElement element, object key, Action<bool, object?> publish)
    {
        if (element.IsDisposed) throw new ObjectDisposedException(nameof(element));
        var watch = new ResourceWatch(element, key, publish);
        try
        {
            element.AncestryChanged += watch.AncestryChanged;
            element.Disposed += watch.Disposed;
            if (element is INotifyPropertyChanged notify) notify.PropertyChanged += watch.PropertyChanged;
            watch.Rewire(); watch.Update(); return watch;
        }
        catch { watch.Dispose(); throw; }
    }
    private void Rewire()
    {
        foreach (var dictionary in _dictionaries) dictionary.Changed -= ResourceChanged;
        _dictionaries.Clear();
        var seen = new HashSet<IDrawingElement>();
        for (var current = _element; current is not null && seen.Add(current); current = current.LogicalParent ?? current.TemplatedParent)
        {
            if (_dictionaries.Contains(current.Resources)) continue;
            _dictionaries.Add(current.Resources); current.Resources.Changed += ResourceChanged;
        }
    }
    private void Update()
    {
        if (_disposed) return;
        var found = _element.TryFindResource(_key, out var value); _publish(found, value);
    }
    private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    { if (e.Key is null || Equals(e.Key, _key)) Update(); }
    private void PropertyChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == "ThemeVariant") Update(); }
    private void AncestryChanged(object? sender, EventArgs e)
    { if (_disposed) return; Rewire(); Update(); }
    private void Disposed(object? sender, EventArgs e) => Dispose();
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _element.AncestryChanged -= AncestryChanged; _element.Disposed -= Disposed;
        if (_element is INotifyPropertyChanged notify) notify.PropertyChanged -= PropertyChanged;
        foreach (var dictionary in _dictionaries) dictionary.Changed -= ResourceChanged;
        _dictionaries.Clear();
    }
}
