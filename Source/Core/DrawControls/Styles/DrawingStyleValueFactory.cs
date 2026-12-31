using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Per-target factory for statically generated style expressions with scoped resources.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingStyleValueFactory : IBindableValueFactory
{
    private readonly Func<DrawingElement, BindableProperty, object?> _evaluate;
    public DrawingStyleValueFactory(Func<DrawingElement, BindableProperty, object?> evaluate)
        => _evaluate = evaluate ?? throw new ArgumentNullException(nameof(evaluate));
    public object? Evaluate(BindableObject target, BindableProperty property)
    {
        var element = target as DrawingElement ?? (target as DrawingDataGridColumn)?.DataGrid as DrawingElement
            ?? throw new ArgumentException("Drawing style values require a DrawingElement.", nameof(target));
        var result = _evaluate(element, property);
        return result is DrawingMultiBinding recipe ? DrawingStyleBinding.Multi(recipe).Evaluate(target, property) : result;
    }
    /// <summary>Standard Template: content built afresh for every target from a compiled tree factory; the tree inherits the
    /// target's DataContext instead of the template item.</summary>
    public static DrawingStyleValueFactory Template(Func<DrawingElement, DrawingDataTemplate> template)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        return new((target, _) =>
        {
            var content = template(target).Create(null, target);
            (content as DrawingElement)?.ClearValue(DrawingElement.DataContextProperty);
            return content;
        });
    }
    public static DrawingStyleValueFactory StaticResource(object key) => new((target, _) =>
        target.TryFindResource(key, out var value) ? value :
            throw new KeyNotFoundException($"StaticResource '{key}' was not found."));

    /// <summary>Observes a resource in the target's drawing scope without taking
    /// ownership of its value. Each evaluation owns only its subscription.</summary>
    public static DrawingStyleValueFactory DynamicResource(object key)
    {
        DrawingBindingResource.RequireKey(key);
        return new((target, _) => new ResourceSource(target, key));
    }

    private sealed class ResourceSource(DrawingElement target, object key) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            if (publish is null) throw new ArgumentNullException(nameof(publish));
            if (target.IsDisposed) throw new ObjectDisposedException(nameof(target));
            var lease = new ResourceLease(target, key, publish);
            try { lease.Start(); return lease; } catch { lease.Dispose(); throw; }
        }
    }
    private sealed class ResourceLease(DrawingElement target, object key, Action<bool, object?> publish) : IDisposable
    {
        private readonly List<DrawingResourceDictionary> _subscriptions = new();
        private bool _disposed;
        internal void Start()
        {
            target.AncestryChanged += AncestryChanged;
            target.PropertyChanged += PropertyChanged;
            target.Disposed += Disposed;
            Rewire(); Update();
        }
        private void Rewire() => DrawingResourceSubscriptions.Update(target, _subscriptions, ResourceChanged);
        private void AncestryChanged(object? sender, EventArgs args)
        { if (_disposed) return; Rewire(); Update(); }
        private void PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        { if (!_disposed && args.PropertyName == "ThemeVariant") Update(); }
        private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs args)
        {
            if (_disposed || !args.MayChangeLookup || args.Key is not null && !Equals(args.Key, key)) return;
            if (args.Theme is not null && !Equals(args.Theme, "default") && !Equals(args.Theme, target.ActualThemeVariant.Key)) return;
            Update();
        }
        private void Update()
        { if (!_disposed) { var found = target.TryFindResource(key, out var value); publish(found, value); } }
        private void Disposed(object? sender, EventArgs args) => Dispose();
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            target.AncestryChanged -= AncestryChanged;
            target.PropertyChanged -= PropertyChanged;
            target.Disposed -= Disposed;
            foreach (var dictionary in _subscriptions) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
            _subscriptions.Clear();
        }
    }
}
