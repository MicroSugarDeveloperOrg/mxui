using System.Runtime.CompilerServices;
using System.Collections.Concurrent;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement : IDrawingDataTemplateHost, IDrawingOptionalResourceHost
{
    private static readonly ConcurrentDictionary<Type, bool> DefaultResourcesTypes = new();
    private DrawingDataTemplateCollection? _dataTemplates;
    // Most text, border and layout nodes never declare or observe implicit data
    // templates. The first consumer/observer still receives a stable collection,
    // so adding declarations after presentation keeps its existing notification path.
    public DrawingDataTemplateCollection DataTemplates => _dataTemplates ??= new();
    private DrawingStyles? _elementStyles;
    internal DrawingStyles? ExistingStyles => _elementStyles;
    internal event EventHandler? StyleCollectionCreated;
    private IDisposable? _elementStyleLease;
    /// <summary>Local drawing styles. Native View does not participate in the appearance system.</summary>
    public DrawingStyles Styles
    {
        get
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (_elementStyles is null)
            {
                _elementStyles = new DrawingStyles();
                _elementStyleLease = _elementStyles.Attach(this);
                StyleCollectionCreated?.Invoke(this, EventArgs.Empty);
            }
            return _elementStyles;
        }
    }
    private DrawingResourceDictionary? _resources;
    internal DrawingResourceDictionary? ExistingResources => _resources;
    DrawingResourceDictionary? IDrawingOptionalResourceHost.ExistingResources => _resources;
    bool IDrawingOptionalResourceHost.UsesDefaultResources => IsDefaultResourcesHost(GetType());
    private static bool IsDefaultResourcesHost(Type type)
    {
        if (type.Assembly == typeof(DrawingElement).Assembly) return true;
        return DefaultResourcesTypes.GetOrAdd(type,
            static candidate => UsesDefaultResourceMember(candidate, "get_" + nameof(IDrawingElement.Resources)));
    }

    internal static bool UsesDefaultResourceMember(Type type, string memberName)
    {
        try
        {
            var map = type.GetInterfaceMap(typeof(IDrawingElement));
            for (var i = 0; i < map.InterfaceMethods.Length; i++)
                if (map.InterfaceMethods[i].Name == memberName &&
                    map.TargetMethods[i].DeclaringType != typeof(DrawingElement))
                    return false;
            return true;
        }
        catch (NotSupportedException)
        {
            // NativeAOT can omit interface maps. Let interface dispatch honor custom resource hosts.
            return false;
        }
    }

    public DrawingResourceDictionary Resources => _resources ??= CreateResources();
    private DrawingResourceDictionary CreateResources()
    {
        var resources = new DrawingResourceDictionary();
        _resources = resources;
        var announced = false;
        resources.Changed += (_, _) =>
        {
            // Style and theme sessions here and below observe only dictionaries that
            // existed when they subscribed. On the first change, rewire them as an
            // ancestry change: they observe this dictionary and reread its values.
            if (!announced && !IsDisposed) { announced = true; OnAncestryChanged(); }
            RaiseResourcesChanged();
        };
        return resources;
    }

    public bool TryFindResource(object key, out object? value)
        => DrawingTree.TryFindResource(this, key, theme: null, out value);

    public bool TryFindResource(object key, object? theme, out object? value)
        => DrawingTree.TryFindResource(this, key, theme, out value);

    // Unresolved resources are rare. Keep their bookkeeping off ordinary nodes.
    private static readonly ConditionalWeakTable<DrawingElement, Dictionary<BindableProperty, PendingStaticResource>> PendingResources = new();

    public void SetStaticResource(BindableProperty property, object key, object? theme = null)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        var found = TryFindResource(key, theme, out var value);
        if (!found && (LogicalRoot is not null || VisualRoot is not null))
            throw MissingResource(key);

        if (PendingResources.TryGetValue(this, out var entries) && entries.TryGetValue(property, out var previous))
            previous.Detach();
        if (found) SetValue(property, value);
        else
        {
            var pending = new PendingStaticResource(this, property, key, theme);
            PendingResources.GetOrCreateValue(this).Add(property, pending);
            pending.Attach();
        }
    }

    private static KeyNotFoundException MissingResource(object key) =>
        new($"Resource '{key}' was not found in the current drawing scope.");

    // Use the same scope notifications as a resource binding, but retire the
    // observer before publishing the first match as an ordinary local value.
    private sealed class PendingStaticResource(DrawingElement owner, BindableProperty property, object key, object? theme)
    {
        private readonly List<DrawingResourceDictionary> _scopes = new();
        private bool _detached;

        internal void Attach()
        {
            owner.AncestryChanged += ScopeChanged;
            owner.LogicalRootChanged += ScopeChanged;
            owner.VisualRootChanged += ScopeChanged;
            owner.ActualThemeVariantChanged += ScopeChanged;
            owner.GeneratedElementsDisposing += Disposing;
            owner.PropertyChanged += ValueChanged;
            DrawingResourceSubscriptions.Update(owner, _scopes, ResourceChanged);
        }

        private void ValueChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == property.Name && owner.GetValueSource(property) == ValueSource.Local)
                Detach();
        }

        private void Disposing(object? sender, EventArgs args) => Detach();

        internal void Detach()
        {
            if (_detached) return;
            _detached = true;
            owner.AncestryChanged -= ScopeChanged;
            owner.LogicalRootChanged -= ScopeChanged;
            owner.VisualRootChanged -= ScopeChanged;
            owner.ActualThemeVariantChanged -= ScopeChanged;
            owner.GeneratedElementsDisposing -= Disposing;
            owner.PropertyChanged -= ValueChanged;
            foreach (var scope in _scopes) DrawingResourceSubscriptions.Remove(scope, ResourceChanged);
            if (PendingResources.TryGetValue(owner, out var entries))
            {
                entries.Remove(property);
                if (entries.Count == 0) PendingResources.Remove(owner);
            }
        }

        private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs args)
        {
            if (args.MayChangeLookup && (args.Key is null || Equals(args.Key, key))) Resolve();
        }

        private void ScopeChanged(object? sender, EventArgs args)
        {
            if (_detached) return;
            DrawingResourceSubscriptions.Update(owner, _scopes, ResourceChanged);
            Resolve();
        }

        private void Resolve()
        {
            if (_detached || owner.IsDisposed) return;
            if (owner.TryFindResource(key, theme, out var value))
            {
                Detach();
                owner.SetValue(property, value);
            }
            else if (owner.LogicalRoot is not null || owner.VisualRoot is not null)
            {
                Detach();
                DrawingTree.ReportMissingStaticResource(MissingResource(key));
            }
        }
    }

    public DynamicResourceBinding SetDynamicResource(BindableProperty property, object key, object? theme = null)
    {
        var expression = new DynamicResourceBinding(key, theme);
        SetBinding(property, expression);
        return expression;
    }

    public DrawingSourceBinding SetSourceBinding(BindableProperty property,
        DrawingSourceReference source, Func<IDrawingElement, object?> read, string? sourcePropertyName = null,
        DrawingBindingValueOptions? options = null, Action<IDrawingElement, object?>? write = null)
    {
        var expression = new DrawingSourceBinding(source, read, sourcePropertyName, options, write);
        SetBinding(property, expression);
        return expression;
    }

    public DrawingSourceBinding SetSourceBinding(BindableProperty property,
        DrawingSourceReference source, DrawingBindingValueOptions? options,
        DrawingBindingPathSegment firstSegment, params DrawingBindingPathSegment[] additionalSegments)
    {
        var expression = new DrawingSourceBinding(source, options, firstSegment, additionalSegments);
        SetBinding(property, expression);
        return expression;
    }

    public DrawingDataContextBinding SetDataContextBinding(BindableProperty property,
        Type sourceType, Func<object, object?> read, string sourcePropertyName)
    {
        var expression = new DrawingDataContextBinding(sourceType, read, sourcePropertyName);
        SetBinding(property, expression);
        return expression;
    }

    public DrawingDataContextBinding SetDataContextBinding(BindableProperty property,
        params DrawingBindingPathSegment[] segments)
    {
        var expression = new DrawingDataContextBinding(segments);
        SetBinding(property, expression);
        return expression;
    }

    /// <summary>Standard BindingPriority: a one-way data-context binding contributing at <paramref name="priority"/> (Style,
    /// StyleTrigger or Template) instead of the local value, so local values and higher priorities win. It lives with this
    /// element (source notifications are weak) and is withdrawn when the returned lease is disposed.</summary>
    public IDisposable SetDataContextBinding(BindableProperty property, BindableValuePriority priority,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        if (options is { Mode: not (BindingMode.OneWay or BindingMode.OneTime) })
            throw new ArgumentException("A binding at a non-local priority is one-way.", nameof(options));
        return BindableValueSubscription.Attach(this, property, DrawingStyleBinding.DataContext(options, segments), priority);
    }

    public DrawingDataContextBinding SetDataContextBinding(BindableProperty property,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        var expression = new DrawingDataContextBinding(options, segments);
        SetBinding(property, expression);
        return expression;
    }

    public DrawingDataContextBinding SetResourceSourceBinding(BindableProperty property,
        DrawingBindingResourceSource source, DrawingBindingValueOptions? options,
        params DrawingBindingPathSegment[] segments)
    {
        var expression = new DrawingDataContextBinding(source, options, segments);
        SetBinding(property, expression);
        return expression;
    }
}
