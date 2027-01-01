using MicroSugar.Mxui.Data;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Owns Template-priority contributions, factory-tree nodes, and explicitly registered generated objects.</summary>
public sealed class DrawingTemplateContext : IDisposable
{
    private readonly List<IDisposable> _contributions = new();
    private readonly List<(string Name, object Element)> _names = new();
    // Single-presenter cell chrome owns no extra tree/resource objects. Allocate
    // these registries only when a richer template actually needs them.
    private List<(IDrawingElement Element, object Key, object? Value)>? _resources;
    private List<IDrawingElement>? _ownedElements;
    private List<IDrawingElement>? _generatedTree;
    private HashSet<IDrawingElement>? _generatedTreeSet;
    private DrawingContentPresenter? _presenter;
    private bool _activated;
    internal bool IsActivated => _activated;
    internal bool MeasuresProjectedText(BindableProperty source)
    {
        if (_presenter is { IsDisposed: false, MeasuresPresentedContent: true, Owner: { } contentOwner } presenter &&
            ReferenceEquals(contentOwner, Owner) && ReferenceEquals(presenter.VisualRoot, Owner.VisualRoot) &&
            contentOwner.IsProjectedContentMeasureSource(source))
            return true;
        if (_plainBindingGroups?.TryGetValue(source.Name, out var group) == true)
            return group.Measures(source);
        return false;
    }
    private bool _disposed;
    private static readonly DrawingBindingValueOptions PlainOneWay = new(false, null, false, null);
    private List<TemplateBinding>? _plainBindings;
    private TemplateBinding[]? _plainBindingSnapshot;
    private Dictionary<string, PlainBindingGroup>? _plainBindingGroups;
    // Most template properties feed one target. Keep that binding directly;
    // only fan-out requires a collection and a re-entrant dispatch snapshot.
    private sealed class PlainBindingGroup(TemplateBinding first)
    {
        private List<TemplateBinding>? _many;
        private TemplateBinding[]? _snapshot;

        internal void Add(TemplateBinding binding)
        {
            (_many ??= new() { first }).Add(binding);
            _snapshot = null;
        }

        internal bool RemoveAndIsEmpty(TemplateBinding binding)
        {
            if (_many is null) return ReferenceEquals(first, binding);
            _many.Remove(binding);
            _snapshot = null;
            first = _many[0];
            if (_many.Count == 1) _many = null;
            return false;
        }

        internal bool Measures(BindableProperty source)
        {
            if (_many is null) return first.Measures(source);
            foreach (var binding in _many)
                if (binding.Measures(source)) return true;
            return false;
        }

        internal void Publish()
        {
            if (_many is null) { first.UpdatePlainValue(); return; }
            foreach (var binding in _snapshot ??= _many.ToArray()) binding.UpdatePlainValue();
        }
    }

    public DrawingTemplatedControl Owner { get; }
    public IDrawingElement Root { get; }
    public DrawingNameScope NameScope { get; }

