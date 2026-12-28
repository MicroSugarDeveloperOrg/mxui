using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Markups;

/// <summary>Creates a fresh extension per property target (including shared styles and template clones).</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class MarkupValueFactory : IBindableValueFactory
{
    private readonly Func<IServiceProvider, IMarkupExtension> _create;
    private object? _root;
    public MarkupValueFactory(Func<IServiceProvider, IMarkupExtension> create)
        => _create = create ?? throw new ArgumentNullException(nameof(create));
    public object? Evaluate(BindableObject target, BindableProperty property)
    {
        var context = new MarkupContext(target, property, _root);
        return _create(context).ProvideValue(context);
    }
    public IMarkupExtension Create(IServiceProvider services) => _create(services);
    public MarkupValueFactory WithRoot(object root) => new(_create) { _root = root };
}

/// <summary>Runtime services only; no parser, assembly loading, or member reflection.</summary>
public sealed class MarkupContext : IServiceProvider, IProvideValueTarget, IRootObjectProvider, IResourceObservable
{
    private readonly IServiceProvider? _additional;
    public object TargetObject { get; }
    public object TargetProperty { get; }
    public object RootObject { get; }
    public MarkupContext(object target, object property, object? root = null, IServiceProvider? additional = null)
    {
        TargetObject = target ?? throw new ArgumentNullException(nameof(target));
        TargetProperty = property ?? throw new ArgumentNullException(nameof(property));
        RootObject = root ?? FindRoot(target);
        _additional = additional ?? RootObject as IServiceProvider;
    }
    private static IDrawingElement? DrawingScope(object target) => target as IDrawingElement ??
        (target as DrawingDataGridColumn)?.DataGrid;

    private IDrawingElement? TargetScope => DrawingScope(TargetObject) ??
        (TargetObject is BindableObject and not View ? RootObject as IDrawingElement : null);

    private static object FindRoot(object target)
    {
        var root = DrawingScope(target) ?? target;
        var seen = new HashSet<object>();
        while (seen.Add(root))
        {
            object? parent = root is IDrawingElement element ? element.LogicalParent ?? element.TemplatedParent :
                root is MxObject native ? native.Parent : null;
            if (parent is null) break;
            root = parent;
        }
        return root;
    }
    public object? GetService(Type serviceType)
        => serviceType == typeof(IProvideValueTarget) || serviceType == typeof(IRootObjectProvider) ||
           serviceType == typeof(IResourceResolver) || serviceType == typeof(IResourceObservable) ? this : _additional?.GetService(serviceType);
    public bool TryFindResource(object key, out object? value)
    {
        if (TargetScope is { } element && element.TryFindResource(key, out value)) return true;
        if (TargetObject is View view && view.TryFindResource(key, out value)) return true;
        if (_additional?.GetService(typeof(IResourceResolver)) is IResourceResolver resolver)
        {
            if (resolver.TryFindResource(key, out value)) return true;
        }
        if (MxuiApplication.SharedApplication is { } application && application.TryFindResource(key, out value)) return true;
        value = null; return false;
    }
    public IDisposable Subscribe(object key, Action<bool, object?> publish)
    {
        if (TargetScope is { } element) return ResourceWatch.Create(element, key, publish);
        if (_additional?.GetService(typeof(IResourceObservable)) is IResourceObservable observable)
            return observable.Subscribe(key, publish);
        throw new NotSupportedException("This target has no observable resource scope. Supply IResourceObservable for a native/custom host.");
    }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class MarkupRuntime
{
    /// <summary>Nested extension arguments are snapshots, not independent live property contributions.</summary>
    public static T Value<T>(IMarkupExtension extension, IServiceProvider services)
    {
        var value = extension.ProvideValue(services);
        if (value is IBindableValueSource or BindingBase)
            throw new InvalidOperationException("A nested constructor/property argument requires a value, not a live expression.");
        if (value is null && default(T) is null) return default!;
        return value is T typed ? typed : throw new ArgumentException($"Markup value does not match {typeof(T)}.");
    }
    public static T Resource<T>(IServiceProvider services, object key)
    {
        if (services.GetService(typeof(IResourceResolver)) is not IResourceResolver resolver ||
            !resolver.TryFindResource(key, out var value)) throw new KeyNotFoundException($"Markup resource '{key}' was not found.");
        if (value is null && default(T) is null) return default!;
        return value is T typed ? typed : throw new ArgumentException($"Markup resource '{key}' does not match {typeof(T)}.");
    }
    public static T ClrValue<T>(IMarkupExtension extension, object target, string property, object? root = null)
        => Value<T>(extension, new MarkupContext(target, property, root));
    public static T ClrFactoryValue<T>(MarkupValueFactory factory, object target, string property, object? root = null)
    {
        var context = new MarkupContext(target, property, root);
        return Value<T>(factory.Create(context), context);
    }
}
