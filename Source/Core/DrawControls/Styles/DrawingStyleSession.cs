using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Incremental per-target style application. Each setter owns a stable provider token.</summary>
internal sealed class DrawingStyleSession : IDisposable
{
    private static long _nextSourceOrder;
    internal static long NextSourceOrder() => System.Threading.Interlocked.Increment(ref _nextSourceOrder);
    internal long SourceOrder { get; }
    private readonly DrawingStyleSheet _sheet;
    private readonly DrawingControl _target;
    private readonly IStyleable? _scope;
    private readonly bool _applicationScope;
    private readonly int _scopeDepth;
    private readonly DrawingStyleCascade _cascade;
    // Keep one row per matched rule. Do not allocate parallel sheet-sized
    // token, activity and factory tables when a target uses only a few rules.
    private struct SetterState
    {
        internal object? Token;
        internal bool Active;
        internal BindableValueSubscription? Lease;
        internal IBindableValueFactory? Factory;
    }
    private SetterState[]?[] _setters = Array.Empty<SetterState[]?>();
    private bool _hasFactorySetters;
    private List<int>? _initializedRules;
    private DrawingValueAnimationHandle?[][]? _animationHandles;
    private DrawingScene?[][]? _animationScenes;
    private readonly DrawingStyleDependencies _dependencies;
    private List<IStyleable>? _ancestors;
    private Dictionary<BindableObject, IDisposable>? _propertyInputs;
    private sealed class PropertyInputIdentity : IEqualityComparer<BindableObject>
    {
        internal static readonly PropertyInputIdentity Instance = new();
        public bool Equals(BindableObject? left, BindableObject? right) => ReferenceEquals(left, right);
        public int GetHashCode(BindableObject value) => value.ReferenceHash;
    }
    private List<IDrawingCollectionChangeNotifier>? _positionSubscriptions;
    private PositionWork? _positionWork;
    private bool _rewiringPositions, _positionsDirty;
    private sealed class PositionWork
    {
        internal readonly HashSet<IDrawingCollectionChangeNotifier> Collections = new();
        internal readonly HashSet<IDrawingElement> Subjects = new();
        internal void Clear() { Collections.Clear(); Subjects.Clear(); }
    }
    private bool _disposed, _registered;
    private bool _contributionsReleased;
    private bool[]? _validatedRules;

    internal DrawingStyleSheet Sheet => _sheet;
    internal IStyleable? Scope => _scope;
    internal string ScopeKind => _applicationScope ? "Application" : _scope is null ? "Unscoped" :
        ReferenceEquals(_scope, _target) ? "Target" : "Ancestor";
    internal bool IsActive => !_disposed && !_target.IsDisposed;
    internal bool UsesVariables => _dependencies.UsesVariables;
    internal bool HasVariables => _dependencies.HasVariables;
    internal bool HasAnimations => _dependencies.HasAnimations;
    internal bool HasKeyframeAnimations => _dependencies.HasKeyframeAnimations;
    internal bool HasActiveKeyframeAnimations => _animationHandles is not null;
    internal int RuleCount => _sheet.Rules.Count;
    internal int ScopeDistance => ScopeDistanceFrom(_target);
    internal int ScopeDistanceFrom(IStyleable node)
    {
        if (_applicationScope) return int.MaxValue - _scopeDepth;
        if (_scope is null) return int.MaxValue / 2;
        if (ReferenceEquals(node, _scope)) return 0;
        using var walk = DrawingStyleAncestryWalk.Borrow();
        var distance = 0;
        for (IStyleable? current = node; current is not null && walk.Seen.Add(current); current = current.StyleParent, distance++)
            if (ReferenceEquals(current, _scope)) return distance;
        return -1;
    }

    internal DrawingStyleSession(DrawingStyleSheet sheet, DrawingControl target, IStyleable? scope, bool applicationScope = false, int scopeDepth = 0, long? sourceOrder = null)
    {
        SourceOrder = sourceOrder ?? NextSourceOrder();
        _sheet = sheet;
        _dependencies = sheet.Dependencies;
        _target = target ?? throw new ArgumentNullException(nameof(target));
        if (target.IsDisposed) throw new ObjectDisposedException(nameof(target));
        _scope = scope;
        _applicationScope = applicationScope;
        _scopeDepth = scopeDepth;
        _cascade = DrawingStyleCascade.For(target);
        // Variable inheritance can keep a broad sheet attached to a control that
        // never matches a setter. Allocate setter and animation storage only when
        // needed; matching, variable lookup and animations remain live independently.
        if (HasAnimations) target.BindableContributorsChanged += AnimationContributorChanged;
        target.Disposed += TargetDisposed;
        try
        {
            if (_dependencies.HasSelectorProperties) ObserveProperties(target);
            RewireAncestors();
            if (_disposed || target.IsDisposed) return;
            _registered = true; _cascade.Register(this);
        }
        catch { Dispose(); throw; }
    }

