using System.Collections.Concurrent;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Tracks the explicit or type-keyed theme and its resource scope for one control.</summary>
internal sealed class DrawingControlThemeSession : IDisposable
{
    private static readonly ConcurrentDictionary<Type, bool> DefaultLookupTypes = new();
    private readonly DrawingControl _target;
    private readonly List<DrawingResourceDictionary> _resources = new();
    private DrawingControlTheme? _current;
    private IDisposable? _lease;
    private bool _disposed, _refreshing, _dirty;
    private bool _resourceAncestryDirty = true;
    private bool? _observesImplicitResources;
    private Action? _refresh;
    private readonly List<(IDrawingElement Element, DrawingResourceDictionary? Resources)> _lookupScope = new();
    private bool _lookupDirty = true, _canCacheLookup, _implicitFound;
    private object? _implicitResource, _lookupVariant;
    private Type? _lookupStyleKey;
    // Keep only the two most recently resolved variants for this same live scope.
    // Resource, ancestry and explicit-theme changes still invalidate both entries.
    private object? _alternateVariant, _alternateResource;
    private bool _alternateFound;

    internal DrawingControlThemeSession(DrawingControl target)
    {
        _target = target;
        target.AncestryChanged += AncestryChanged;
        // Factories often set Theme=null immediately after construction. A style
        // transaction reads the final scope/policy at its boundary; don't create
        // observers just to remove them again in that same transaction.
        if (!DrawingStyleUpdateBatch.Defer(this, _refresh ??= RefreshCore)) RewireResources();
    }

    private void AncestryChanged(object? sender, EventArgs e)
    {
        // Visual mounting often leaves logical resource lookup unchanged. The
        // retained dictionary observers already report content changes; don't
        // enqueue another theme pass solely for that visual notification.
        if (LookupIsCurrent())
        { _resourceAncestryDirty = false; return; }
        _resourceAncestryDirty = true;
        // Reentrant notifications can arrive while attaching a theme. Do not let
        // a snapshot taken during that transaction hide its final resource scope.
        if (_refreshing) _lookupDirty = true;
        RefreshCore();
    }

    private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    {
        if (_disposed || !e.MayChangeLookup || _target.GetValueSource(DrawingControl.ThemeProperty) != ValueSource.Default ||
            e.Key is not null && !Equals(e.Key, _target.StyleKey)) return;
        // An inactive theme dictionary can change while its result is in the
        // alternate slot. Retire both lookups even when no visible refresh is needed.
        _lookupDirty = true;
        _alternateVariant = _alternateResource = null; _alternateFound = false;
        if (e.Theme is null || Equals(e.Theme, "default") || Equals(e.Theme, _target.ActualThemeVariant.Key)) Refresh();
    }

    private void RewireResources()
    {
        var implicitResources = _target.GetValueSource(DrawingControl.ThemeProperty) == ValueSource.Default;
        if (!_resourceAncestryDirty && _observesImplicitResources == implicitResources) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Resources.Subscribe.Theme", nameof(DrawingControlThemeSession));
        _resourceAncestryDirty = false;
        _observesImplicitResources = implicitResources;
        // Explicit themes (including Theme=null on generated chrome) never consult
        // implicit type-keyed resources. Their theme setters maintain their own
        // dynamic-resource subscriptions; do not attach another observer per ancestor.
        try
        {
            if (implicitResources)
                DrawingResourceSubscriptions.Update(_target, _resources, ResourceChanged);
            else
            {
                foreach (var dictionary in _resources) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
                _resources.Clear();
            }
        }
        catch { _resourceAncestryDirty = true; throw; }
    }

    internal void Refresh(bool resourceAncestryChanged = false)
    {
        // Loading a new subtree can follow its completed ancestry transaction.
        // Its lookup observers already cover resource changes; don't invalidate
        // the same scope merely to repeat discovery on mount. Foreign lookup
        // hosts, dirty resources, variant/key changes and reentrancy stay live.
        if (resourceAncestryChanged && LookupIsCurrent()) return;
        _lookupDirty = true;
        if (resourceAncestryChanged) _resourceAncestryDirty = true;
        RefreshCore();
    }

    internal void RefreshVariant() => RefreshCore();

    private bool LookupIsCurrent() => !_disposed && !_refreshing && !_lookupDirty && _canCacheLookup &&
        _target.GetValueSource(DrawingControl.ThemeProperty) == ValueSource.Default &&
        _target.StyleKey == _lookupStyleKey && Equals(_target.ActualThemeVariant.Key, _lookupVariant) &&
        LookupScopeUnchanged() && ResourceSubscriptionsMatchLookup();