    /// <summary>Transfer a cleanup lease to this instance, including during template initialization.
    /// Leases are disposed once in reverse registration order. Rejected registration does not transfer ownership.</summary>
    public void RegisterCleanup(IDisposable cleanup)
    {
        if (cleanup is null) throw new ArgumentNullException(nameof(cleanup));
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingTemplateContext));
        foreach (var contribution in _contributions)
            if (ReferenceEquals(contribution, cleanup))
                throw new InvalidOperationException("This lease is already registered with this template instance.");
        _contributions.Add(cleanup);
    }

    internal DrawingTemplateContext(DrawingTemplatedControl owner, IDrawingElement root)
    {
        Owner = owner; Root = root;
        // A statically compiled DataTemplate may already own a private name scope.
        // Wrapping it in an item container's control template must not hide those names.
        NameScope = DrawingTree.GetNameScope(root) ?? new DrawingNameScope();
        DrawingTree.SetTemplateOwner(root, owner);
        if (root is DrawingContentPresenter rootPresenter) rootPresenter.IsPresentationDeferred = true;
        DrawingTree.SetNameScope(root, NameScope);
        RecordGeneratedTree();
    }

    private void RecordGeneratedTree()
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Template.Context.Capture", nameof(DrawingTemplateContext));
        // Common cell/chrome templates are a single empty presenter. The root is
        // already owned; no traversal stack or identity set is needed for it.
        if (Root.LogicalChildren.Count == 0 &&
            (Root is not IDrawingContainer container || container.Children.Count == 0)) return;
        foreach (var element in DrawingTemplatedControl.EnumerateGeneratedTree(Root))
            if (!ReferenceEquals(element, Root) && DrawingTree.GetTemplateOwner(element) is null &&
                (_generatedTreeSet ??= new(DrawingElementIdentityComparer.Instance)).Add(element))
            {
                DrawingTree.SetTemplateOwner(element, Owner);
                if (element is DrawingContentPresenter presenter) presenter.IsPresentationDeferred = true;
                (_generatedTree ??= new()).Add(element);
            }
    }

    /// <summary>Register a generated part in this template instance only.</summary>
    public void RegisterName(string name, IDrawingElement element)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A nonempty name is required.", nameof(name));
        if (!OwnsElement(element)) ValidateTarget(element);
        else if (_disposed || element.IsDisposed || !ReferenceEquals(DrawingTree.GetTemplateOwner(element), Owner))
            throw new InvalidOperationException("A named generated object must belong to the live template context.");
        if (element is DrawingElement drawing) drawing.Name = name;
        try { NameScope.Register(name, element); }
        catch
        {
            if (ReferenceEquals(NameScope.Find(name), element)) _names.Add((name, element));
            throw;
        }
        _names.Add((name, element));
    }
    public void RegisterName(string name,object value)
    {
        if(value is IDrawingElement element){RegisterName(name,element);return;}
        if(_disposed)throw new ObjectDisposedException(nameof(DrawingTemplateContext));
        try{NameScope.RegisterObject(name,value);}catch{if(ReferenceEquals(NameScope.FindObject(name),value))_names.Add((name,value));throw;}
        _names.Add((name,value));
    }
    private bool OwnsElement(IDrawingElement element)
    {
        if (_ownedElements is not null)
            foreach (var owned in _ownedElements)
                if (ReferenceEquals(owned, element)) return true;
        return false;
    }

    /// <summary>Bind one generated presenter to the owner's borrowed content after the old template is removed.</summary>
    public void PresentContent(DrawingContentPresenter presenter)
    {
        if (Owner is not DrawingContentControl)
            throw new InvalidOperationException("Content presentation requires a DrawingContentControl.");
        ValidateTarget(presenter);
        if (_presenter is not null)
            throw new InvalidOperationException("A template can register only one content presenter.");
        if (_activated) throw new InvalidOperationException("Content presentation must be registered during template initialization.");
        _presenter = presenter;
    }

    internal void Activate()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingTemplateContext));
        if (_activated) return;
        // PART_ContentPresenter is a polymorphic template contract, not a compiler
        // whitelist of concrete presenter types. Third-party/optimized subclasses
        // must also receive the owner's content and editing visuals.
        if (_presenter is null && Owner is DrawingContentControl &&
            NameScope.Find<DrawingContentPresenter>("PART_ContentPresenter") is { } named &&
            ReferenceEquals(DrawingTree.GetTemplateOwner(named), Owner) &&
            named.GetValueSource(DrawingContentPresenter.ContentProperty) == ValueSource.Default)
            _presenter = named;
        if (_presenter is null && Owner is DrawingButton)
        {
            var parts = DrawingTemplatedControl.EnumerateGeneratedTree(Root).OfType<DrawingButtonPresenter>()
                .Where(part => ReferenceEquals(DrawingTree.GetTemplateOwner(part), Owner) &&
                    part.GetValueSource(DrawingContentPresenter.ContentProperty) == ValueSource.Default).ToArray();
            if (parts.Length > 1) throw new InvalidOperationException("A button template supports one active content presenter.");
            _presenter = parts.SingleOrDefault();
        }
        // These ownership sets are disjoint by construction. No LINQ/hash-set
        // pipeline is needed for the common single-presenter cell template.
        List<DrawingContentPresenter>? additionalPresenters = null;
        var rootPresenter = Root as DrawingContentPresenter;
        if (_generatedTree is not null)
            foreach (var element in _generatedTree)
                if (element is DrawingContentPresenter presenter) (additionalPresenters ??= new()).Add(presenter);
        if (_ownedElements is not null)
            foreach (var element in _ownedElements)
                if (element is DrawingContentPresenter presenter) (additionalPresenters ??= new()).Add(presenter);
        var presenters = additionalPresenters?.ToArray() ?? Array.Empty<DrawingContentPresenter>();
        if (rootPresenter is not null) rootPresenter.IsPresentationDeferred = false;
        foreach (var presenter in presenters)
            presenter.IsPresentationDeferred = false;
        if (_presenter is not null) ((DrawingContentControl)Owner).AttachPresenter(_presenter);
        if (rootPresenter is not null && !ReferenceEquals(rootPresenter, _presenter)) rootPresenter.RefreshContent();
        foreach (var presenter in presenters)
            if (!ReferenceEquals(presenter, _presenter)) presenter.RefreshContent();
        _activated = true;
    }

    /// <summary>Set a generated node at Template priority; local values remain stronger.</summary>
    public void Set(DrawingElement target, BindableProperty property, object? value)
    {
        ValidateTarget(target);
        DrawingStyleSetter.Validate(property, value);
        var lease = new Contribution(target, property);
        _contributions.Add(lease);
        target.SetValueFromProvider(property, value, BindableValuePriority.Template, lease);
    }

    /// <summary>Own a scalar resource in this template instance's generated tree.</summary>
    public void AddResource(IDrawingElement target, object key, object? value)
    {
        ValidateTarget(target);
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (target.Resources.ContainsKey(key))
            throw new ArgumentException("The template resource key already exists on this element.", nameof(key));
        (_resources ??= new()).Add((target, key, value));
        try { target.Resources.Add(key, value); }
        catch
        {
            if (!target.Resources.ContainsKey(key)) _resources.RemoveAt(_resources.Count - 1);
            throw;
        }
    }

    /// <summary>Own a fresh detached object in this template instance. Register it before attaching it to the tree.</summary>
    public void OwnGeneratedElement(IDrawingElement element)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingTemplateContext));
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed || element is IDrawingRoot || element.VisualParent is not null ||
            element.LogicalParent is not null || element.TemplatedParent is not null ||
            ReferenceEquals(element, Root) || _generatedTreeSet?.Contains(element) == true || OwnsElement(element))
            throw new InvalidOperationException("A generated template object must be fresh and detached.");
        (_ownedElements ??= new()).Add(element);
        DrawingTree.SetTemplateOwner(element, Owner);
        if (element is DrawingContentPresenter presenter) presenter.IsPresentationDeferred = true;
    }

    /// <summary>Add a generated object resource and take responsibility for its lifetime.</summary>
    public void AddOwnedResource(IDrawingElement target, object key, IDrawingElement resource)
    {
        ValidateTarget(target);
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (target.Resources.ContainsKey(key))
            throw new ArgumentException("The template resource key already exists on this element.", nameof(key));
        OwnGeneratedElement(resource);
        AddResource(target, key, resource);
    }

    /// <summary>Resolve a generated-tree resource and contribute it at Template priority.</summary>
    public void SetResource(DrawingElement target, BindableProperty property, object key)
    {
        ValidateTarget(target);
        if (key is null) throw new ArgumentNullException(nameof(key));
        for (IDrawingElement? current = target; current is not null; current = current.LogicalParent ?? current.TemplatedParent)
        {
            if (DrawingResourceSubscriptions.GetExistingResources(current) is { } dictionary &&
                dictionary.TryFindResource(key, target.ActualThemeVariant.Key, out var value)) { Set(target, property, value); return; }
            if (ReferenceEquals(current, Root)) break;
        }
        if (Owner.TryFindResource(key, out var inherited)) { Set(target, property, inherited); return; }
        throw new KeyNotFoundException($"Template resource '{key}' was not found.");
    }

    /// <summary>Track a resource at Template priority as the generated tree or dictionaries change.</summary>
    public void BindResource(DrawingElement target, BindableProperty property, object key)
    {
        ValidateTarget(target);
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (!property.IsValidOwner(target.GetType()) || property.IsReadOnly)
            throw new ArgumentException("The target property cannot receive a template resource.", nameof(property));
        _contributions.Add(new DynamicResourceContribution(target, property, key));
    }

    /// <summary>Bind a generated node's DataContext path at Template priority.</summary>
    public void BindDataContext(DrawingElement target, BindableProperty property,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        ValidateTarget(target);
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (!property.IsValidOwner(target.GetType()) || property.IsReadOnly)
            throw new ArgumentException("The target property cannot receive a template binding.", nameof(property));
        ValidateBindingStringFormat(property, options);
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
            (segments.Length == 0 || segments[^1].Write is null))
            throw new ArgumentException("Source-writing template binding needs a writable path.", nameof(segments));
        _contributions.Add(new DataContextContribution(target, property, options, segments));
    }

    /// <summary>Bind a borrowed resource object at Template priority.</summary>
    public void BindResourceSource(DrawingElement target, BindableProperty property,
        DrawingBindingResourceSource source, DrawingBindingValueOptions? options,
        params DrawingBindingPathSegment[] segments)
    {
        ValidateTarget(target);
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (segments is null || segments.Length == 0 || segments.Any(segment => segment is null))
            throw new ArgumentException("A nonempty binding path is required.", nameof(segments));
        if (!segments[0].SourceType.IsAssignableFrom(source.ExpectedType))
            throw new ArgumentException("The source resource type must match the binding path.", nameof(source));
        if (!property.IsValidOwner(target.GetType()) || property.IsReadOnly)
            throw new ArgumentException("The target property cannot receive a template binding.", nameof(property));
        ValidateBindingStringFormat(property, options);
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource && segments[^1].Write is null)
            throw new ArgumentException("Source-writing template binding needs a writable path.", nameof(segments));
        _contributions.Add(new DataContextContribution(target, property, options, segments, source));
    }

    /// <summary>Bind a generated node's named or relative source at Template priority.</summary>
    public void BindSource(DrawingElement target, BindableProperty property,
        DrawingSourceReference source, Func<IDrawingElement, object?> read,
        string? sourcePropertyName = null, DrawingBindingValueOptions? options = null,
        Action<IDrawingElement, object?>? write = null)
    {
        ValidateTarget(target);
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (!property.IsValidOwner(target.GetType()) || property.IsReadOnly)
            throw new ArgumentException("The target property cannot receive a template binding.", nameof(property));
        ValidateBindingStringFormat(property, options);
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource && write is null)
            throw new ArgumentException("Source-writing template binding needs a writable source property.", nameof(write));
        _contributions.Add(new SourceContribution(target, property, source, read, sourcePropertyName, options, write));
    }

    /// <summary>Bind a typed path from a named or relative source at Template priority.</summary>
    public void BindSource(DrawingElement target, BindableProperty property,
        DrawingSourceReference source, DrawingBindingValueOptions? options,
        DrawingBindingPathSegment firstSegment, params DrawingBindingPathSegment[] additionalSegments)
    {
        ValidateTarget(target);
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (!property.IsValidOwner(target.GetType()) || property.IsReadOnly)
            throw new ArgumentException("The target property cannot receive a template binding.", nameof(property));
        ValidateBindingStringFormat(property, options);
        if (firstSegment is null) throw new ArgumentNullException(nameof(firstSegment));
        if (additionalSegments is null || additionalSegments.Any(segment => segment is null))
            throw new ArgumentException("Binding path segments cannot be null.", nameof(additionalSegments));
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
            (additionalSegments.Length > 0 ? additionalSegments[^1] : firstSegment).Write is null)
            throw new ArgumentException("Source-writing template binding needs a writable path.", nameof(additionalSegments));
        _contributions.Add(new SourceContribution(target, property, source, options,
            [firstSegment, .. additionalSegments]));
    }

    private static void ValidateBindingStringFormat(BindableProperty property, DrawingBindingValueOptions? options)
    {
        if (options?.StringFormat is not null && property.PropertyType != typeof(string) && property.PropertyType != typeof(object))
            throw new ArgumentException("Binding StringFormat requires a String or Object target property.", nameof(property));
    }

    /// <summary>Own a per-instance static or live factory contribution at Template priority.</summary>
    public void SetFactory(DrawingElement target, BindableProperty property, IBindableValueFactory factory)
    {
        ValidateTarget(target);
        _contributions.Add(BindableValueSubscription.Attach(target, property, factory, BindableValuePriority.Template));
    }

    /// <summary>Copy an effective control property to a generated node while this template is active.</summary>
    public void Bind(DrawingElement target, BindableProperty targetProperty, BindableProperty sourceProperty,
        BindingMode mode = BindingMode.OneWay)
        => Bind(target, targetProperty, sourceProperty, mode == BindingMode.OneWay ? PlainOneWay :
            new DrawingBindingValueOptions(false, null, false, null, mode: mode));

    /// <summary>Bind an owner property through statically generated converter delegates at Template priority.</summary>
    public void Bind(DrawingElement target, BindableProperty targetProperty, BindableProperty sourceProperty,
        DrawingBindingValueOptions options)
    {
        ValidateTarget(target);
        if (targetProperty is null) throw new ArgumentNullException(nameof(targetProperty));
        if (sourceProperty is null) throw new ArgumentNullException(nameof(sourceProperty));
        if (options is null) throw new ArgumentNullException(nameof(options));
        ValidateBindingStringFormat(targetProperty, options);
        var mode = options.Mode;
        if (mode is not (BindingMode.OneWay or BindingMode.TwoWay) || mode == BindingMode.TwoWay && sourceProperty.IsReadOnly)
            throw new ArgumentException("TemplateBinding supports OneWay or TwoWay to a writable source.", nameof(mode));
        if (!sourceProperty.IsValidOwner(Owner.GetType()))
            throw new ArgumentException("The source property does not belong to the templated control.", nameof(sourceProperty));
        if (!targetProperty.IsValidOwner(target.GetType()) || targetProperty.IsReadOnly ||
            options.Converter is null && options.StringFormat is null && !targetProperty.PropertyType.IsAssignableFrom(sourceProperty.PropertyType))
            throw new ArgumentException("The target property cannot receive the source value.", nameof(targetProperty));
        // Register before publishing: a target callback may dispose this context
        // synchronously during the first copy, and must stop the new observation.
        var binding = new TemplateBinding(this, sourceProperty, target, targetProperty, options);
        _contributions.Add(binding);
        binding.Initialize();
    }

    private void ObservePlainBinding(TemplateBinding binding)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingTemplateContext));
        var bindings = _plainBindings ??= new();
        bindings.Add(binding); _plainBindingSnapshot = null;
        var groups = _plainBindingGroups ??= new(StringComparer.Ordinal);
        if (groups.TryGetValue(binding.SourceName, out var group)) group.Add(binding);
        else groups.Add(binding.SourceName, new(binding));
        if (bindings.Count == 1) Owner.PropertyChanged += PlainSourceChanged;
    }

    private void StopPlainBinding(TemplateBinding binding)
    {
        if (_plainBindings is not { } bindings || !bindings.Remove(binding)) return;
        _plainBindingSnapshot = null;
        if (_plainBindingGroups!.TryGetValue(binding.SourceName, out var group) && group.RemoveAndIsEmpty(binding))
            _plainBindingGroups.Remove(binding.SourceName);
        if (bindings.Count == 0) Owner.PropertyChanged -= PlainSourceChanged;
    }

    private void PlainSourceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_disposed || Owner.IsDisposed || _plainBindings is null) return;
        // Keep one invocation snapshot: a target callback can replace/dispose the
        // template or add another contribution. New bindings run on the next event.
        if (string.IsNullOrEmpty(args.PropertyName))
        {
            foreach (var binding in _plainBindingSnapshot ??= _plainBindings.ToArray()) binding.UpdatePlainValue();
        }
        else if (_plainBindingGroups!.TryGetValue(args.PropertyName, out var group)) group.Publish();
    }

    private void ValidateTarget(IDrawingElement target)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingTemplateContext));
        if (target is null) throw new ArgumentNullException(nameof(target));
        // Statically generated CLR slots initialize their fresh, explicitly
        // owned parts before attaching them to the visual tree. Their bindings
        // have the same template lifetime; borrowed detached objects stay invalid.
        if (OwnsElement(target)) return;
        for (IDrawingElement? current = target; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, Root)) return;
        throw new ArgumentException("A template contribution must target its generated visual tree or an explicitly owned object.", nameof(target));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var batch = new DrawingNotificationBatch();
        // Withdrawing template values must not construct replacement content in
        // presenters whose generated trees are about to be destroyed.
        if (Root is DrawingContentPresenter rootPresenter) rootPresenter.IsPresentationDeferred = true;
        if (_generatedTree is not null)
            foreach (var element in _generatedTree)
                if (element is DrawingContentPresenter presenter) presenter.IsPresentationDeferred = true;
        if (_ownedElements is not null)
            foreach (var element in _ownedElements)
                if (element is DrawingContentPresenter presenter) presenter.IsPresentationDeferred = true;
        // Retire observation before changing ancestry/content or withdrawing any
        // values. Other bindings in this same dead instance must not re-resolve
        // resources, run converters or write back during another lease's cleanup.
        // Keep value withdrawal and user cleanup in their original reverse order;
        // borrowed targets and live-owner template replacement still restore values.
        for (var index = _contributions.Count - 1; index >= 0; index--)
            if (_contributions[index] is IObservedContribution observed)
                batch.Run(observed, static contribution => contribution.StopObserving());
        DrawingTree.SetTemplateOwner(Root, null);
        if (_generatedTree is not null)
            foreach (var element in _generatedTree) DrawingTree.SetTemplateOwner(element, null);
        if (_activated && _presenter is not null)
            batch.Run((Owner: (DrawingContentControl)Owner, Presenter: _presenter), static state => state.Owner.DetachPresenter(state.Presenter));
        for (var index = _contributions.Count - 1; index >= 0; index--)
        {
            var lease = _contributions[index];
            batch.Dispose(lease);
        }
        _contributions.Clear();
        for (var index = _names.Count - 1; index >= 0; index--)
        {
            var (name, element) = _names[index];
            batch.Run((Scope: NameScope, Name: name, Element: element), static state => state.Scope.UnregisterObject(state.Name, state.Element));
        }
        _names.Clear();
        for (var index = (_resources?.Count ?? 0) - 1; index >= 0; index--)
        {
            var (element, key, value) = _resources![index];
            if (element.Resources.TryGetValue(key, out var current) && ReferenceEquals(current, value))
                batch.Run((Element: element, Key: key), static state => state.Element.Resources.Remove(state.Key));
        }
        _resources?.Clear();
        for (var index = (_ownedElements?.Count ?? 0) - 1; index >= 0; index--)
        {
            var element = _ownedElements![index];
            DrawingTree.SetTemplateOwner(element, null);
            batch.Dispose(element);
        }
        _ownedElements?.Clear();
        for (var index = (_generatedTree?.Count ?? 0) - 1; index >= 0; index--)
        {
            var element = _generatedTree![index];
            if (!element.IsDisposed) batch.Dispose(element);
        }
        _generatedTree?.Clear();
        _generatedTreeSet?.Clear();
        if (!Root.IsDisposed && ReferenceEquals(DrawingTree.GetNameScope(Root), NameScope))
            batch.Run(Root, static root => DrawingTree.SetNameScope(root, null));
        batch.ThrowIfAny();
    }

    private sealed class Contribution : IDisposable
    {
        private readonly DrawingElement _target;
        private readonly BindableProperty _property;
        private bool _disposed;
        internal Contribution(DrawingElement target, BindableProperty property)
        { _target = target; _property = property; }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!_target.IsDisposed) _target.ClearValueFromProvider(_property, this);
        }
    }

    private interface IObservedContribution : IDisposable
    {
        void StopObserving();
    }

    private sealed class TemplateBinding : IObservedContribution
    {
        private readonly DrawingTemplateContext _context;
        private readonly DrawingTemplatedControl _owner;
        private readonly BindableProperty _source;
        private readonly DrawingElement _target;
        private readonly BindableProperty _property;
        private readonly object _token = new();
        private readonly BindingMode _mode;
        private readonly DrawingBindingValueOptions _options;
        internal bool Measures(BindableProperty source)
            => ReferenceEquals(_source, source) && !_target.IsDisposed && _target.IsVisible &&
                ReferenceEquals(_target.VisualRoot, _owner.VisualRoot) &&
                (_property.Options & BindablePropertyOptions.AffectsMeasure) != 0;
        private DrawingSourceObserver? _observer;
        private readonly bool _plain;
        private bool _updating;
        private bool _disposed;
        private bool _withdrawn;

        internal string SourceName => _source.Name;

        internal TemplateBinding(DrawingTemplateContext context, BindableProperty source,
            DrawingElement target, BindableProperty property, DrawingBindingValueOptions options)
        {
            _context = context;
            var owner = context.Owner;
            _owner = owner; _source = source; _target = target; _property = property;
            _options = options; _mode = options.Mode;
            _plain = _mode == BindingMode.OneWay && options.Converter is null && options.StringFormat is null &&
                !options.HasFallbackValue && !options.HasTargetNullValue && !options.HasConverterParameter;
        }

        internal void Initialize()
        {
            if (_mode == BindingMode.TwoWay)
            {
                _target.BindablePropertySetCompleted += TargetSetCompleted;
            }
            try
            {
                if (_plain)
                {
                    // The context records the canonical template owner. It does
                    // not change when a generated node's ancestry is edited.
                    _context.ObservePlainBinding(this);
                    UpdatePlainValue();
                }
                else
                {
                    _observer = new DrawingSourceObserver(_target, _property, DrawingSourceReference.TemplatedParent,
                        sourceOwner => sourceOwner is DrawingElement element ? element.ReadPresentationValue(_source) : ((BindableObject)sourceOwner).GetValue(_source), _source.Name, _options, Publish,
                        plainTemplateBinding: _options.Converter is null && _options.StringFormat is null &&
                            !_options.HasFallbackValue && !_options.HasTargetNullValue && !_options.HasConverterParameter);
                    // The observer's first publication can synchronously retire
                    // the context before its constructor returns this lease.
                    if (_disposed) _observer.Dispose();
                }
            }
            catch { Dispose(); throw; }
        }

        internal void UpdatePlainValue()
        {
            if (_disposed || _context._disposed || _owner.IsDisposed || _target.IsDisposed || _updating) return;
            Publish(true, _owner.ReadPresentationValue(_source));
        }

        private void Publish(bool hasValue, object? value)
        {
            if (_disposed || _target.IsDisposed || _updating) return;
            _updating = true;
            try
            {
                if (hasValue) _target.SetValueFromProvider(_property, value, BindableValuePriority.Template, _token);
                else _target.ClearValueFromProvider(_property, _token);
            }
            finally { _updating = false; }
        }

        private void TargetSetCompleted(BindableProperty property)
        {
            // Observe committed local input even when it equals the effective template value.
            // Style/animation changes must never be mistaken for user edits and written to the owner.
            if (_disposed || _updating || property != _property || !_context.IsActivated || _owner.IsDisposed ||
                _target.IsDisposed || _target.GetValueSource(_property) != ValueSource.Local) return;
            WriteTargetValue();
        }
        private void WriteTargetValue()
        {
            _updating = true;
            try
            {
                var value = _target.GetValue(_property);
                if (!DrawingBindingValueEvaluator.TryConvertBack(_target, _property, _options, value, out value, out var conversionError))
                {
                    if (conversionError is not null && !_disposed && !_target.IsDisposed)
                        _target.SetValidationErrors(_property, this, [new(conversionError, DataValidationErrorKind.SourceWrite)]);
                    return;
                }
                if (_disposed || _target.IsDisposed || _owner.IsDisposed) return;
                // A nullable toggle can represent Indeterminate even when its owner uses bool.
                // Do not propagate a value the statically typed source cannot receive.
                if (value is null ? _source.PropertyType.IsValueType && Nullable.GetUnderlyingType(_source.PropertyType) is null :
                    !_source.PropertyType.IsInstanceOfType(value)) return;
                _owner.SetValue(_source, value);
                if (!_disposed && !_target.IsDisposed) _target.ClearValidationErrors(_property, this);
                // A property selector may replace this template synchronously during the source write.
                if (_disposed || _target.IsDisposed) return;
                DrawingBindingValueEvaluator.Evaluate(_target, _property, _observer?.ResolvedOptions ?? _options, true, _owner.GetValue(_source),
                    (hasValue, converted) =>
                    {
                        if (_disposed || _target.IsDisposed) return;
                        if (hasValue) _target.SetValueFromProvider(_property, converted, BindableValuePriority.Template, _token);
                        else _target.ClearValueFromProvider(_property, _token);
                    });
                // Input writes must not leave a Local contribution masking subsequent source updates.
                if (!_disposed && !_target.IsDisposed && _target.GetValueSource(_property) == ValueSource.Local) _target.ClearValue(_property);
            }
            finally { _updating = false; }
        }

        public void StopObserving()
        {
            if (_disposed) return;
            _disposed = true;
            if (_plain) _context.StopPlainBinding(this);
            _observer?.Dispose();
            if (!_target.IsDisposed) _target.ClearValidationErrors(_property, this);
            if (_mode == BindingMode.TwoWay)
            {
                _target.BindablePropertySetCompleted -= TargetSetCompleted;
            }
        }

        public void Dispose()
        {
            if (_withdrawn) return;
            _withdrawn = true;
            try { StopObserving(); }
            finally { if (!_target.IsDisposed) _target.ClearValueFromProvider(_property, _token); }
        }
    }

    private sealed class DynamicResourceContribution : IObservedContribution
    {
        private readonly DrawingElement _target;
        private readonly BindableProperty _property;
        private readonly object _key;
        private readonly object _token = new();
        private readonly List<DrawingResourceDictionary> _subscriptions = new();
        private bool _disposed;
        private bool _withdrawn;

        internal DynamicResourceContribution(DrawingElement target, BindableProperty property, object key)
        {
            _target = target; _property = property; _key = key;
            target.AncestryChanged += AncestryChanged;
            target.PropertyChanged += TargetPropertyChanged;
            try { RebuildSubscriptions(); Update(); }
            catch { Dispose(); throw; }
        }

        private void AncestryChanged(object? sender, EventArgs e)
        {
            if (_disposed) return;
            RebuildSubscriptions();
            Update();
        }

        private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
        {
            if (!_disposed && e.MayChangeLookup && (e.Key is null || Equals(e.Key, _key))) Update();
        }
        private void TargetPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_disposed && (e.PropertyName is null || e.PropertyName == nameof(DrawingElement.ThemeVariant))) Update();
        }

        private void RebuildSubscriptions()
        {
            using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Resources.Subscribe.Template", nameof(DrawingTemplateContext));
            DrawingResourceSubscriptions.Update(_target, _subscriptions, ResourceChanged);
        }

        private void Update()
        {
            if (_disposed || _target.IsDisposed) return;
            if (_target.TryFindResource(_key, out var value))
                _target.SetValueFromProvider(_property, value, BindableValuePriority.Template, _token);
            else
                _target.ClearValueFromProvider(_property, _token);
        }

        public void StopObserving()
        {
            if (_disposed) return;
            _disposed = true;
            _target.AncestryChanged -= AncestryChanged;
            _target.PropertyChanged -= TargetPropertyChanged;
            foreach (var dictionary in _subscriptions) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
            _subscriptions.Clear();
        }

        public void Dispose()
        {
            if (_withdrawn) return;
            _withdrawn = true;
            try { StopObserving(); }
            finally { if (!_target.IsDisposed) _target.ClearValueFromProvider(_property, _token); }
        }
    }

    private sealed class DataContextContribution : IObservedContribution
    {
        private readonly DrawingElement _target;
        private readonly BindableProperty _property;
        private readonly object _token;
        private readonly DrawingDataContextPathObserver? _observer;
        private readonly DrawingBindingWriteback? _writeback;
        private readonly DrawingBindingSourceResolver? _sourceResolver;
        private bool _disposed;
        private bool _oneTimeResolved;
        private bool _withdrawn;

        internal DataContextContribution(DrawingElement target, BindableProperty property,
            DrawingBindingValueOptions? options, DrawingBindingPathSegment[] segments,
            DrawingBindingResourceSource? source = null)
        {
            _target = target; _property = property;
            _token = options?.Mode == BindingMode.TwoWay && property == DrawingTextBox.TextProperty && target is DrawingTextBox
                ? new DrawingTemplateTextEditProvider() : new object();
            if (source is not null) _sourceResolver = new DrawingBindingSourceResolver(target, source);
            object? ResolveSource() => _sourceResolver is null ? target.DataContext : _sourceResolver.Resolve();
            if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
                _writeback = new DrawingBindingWriteback(target, property,
                    () => DrawingBindingWriteback.ResolveTerminal(ResolveSource(), segments),
                    segments[^1].Write!, () => options.Mode == BindingMode.OneWayToSource ||
                        target.GetValueSource(property) == ValueSource.Local ||
                        _token is DrawingTemplateTextEditProvider && target is DrawingTextBox { IsPublishingEdit: true } &&
                        ReferenceEquals(target.GetValueProviderWithoutAnimation(property), _token), options);
            try
            {
                _observer = new DrawingDataContextPathObserver(target, property, options, segments,
                    (hasValue, value) =>
                    {
                        if (_disposed || target.IsDisposed) return;
                        if (options?.Mode == BindingMode.OneWayToSource)
                        { _writeback?.PushCurrent(); return; }
                        _writeback?.BeginSourceUpdate();
                        try
                        {
                            if (hasValue)
                                target.SetValueFromProvider(property, value, BindableValuePriority.Template, _token);
                            else
                                target.ClearValueFromProvider(property, _token);
                        }
                        finally { _writeback?.EndSourceUpdate(); }
                        if (options?.Mode == BindingMode.OneTime && hasValue &&
                            DrawingBindingWriteback.ResolveTerminal(ResolveSource(), segments) is not null)
                        { _oneTimeResolved = true; _observer?.Dispose(); }
                    }, sourceOnly: options?.Mode == BindingMode.OneWayToSource,
                    sourceResolver: _sourceResolver);
                if (_oneTimeResolved) _observer.Dispose();
            }
            catch { _writeback?.Dispose(); _sourceResolver?.Dispose(); throw; }
        }

        public void StopObserving()
        {
            if (_disposed) return;
            _disposed = true;
            _observer?.Dispose();
            if (!_target.IsDisposed) _target.ClearValidationErrors(_property, this);
            _writeback?.Dispose();
            _sourceResolver?.Dispose();
        }

        public void Dispose()
        {
            if (_withdrawn) return;
            _withdrawn = true;
            try { StopObserving(); }
            finally { if (!_target.IsDisposed) _target.ClearValueFromProvider(_property, _token); }
        }
    }

    private sealed class SourceContribution : IObservedContribution
    {
        private readonly DrawingElement _target;
        private readonly BindableProperty _property;
        private readonly object _token = new();
        private readonly IDisposable? _observer;
        private readonly DrawingBindingWriteback? _writeback;
        private readonly BindingMode _mode;
        private readonly Func<bool> _sourceResolved;
        private bool _disposed;
        private bool _oneTimeResolved;
        private bool _withdrawn;

        internal SourceContribution(DrawingElement target, BindableProperty property,
            DrawingSourceReference source, Func<IDrawingElement, object?> read,
            string? sourcePropertyName, DrawingBindingValueOptions? options,
            Action<IDrawingElement, object?>? write)
        {
            _target = target; _property = property;
            _mode = options?.Mode ?? BindingMode.OneWay;
            _sourceResolved = () => DrawingTree.ResolveSource(target, source) is not null;
            if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
                _writeback = new DrawingBindingWriteback(target, property,
                    () => DrawingTree.ResolveSource(target, source),
                    (resolved, value) => write!((IDrawingElement)resolved, value),
                    () => options.Mode == BindingMode.OneWayToSource ||
                        target.GetValueSource(property) == ValueSource.Local, options);
            try
            {
                _observer = new DrawingSourceObserver(target, property, source,
                    options?.Mode == BindingMode.OneWayToSource ? static _ => null : read,
                    sourcePropertyName, options, Publish,
                    observeSourceProperty: options?.Mode != BindingMode.OneWayToSource);
                if (_oneTimeResolved) _observer.Dispose();
            }
            catch { _writeback?.Dispose(); throw; }
        }

        internal SourceContribution(DrawingElement target, BindableProperty property,
            DrawingSourceReference source, DrawingBindingValueOptions? options,
            DrawingBindingPathSegment[] segments)
        {
            _target = target; _property = property;
            _mode = options?.Mode ?? BindingMode.OneWay;
            _sourceResolved = () => DrawingBindingWriteback.ResolveTerminal(
                DrawingTree.ResolveBindingSource(target, source), segments) is not null;
            if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
                _writeback = new DrawingBindingWriteback(target, property,
                    () => DrawingBindingWriteback.ResolveTerminal(
                        DrawingTree.ResolveBindingSource(target, source), segments),
                    segments[^1].Write!, () => options.Mode == BindingMode.OneWayToSource ||
                        target.GetValueSource(property) == ValueSource.Local, options);
            try
            {
                _observer = new DrawingSourcePathObserver(target, property, source, options, segments, Publish,
                    sourceOnly: options?.Mode == BindingMode.OneWayToSource);
                if (_oneTimeResolved) _observer.Dispose();
            }
            catch { _writeback?.Dispose(); throw; }
        }

        private void Publish(bool hasValue, object? value)
        {
            if (_disposed || _target.IsDisposed) return;
            if (_mode == BindingMode.OneWayToSource) { _writeback?.PushCurrent(); return; }
            _writeback?.BeginSourceUpdate();
            try
            {
                if (hasValue)
                    _target.SetValueFromProvider(_property, value, BindableValuePriority.Template, _token);
                else
                    _target.ClearValueFromProvider(_property, _token);
            }
            finally { _writeback?.EndSourceUpdate(); }
            if (_mode == BindingMode.OneTime && hasValue && _sourceResolved())
            { _oneTimeResolved = true; _observer?.Dispose(); }
        }

        public void StopObserving()
        {
            if (_disposed) return;
            _disposed = true;
            _observer?.Dispose();
            if (!_target.IsDisposed) _target.ClearValidationErrors(_property, this);
            _writeback?.Dispose();
        }

        public void Dispose()
        {
            if (_withdrawn) return;
            _withdrawn = true;
            try { StopObserving(); }
            finally { if (!_target.IsDisposed) _target.ClearValueFromProvider(_property, _token); }
        }
    }
}