    private void InputChanged(object? sender, EventArgs e)
    {
        if (_disposed || ReferenceEquals(e, DrawingControl.StyleAncestryNotification)) return;
        if (_dependencies.ObservesPositions) RewirePositions();
        _cascade.Refresh();
    }
    private void SelectorPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_disposed && (string.IsNullOrEmpty(e.PropertyName) || _dependencies.ObservesProperty(e.PropertyName)))
        {
            using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.Property", e.PropertyName ?? "*");
            _cascade.Refresh();
        }
    }

    private void ObserveProperties(BindableObject source)
    {
        _propertyInputs ??= new(PropertyInputIdentity.Instance);
        if (!_propertyInputs.ContainsKey(source))
            _propertyInputs.Add(source, DrawingSourcePropertyObserver.Attach(source, SelectorPropertyChanged));
    }
    private void ReleaseProperties(BindableObject source)
    {
        if (_propertyInputs?.TryGetValue(source, out var lease) != true) return;
        _propertyInputs.Remove(source); lease.Dispose();
    }

    private void AnimationContributorChanged(BindableProperty property)
    {
        if (!_disposed && (ReferenceEquals(property, DrawingElement.IsReducedMotionPreferredProperty) || ReferenceEquals(property, DrawingElement.AreAnimationsEnabledProperty))) { _cascade.Refresh(); return; }
        if (_disposed || !_dependencies.AnimatesProperty(property)) return;
        // Re-evaluate protection/selection after contributor changes. A completed fixed fill
        // remains owned by its declaration; this refresh must not restart its timeline.
        if (_target.GetValueSourceWithoutAnimation(property) is ValueSource.Local or ValueSource.Binding ||
            _animationHandles is null ||
            _animationHandles.SelectMany((row, rule) => row.Select((handle, index) =>
                (Handle: handle, Property: _sheet.Rules[rule].Animations[index].Property)))
                .Where(item => ReferenceEquals(item.Property, property))
                .All(item => item.Handle is null || item.Handle.IsDisposed || item.Handle.IsCompleted))
        {
            for (IDrawingElement? node = _target; node is not null; node = node.VisualParent)
                if (node is DrawingScene scene)
                {
                    scene.Animations.QueueStyleRefresh(_cascade, _target);
                    break;
                }
        }
    }

    private void TargetDisposed(object? sender, EventArgs e) => Dispose();
    internal void UpdateTargetInputs(bool ancestry)
    {
        if (_disposed || _target.IsDisposed) return;
        if (ancestry) RewireAncestors();
        else if (_dependencies.ObservesPositions) RewirePositions();
    }

    internal bool ObservesStateChange(object? source, DrawingStyleStateChange change)
    {
        if (!_dependencies.ObservesStateChange(change)) return false;
        // Variable declarations can match on any inherited node. A consumer in
        // another session may own the source subscription, so keep that path live.
        if (source is not IStyleable input) return true;
        if (!_dependencies.HasVariables && !ReferenceEquals(source, _target) &&
            (!_dependencies.ObservesAncestorStateChange(change) || _ancestors is null || !ContainsAncestor(_ancestors, input))) return false;
        return _sheet.StateChangeAffectsMatches(_target, _scope, input, change);
    }

    private void RewireAncestors()
    {
        // These immutable sheets can never acquire ancestor subscriptions.
        if (!_dependencies.ObservesStyleAncestors && !_dependencies.CrossesTemplate && !_dependencies.ObservesPositions) return;
        if (AncestorsUnchanged()) { RewirePositions(); return; }
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Ancestors.Rewire", nameof(DrawingStyleSession));
        var ancestors = _ancestors ??= new();
        var next = new List<IStyleable>();
        var seen = new HashSet<IStyleable>();
        // Observe only as many template owners as the selector can cross. A nested
        // /template/ path also depends on the outer owner's state, not just the nearest one.
        for (var current = _dependencies.ObservesStyleAncestors ? _target.StyleParent : null;
             current != null && seen.Add(current); current = current.StyleParent)
        {
            if (ReferenceEquals(current, _target)) break;
            next.Add(current);
        }
        IDrawingElement templateNode = _target;
        for (var depth = 0; depth < _dependencies.TemplateDepth &&
            DrawingTree.GetTemplateOwner(templateNode) is { } owner && !ReferenceEquals(owner, templateNode); depth++)
        {
            if (seen.Add(owner)) next.Add(owner);
            templateNode = owner;
        }
        // Re-read the live chain on every notification, but keep subscriptions to
        // common ancestors. Logical ownership often stays unchanged during a
        // visual-only move or a template-part attachment.
        foreach (var ancestor in ancestors)
            if (!ContainsAncestor(next, ancestor))
            {
                _cascade.ReleaseStyleInput(ancestor);
                if (_dependencies.HasSelectorProperties && ancestor is BindableObject bindable)
                    ReleaseProperties(bindable);
            }
        foreach (var ancestor in next)
            if (!ContainsAncestor(ancestors, ancestor))
            {
                _cascade.ObserveStyleInput(ancestor);
                if (_dependencies.HasSelectorProperties && ancestor is BindableObject bindable)
                    ObserveProperties(bindable);
            }
        ancestors.Clear(); ancestors.AddRange(next);
        RewirePositions();
    }

    private bool AncestorsUnchanged()
    {
        var ancestors = _ancestors;
        var count = ancestors?.Count ?? 0;
        var index = 0;
        var current = _dependencies.ObservesStyleAncestors ? _target.StyleParent : null;
        // Compare the live chain, not a cached parent pointer. Cycles or uncertain
        // input fall back to the existing deduplicating traversal.
        while (current is not null && !ReferenceEquals(current, _target))
        {
            if (index >= count || !ReferenceEquals(ancestors![index++], current)) return false;
            current = current.StyleParent;
        }
        IDrawingElement templateNode = _target;
        for (var depth = 0; depth < _dependencies.TemplateDepth &&
            DrawingTree.GetTemplateOwner(templateNode) is { } owner && !ReferenceEquals(owner, templateNode); depth++)
        {
            var alreadyObserved = false;
            for (var i = 0; i < index; i++)
                if (ReferenceEquals(ancestors![i], owner)) { alreadyObserved = true; break; }
            if (!alreadyObserved && (index >= count || !ReferenceEquals(ancestors![index++], owner))) return false;
            templateNode = owner;
        }
        return index == count;
    }

    private static bool ContainsAncestor(List<IStyleable> ancestors, IStyleable value)
    {
        foreach (var ancestor in ancestors)
            if (ReferenceEquals(ancestor, value)) return true;
        return false;
    }

    private void RewirePositions()
    {
        if (!_dependencies.ObservesPositions || _disposed) return;
        if (_rewiringPositions) { _positionsDirty = true; return; }
        var work = _positionWork;
        if (work is null)
        {
            using var storageTiming = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Positions.Storage", nameof(DrawingStyleSession));
            work = _positionWork = new PositionWork();
        }
        _rewiringPositions = true;
        try
        {
            var passes = 0;
            do
            {
                _positionsDirty = false;
                RewirePositionsOnce(work);
                if (++passes > 16 && _positionsDirty && !_disposed)
                    throw new InvalidOperationException("Style position observers did not settle after 16 passes.");
            } while (_positionsDirty && !_disposed);
        }
        finally { work.Clear(); _rewiringPositions = false; }
    }

    private void RewirePositionsOnce(PositionWork work)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Positions.Rewire", nameof(DrawingStyleSession));
        work.Clear();
        var next = work.Collections;
        var seen = work.Subjects;
        Collect(_target);
        if (_dependencies.UsesVariables && _ancestors is not null)
            foreach (var ancestor in _ancestors) Collect(ancestor);

        var positionSubscriptions = _positionSubscriptions;
        if (next.Count == 0 && positionSubscriptions is not { Count: > 0 }) return;
        positionSubscriptions ??= _positionSubscriptions = new();

        // Publish subscription ownership before invoking custom event accessors.
        // Reentrant teardown then sees and releases every newly added observer.
        for (var index = positionSubscriptions.Count - 1; index >= 0 && !_disposed; index--)
        {
            var collection = positionSubscriptions[index];
            if (next.Contains(collection)) continue;
            positionSubscriptions.RemoveAt(index);
            collection.ContentsChanged -= InputChanged;
            if (collection is not (DrawingElementCollection or DrawingLogicalElementCollection)) _positionsDirty = true;
        }
        foreach (var collection in next)
        {
            if (_disposed) break;
            if (positionSubscriptions.Contains(collection)) continue;
            positionSubscriptions.Add(collection);
            collection.ContentsChanged += InputChanged;
            if (_disposed) collection.ContentsChanged -= InputChanged;
            // Foreign event accessors can change eligibility before this session
            // has registered with the cascade. Recheck after actual mutations;
            // built-in sealed collections have side-effect-free auto events.
            if (collection is not (DrawingElementCollection or DrawingLogicalElementCollection)) _positionsDirty = true;
        }

        void Collect(IStyleable input)
        {
            foreach (var rule in _sheet.Rules)
                if (rule.Selector.ObservesPositions && rule.Selector.CanObservePositions(input, _scope))
                foreach (var node in rule.Selector.PositionSubjects(input, _scope))
                {
                    if (!seen.Add(node) || node.LogicalParent is not { } parent) continue;
                    if(parent is IDrawingChildIndexProvider indexed){next.Add(indexed);continue;}
                    if (parent is IDrawingContainer visual) Observe(visual.Children);
                    if (parent is IDrawingLogicalContainer logical) Observe(logical.LogicalOnlyChildren);
                }
        }

        void Observe(IDrawingElementCollection collection)
        {
            if (collection is IDrawingCollectionChangeNotifier notifier) next.Add(notifier);
        }
    }

    internal IReadOnlyList<DrawingStyleMatch> Match()
        => Match(new DrawingStyleSelector.MatchContext());

    internal IReadOnlyList<DrawingStyleMatch> Match(DrawingStyleSelector.MatchContext context)
    {
        if (_disposed || _target.IsDisposed) return Array.Empty<DrawingStyleMatch>();
        var matches = _sheet.Match(_target, _scope, context);
        _sheet.ValidateOwners(matches, _target.GetType(), ref _validatedRules);
        return matches;
    }

    internal void ApplyAnimations(bool[][] selected)
    {
        if (_disposed || _target.IsDisposed || !HasKeyframeAnimations) return;
        if (_animationHandles is null)
        {
            var anySelected = false;
            for (var r = 0; r < selected.Length && !anySelected; r++)
                for (var a = 0; a < selected[r].Length; a++)
                    if (selected[r][a]) { anySelected = true; break; }
            if (!anySelected) return;
            var ruleCount = _sheet.Rules.Count;
            _animationHandles = new DrawingValueAnimationHandle?[ruleCount][];
            _animationScenes = new DrawingScene?[ruleCount][];
            for (var r = 0; r < ruleCount; r++)
            {
                var animCount = _sheet.Rules[r].Animations.Count;
                _animationHandles[r] = animCount == 0 ? Array.Empty<DrawingValueAnimationHandle?>() : new DrawingValueAnimationHandle?[animCount];
                _animationScenes[r] = animCount == 0 ? Array.Empty<DrawingScene?>() : new DrawingScene?[animCount];
            }
        }
        DrawingScene? scene = null;
        for (IDrawingElement? node = _target; node is not null; node = node.VisualParent)
            if (node is DrawingScene root) { scene = root; break; }
        for (var ruleIndex = 0; ruleIndex < _animationHandles.Length; ruleIndex++)
            for (var animationIndex = 0; animationIndex < _animationHandles[ruleIndex].Length; animationIndex++)
            {
                var handle = _animationHandles[ruleIndex][animationIndex];
                var animation = _sheet.Rules[ruleIndex].Animations[animationIndex];
                var shouldRun = selected[ruleIndex][animationIndex] && scene is not null && _target.IsMotionEnabled &&
                    !animation.DefersTo(_target);
                if (DrawingComposition.GetAnimationMode(_target) != DrawingAnimationMode.Shared &&
                    _target.GetValueSource(animation.Property) == ValueSource.Animation &&
                    (handle is null || _target.HasOtherAnimation(animation.Property, handle))) shouldRun = false;
                // Fixed keyframes keep their completed fill while this declaration remains selected.
                // Underlying style/resource changes become visible when its rule withdraws.
                if (handle is not null && (handle.IsDisposed || !shouldRun ||
                    !ReferenceEquals(_animationScenes![ruleIndex][animationIndex], scene)))
                {
                    _animationHandles[ruleIndex][animationIndex] = null;
                    _animationScenes![ruleIndex][animationIndex] = null;
                    handle.Dispose();
                    handle = null;
                }
                if (shouldRun && handle is null)
                {
                    _animationHandles[ruleIndex][animationIndex] = animation.Start(scene!, _target);
                    _animationScenes![ruleIndex][animationIndex] = scene;
                }
            }
    }

    internal IReadOnlyList<DrawingStyleMatch> MatchVariables(IStyleable node)
        => IsActive ? _sheet.MatchVariables(node, _scope) : Array.Empty<DrawingStyleMatch>();

    internal IReadOnlyList<DrawingStyleMatch> MatchVariables(IStyleable node, DrawingStyleSelector.MatchContext context)
        => IsActive ? _sheet.MatchVariables(node, _scope, context) : Array.Empty<DrawingStyleMatch>();

    internal void ApplyMatches(IReadOnlyList<DrawingStyleMatch> matches, long[] ranks,
        IReadOnlyDictionary<string, object> variables)
    {
        if (_disposed || _target.IsDisposed) return;
        if (_initializedRules is { } initialized)
        foreach (var ruleIndex in initialized)
            // A replacement cascade workspace can have no matches even though this
            // session still owns contributions from the previous workspace.
            if ((ranks.Length == 0 || ranks[ruleIndex] == 0) && _setters[ruleIndex] is { } active)
                for (var setterIndex = 0; setterIndex < active.Length; setterIndex++)
                    Clear(ruleIndex, setterIndex);

        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            var ruleIndex = match.DeclarationOrder;
            var rule = match.Rule;
            if (rule.Setters.Count == 0) continue;
            if (_setters.Length == 0) _setters = new SetterState[]?[_sheet.Rules.Count];
            var row = _setters[ruleIndex];
            if (row is null)
            {
                row = _setters[ruleIndex] = new SetterState[rule.Setters.Count];
                (_initializedRules ??= new()).Add(ruleIndex);
            }
            for (var setterIndex = 0; setterIndex < rule.Setters.Count; setterIndex++)
            {
                if (_disposed || _target.IsDisposed) return;
                ref var slot = ref row[setterIndex];
                var setter = rule.Setters[setterIndex];
                var value = setter.Value;
                if (value is DrawingStyleVariableReference variable)
                {
                    if (!DrawingStyleSheet.TryResolveVariable(variable, variables, _target, out value))
                    { Clear(ruleIndex, setterIndex); continue; }
                    if (value is Color color && typeof(Brush).IsAssignableFrom(setter.Property.PropertyType)) value = new SolidColorBrush(color);
                    if (value is not IBindableValueFactory && (value is null ? setter.Property.PropertyType.IsValueType &&
                        Nullable.GetUnderlyingType(setter.Property.PropertyType) is null : !setter.Property.PropertyType.IsInstanceOfType(value)))
                        throw new InvalidOperationException($"Style variable '{variable.Name}' has the wrong value type.");
                }
                if (value is DrawingCssBackgroundPart background)
                {
                    if (!background.TryResolve(variables, _target, out var resolved)) { Clear(ruleIndex, setterIndex); continue; }
                    value = resolved;
                }
                if (value is DrawingCssPaint expression)
                {
                    if (!expression.TryResolve(variables, _target, out var resolved)) { Clear(ruleIndex, setterIndex); continue; }
                    value = resolved;
                }
                if (value is IBindableValueFactory factory)
                {
                    var lease = slot.Lease;
                    var changedFactory = lease is not null && !ReferenceEquals(slot.Factory, factory) &&
                        !(slot.Factory is DrawingCssPaint previousPaint && factory is DrawingCssPaint nextPaint && previousPaint.Equals(nextPaint));
                    if (lease is null || changedFactory)
                    {
                        var previousLease = lease;
                        lease = BindableValueSubscription.Attach(_target, setter.Property,
                            factory, rule.Priority, ranks[ruleIndex]);
                        if (_disposed || _target.IsDisposed) { lease.Dispose(); return; }
                        _hasFactorySetters = true;
                        slot.Lease = lease;
                        slot.Factory = factory;
                        if (slot.Token is { } previousToken) _target.ClearValueFromProvider(setter.Property, previousToken);
                        previousLease?.Dispose();
                    }
                    else lease.UpdateOrder(ranks[ruleIndex]);
                    slot.Active = true;
                    continue;
                }
                slot.Lease?.Dispose();
                slot.Lease = null; slot.Factory = null;
                if (value is DrawingStyleResourceReference resource)
                {
                    if (!_target.TryFindResource(resource.Key, _target.ThemeVariant, out value))
                    { Clear(ruleIndex, setterIndex); continue; }
                    value=resource.ConvertValue(value);
                    if (value is null ? setter.Property.PropertyType.IsValueType &&
                        Nullable.GetUnderlyingType(setter.Property.PropertyType) is null :
                        !setter.Property.PropertyType.IsInstanceOfType(value))
                        throw new InvalidOperationException($"Style resource '{resource.Key}' has the wrong value type.");
                }
                slot.Active = true;
                _target.SetValueFromProvider(setter.Property, value, rule.Priority,
                    slot.Token ??= new object(), ranks[ruleIndex]);
            }
        }
    }

    private void Clear(int ruleIndex, int setterIndex)
    {
        ref var slot = ref _setters[ruleIndex]![setterIndex];
        var factory = slot.Lease;
        slot.Lease = null; slot.Factory = null;
        factory?.Dispose();
        if (!slot.Active) return;
        var setter = _sheet.Rules[ruleIndex].Setters[setterIndex];
        if (slot.Token is { } token)
            _target.ClearValueFromProvider(setter.Property, token);
        slot.Active = false;
    }

    // A host stops all retiring observers before withdrawing any values. Changes
    // caused by teardown must not refresh sibling sessions that are retiring too.
    internal void StopObserving()
    {
        if (_disposed) return;
        _disposed = true;
        if (_registered) _cascade.StopObservingIfInactive();
        if (_propertyInputs is not null)
        {
            foreach (var lease in _propertyInputs.Values) lease.Dispose();
            _propertyInputs.Clear();
        }
        if (HasAnimations) _target.BindableContributorsChanged -= AnimationContributorChanged;
        _target.Disposed -= TargetDisposed;
        if (_ancestors is { Count: > 0 })
        {
            using (Rendering.RenderPerformanceDiagnostics.Begin("Styles.Session.StopAncestors", ScopeKind))
                foreach (var ancestor in _ancestors) _cascade.ReleaseStyleInput(ancestor);
            _ancestors.Clear();
        }
        if (_positionSubscriptions is { Count: > 0 })
        {
            foreach (var collection in _positionSubscriptions) collection.ContentsChanged -= InputChanged;
            _positionSubscriptions.Clear();
        }
        _positionWork = null;
    }

    public void Dispose()
    {
        if (_contributionsReleased) return;
        _contributionsReleased = true;
        StopObserving();
        var batch = new DrawingNotificationBatch();
        // Most cell sheets have no animations and only a few active factory
        // slots. Teardown must not allocate LINQ iterators or one closure per
        // setter across the retiring viewport. Keep every cleanup attempted.
        if (_animationHandles is not null)
            foreach (var row in _animationHandles)
                foreach (var handle in row) batch.Dispose(handle);
        if (_hasFactorySetters)
        foreach (var row in _setters)
        {
            if (row is null) continue;
            for (var i = 0; i < row.Length; i++)
            {
                var lease = row[i].Lease;
                row[i].Lease = null; row[i].Factory = null;
                if (lease is not null) batch.Dispose(lease);
            }
        }
        if (!_target.IsDisposed && _initializedRules is { } initialized)
            foreach (var ruleIndex in initialized)
                for (var setterIndex = 0; setterIndex < (_setters[ruleIndex]?.Length ?? 0); setterIndex++)
                {
                    batch.Run((Session: this, Rule: ruleIndex, Setter: setterIndex),
                        static state => state.Session.Clear(state.Rule, state.Setter));
                }
        if (_registered) batch.Run(this, static session => session._cascade.Unregister(session));
        batch.ThrowIfAny();
    }
}