    private void RefreshCore()
    {
        if (_disposed || _target.IsDisposed) return;
        // Explicit themes don't depend on ancestry. Their own style/resource
        // sessions track dynamic resources; don't enqueue another implicit lookup
        // for every template-part mount, move and load notification.
        if (!_refreshing &&
            _target.GetValueSource(DrawingControl.ThemeProperty) != ValueSource.Default &&
            ReferenceEquals(_target.Theme, _current) &&
            (_current is null || _current.TargetType.IsAssignableFrom(_target.StyleKey)))
        {
            // Explicit presentation never consults implicit lookup ancestry.
            // Once its old implicit observers are gone, mount notifications
            // have no resource subscription work left to perform.
            if (_observesImplicitResources != false || _resources.Count != 0) RewireResources();
            else _resourceAncestryDirty = false;
            ClearLookup();
            // A generated part commonly sets Theme=null immediately after its
            // constructor queued an implicit lookup. Withdraw that obsolete work.
            DrawingStyleUpdateBatch.Forget(this);
            return;
        }
        // Unmounting is reversible. Retain the already built implicit presentation
        // while releasing old lookup ancestry; do not tear down an entire page's
        // templates merely because it left the live surface. Explicit themes and
        // explicit template replacement remain synchronous.
        if (DrawingStyleUpdateBatch.Defer(this, _refresh ??= RefreshCore)) return;
        if (_target.IsPresentationSuspended && _target.GetValueSource(DrawingControl.ThemeProperty) == ValueSource.Default)
        {
            RewireResources(); ClearLookup();
            return;
        }
        if (_refreshing) { _dirty = true; return; }
        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _dirty = false;
                RewireResources();
                RefreshOnce();
                if (++passes > 16 && _dirty)
                    throw new InvalidOperationException("Control themes did not settle after 16 passes.");
            } while (_dirty);
        }
        catch { _lookupDirty = true; _resourceAncestryDirty = true; throw; }
        finally { _refreshing = false; }
    }

    private void RefreshOnce()
    {
        DrawingControlTheme? next;
        var explicitSource = _target.GetValueSource(DrawingControl.ThemeProperty);
        if (explicitSource != ValueSource.Default)
        {
            ClearLookup();
            next = _target.Theme;
        }
        else next = FindImplicitTheme(out var resource) ? (DrawingControlTheme?)resource : null;
        if (next is not null && !next.TargetType.IsAssignableFrom(_target.StyleKey))
            throw new InvalidOperationException($"Control theme '{next.TargetType.Name}' cannot apply to '{_target.StyleKey.Name}'.");
        // A control detached from every scene (a cached page while another tab shows) cannot see the application's theme
        // resources. Not finding a theme there is not a theme change: keep the applied one, and look again when it is mounted
        // (the same theme then changes nothing; a different scope still swaps). Withdrawing here rebuilt the templates of every
        // cached page on each return.
        if (next is null && _current is not null && _resolvedInScene && explicitSource == ValueSource.Default && !ReachesScene())
        { _lookupDirty = true; return; }
        if (ReferenceEquals(next, _current)) return;

        // Attach first. If a new theme fails, the old contribution remains intact.
        var newLease = next?.Attach(_target);
        var oldLease = _lease;
        _current = next;
        _resolvedInScene = next is not null && ReachesScene();
        _lease = newLease;
        oldLease?.Dispose();
    }

    // The applied theme was found while the control was in a scene (so losing it on unmount is not a theme change).
    private bool _resolvedInScene;
    // Visual, logical or templated ancestry up to a scene.
    private bool ReachesScene()
    {
        IDrawingElement? node = _target;
        while (node is not null)
        {
            if (node is DrawingScene) return true;
            node = node.VisualParent ?? (node as DrawingElement)?.LogicalParent ?? (node as DrawingElement)?.TemplatedParent;
        }
        return false;
    }

    private bool TryFindImplicitTheme(out object? resource)
    {
        var key = _target.StyleKey;
        var variant = _target.ActualThemeVariant.Key;
        if (_target.ExistingResources is { } dictionary)
        {
            if (dictionary.TryGetThemeDictionary(variant, out var themed) &&
                themed.TryFindResource(key, out resource)) return true;
            if (dictionary.TryGetThemeDictionary("default", out var fallback) &&
                fallback.TryFindResource(key, out resource)) return true;
            if (dictionary.TryGetValue(key, out resource)) return true;
            var mergedList = dictionary.ExistingMergedDictionaries;
            for (var i = mergedList.Count - 1; i >= 0; i--)
            {
                var merged = mergedList[i];
                if (!_target.ThemeResourceScopes.Contains(merged) && merged.TryFindResource(key, variant, out resource)) return true;
            }
        }
        var parent = _target.LogicalParent ?? _target.TemplatedParent;
        if (parent is not null) return parent.TryFindResource(key, variant, out resource);
        resource = null;
        return false;
    }

    private bool FindImplicitTheme(out object? resource)
    {
        var key = _target.StyleKey;
        var variant = _target.ActualThemeVariant.Key;
        var sameScope = !_lookupDirty && _canCacheLookup && key == _lookupStyleKey && LookupScopeUnchanged();
        if (sameScope)
        {
            if (Equals(variant, _lookupVariant)) { resource = _implicitResource; return _implicitFound; }
            if (Equals(variant, _alternateVariant))
            {
                (_lookupVariant, _alternateVariant) = (_alternateVariant, _lookupVariant);
                (_implicitResource, _alternateResource) = (_alternateResource, _implicitResource);
                (_implicitFound, _alternateFound) = (_alternateFound, _implicitFound);
                resource = _implicitResource; return _implicitFound;
            }
        }
        var previousVariant = _lookupVariant; var previousResource = _implicitResource; var previousFound = _implicitFound;
        _alternateVariant = _alternateResource = null; _alternateFound = false;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Theme.Lookup", nameof(DrawingControlThemeSession));
        // Clear before lookup, not after: callbacks during resolution may invalidate
        // the result and request another pass. Failed lookups are never memoized.
        _lookupDirty = false;
        try
        {
            var found = TryFindImplicitTheme(out resource);
            if (found && resource is not null and not DrawingControlTheme)
                throw new InvalidOperationException($"Implicit control theme for '{key.Name}' has the wrong type.");
            _implicitFound = found;
            _implicitResource = resource;
            _lookupStyleKey = key;
            _lookupVariant = variant;
            CaptureLookupScope();
            if (sameScope && _canCacheLookup && !_lookupDirty)
            { _alternateVariant = previousVariant; _alternateResource = previousResource; _alternateFound = previousFound; }
            return found;
        }
        catch { _lookupDirty = true; throw; }
    }

    private bool LookupScopeUnchanged()
    {
        IDrawingElement? node = _target;
        foreach (var previous in _lookupScope)
        {
            if (!ReferenceEquals(previous.Element, node)) return false;
            var dictionary = DrawingResourceSubscriptions.GetExistingResources(node!);
            if (!ReferenceEquals(previous.Resources, dictionary)) return false;
            node = node.LogicalParent ?? node.TemplatedParent;
        }
        return node is null;
    }

    private bool ResourceSubscriptionsMatchLookup()
    {
        if (_resourceAncestryDirty || _observesImplicitResources != true) return false;
        // Subscriptions cover the existing dictionaries of the lookup scope, in order.
        var subscribed = 0;
        foreach (var (_, resources) in _lookupScope)
        {
            if (resources is null) continue;
            if (subscribed >= _resources.Count || !ReferenceEquals(_resources[subscribed], resources)) return false;
            subscribed++;
        }
        return subscribed == _resources.Count;
    }

    private static bool UsesDefaultResourceLookup(Type type)
    {
        if (type.Assembly == typeof(DrawingElement).Assembly) return true;
        return DefaultLookupTypes.GetOrAdd(type,
            static candidate => DrawingElement.UsesDefaultResourceMember(candidate, nameof(IDrawingElement.TryFindResource)));
    }

    private void CaptureLookupScope()
    {
        if (_canCacheLookup && LookupScopeUnchanged()) return;
        _lookupScope.Clear();
        _canCacheLookup = false;
        IDrawingElement? node = _target;
        while (node is DrawingElement)
        {
            // Only the immediate parent's TryFindResource is dispatched through
            // the interface; the standard implementation walks outer dictionaries.
            // A custom immediate parent may replace that lookup, so keep it live.
            if (_lookupScope.Count == 1 && !UsesDefaultResourceLookup(node.GetType()))
            { _lookupScope.Clear(); return; }
            // Foreign resource hosts keep the uncached interface path. Guard
            // malformed cycles without allocating a visited set on stable paths.
            foreach (var previous in _lookupScope)
                if (ReferenceEquals(previous.Element, node)) { _lookupScope.Clear(); return; }
            _lookupScope.Add((node, DrawingResourceSubscriptions.GetExistingResources(node)));
            node = node.LogicalParent ?? node.TemplatedParent;
        }
        _canCacheLookup = node is null;
        if (!_canCacheLookup) _lookupScope.Clear();
    }

    private void ClearLookup()
    {
        _lookupScope.Clear();
        _canCacheLookup = false;
        _lookupDirty = true;
        _implicitFound = false;
        _implicitResource = _lookupVariant = null;
        _alternateVariant = _alternateResource = null; _alternateFound = false;
        _lookupStyleKey = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DrawingStyleUpdateBatch.Forget(this);
        _target.AncestryChanged -= AncestryChanged;
        foreach (var dictionary in _resources) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
        _resources.Clear();
        ClearLookup();
        _lease?.Dispose();
        _lease = null;
        _current = null;
    }
}
