namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrow declaration dictionaries and ancestors for one generated tree; never clone resource values.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class DrawingTemplateResources
{
    public static T Build<T>(IDrawingElement declaration, Func<DrawingResourceDictionary, T> factory)
        where T : IDrawingElement
        => BuildCore((declaration ?? throw new ArgumentNullException(nameof(declaration))).Resources, declaration, declaration, factory);

    public static T Build<T>(View declaration, Func<DrawingResourceDictionary, T> factory) where T : IDrawingElement
        => BuildCore((declaration ?? throw new ArgumentNullException(nameof(declaration))).Resources, null, null, factory, declaration);

    public static T Build<T>(DrawingResourceDictionary declaration, IDrawingElement? consumer,
        Func<DrawingResourceDictionary, T> factory) where T : IDrawingElement
        => BuildCore(declaration, null, consumer, factory);

    private static T BuildCore<T>(DrawingResourceDictionary declaration, IDrawingElement? owner,
        IDrawingElement? consumer, Func<DrawingResourceDictionary, T> factory, View? nativeOwner = null) where T : IDrawingElement
    {
        if (declaration is null) throw new ArgumentNullException(nameof(declaration));
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        var scope = new BorrowedScope(declaration, owner, consumer, nativeOwner);
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Template.Resources.Build", nameof(DrawingTemplateResources));
        IDrawingElement? candidate = null;
        try
        {
            using var styles = DrawingStyles.BeginUpdate();
            scope.Refresh();
            T root;
            using (Rendering.RenderPerformanceDiagnostics.Begin("Template.Resources.Factory", nameof(DrawingTemplateResources)))
                root = factory(scope.Resources);
            if (root is null || root.IsDisposed || root is IDrawingRoot || root.VisualParent is not null ||
                root.LogicalParent is not null || root.TemplatedParent is not null ||
                ReferenceEquals(root, owner) || ReferenceEquals(root, consumer))
                throw new InvalidOperationException("A template factory must create a fresh, detached non-root element.");
            candidate = root;
            scope.Attach(root);
            return root;
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => throw error);
            cleanup.Run(scope.Dispose);
            if (candidate is not null) cleanup.Run(() => DrawingTemplatedControl.DisposeGeneratedContent(candidate));
            cleanup.ThrowIfAny(); throw;
        }
    }

    private sealed class BorrowedScope : IDisposable
    {
        private readonly DrawingResourceDictionary _declaration;
        private readonly IDrawingElement? _owner, _consumer;
        private readonly View? _nativeOwner;
        private readonly List<MxObject> _nativeAncestors = new();
        private List<(IDrawingElement Element, DrawingResourceDictionary? Resources, bool IsDisposed)>? _ownerChain;
        private bool _ownerScopeCurrent;
        private IDrawingElement? _root;
        private bool _disposed, _refreshing, _dirty;
        internal DrawingResourceDictionary Resources { get; } = new();
        internal BorrowedScope(DrawingResourceDictionary declaration, IDrawingElement? owner, IDrawingElement? consumer, View? nativeOwner)
        { _declaration = declaration; _owner = owner; _consumer = consumer; _nativeOwner = nativeOwner; }
        // Runs for every resourced ancestor on each rebuild of a consumer-resolved scope, over the whole merged graph:
        // plain loops and one reused visited set, so the search itself never allocates.
        [ThreadStatic] private static HashSet<DrawingResourceDictionary>? _visited;
        private static bool Contains(DrawingResourceDictionary root, DrawingResourceDictionary sought,
            HashSet<DrawingResourceDictionary> visited)
        {
            if (ReferenceEquals(root, sought)) return true;
            if (!visited.Add(root)) return false;
            var merged = root.ExistingMergedDictionaries;
            for (var i = 0; i < merged.Count; i++)
                if (Contains(merged[i], sought, visited)) return true;
            if (root.HasThemeDictionaries)
                foreach (var child in root.ExistingThemeDictionaries)
                    if (Contains(child, sought, visited)) return true;
            return false;
        }
        internal void Refresh()
        {
            if (_disposed) return;
            if (_refreshing) { _dirty = true; return; }
            _refreshing = true;
            try
            {
                var passes = 0;
                do
                {
                    _dirty = false; RefreshCore();
                    if (++passes > 16 && _dirty) throw new InvalidOperationException("Template resources did not settle after 16 passes.");
                } while (_dirty && !_disposed);
            }
            finally { _refreshing = false; }
        }
        private void RefreshCore()
        {
            using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Template.Resources.Refresh", nameof(DrawingTemplateResources));
            // Values remain borrowed/live. Only skip rebuilding an identical
            // declaration ancestry; consumer-resolved and native scopes retain
            // their ordinary discovery and notification paths.
            if (_ownerScopeCurrent && OwnerScopeUnchanged()) return;
            using var rebuilding = Rendering.RenderPerformanceDiagnostics.Begin("Template.Resources.Rebuild", nameof(DrawingTemplateResources));            _ownerScopeCurrent = false;
            _ownerChain?.Clear();
            var owner = _owner;
            if (owner is null)
            {
                var visited = _visited ??= new HashSet<DrawingResourceDictionary>();
                try
                {
                    for (var node = _consumer; node is not null; node = node.LogicalParent ?? node.TemplatedParent)
                    {
                        if (DrawingResourceSubscriptions.GetExistingResources(node) is not { } nodeResources) continue;
                        visited.Clear();
                        if (Contains(nodeResources, _declaration, visited)) { owner = node; break; }
                    }
                }
                finally { visited.Clear(); } // Holds no dictionary beyond the search.
            }
            var dictionaries = new List<DrawingResourceDictionary>();
            foreach (var ancestor in _nativeAncestors) { ancestor.ParentChanged -= Changed; ancestor.Disposed -= Changed; }
            _nativeAncestors.Clear();
            if (_nativeOwner is not null)
            {
                var nativeSeen = new HashSet<IVirtualView>();
                for (IVirtualView? node = _nativeOwner; node is not null && nativeSeen.Add(node); node = node.Parent)
                {
                    if (node is MxObject mx)
                    {
                        if (mx.IsDisposed) break;
                        _nativeAncestors.Add(mx); mx.ParentChanged += Changed; mx.Disposed += Changed;
                    }
                    if (node is View view) dictionaries.Add(view.Resources);
                }
            }
            for (var node = owner; node is not null; node = node.LogicalParent ?? node.TemplatedParent)
            {
                var resources = DrawingResourceSubscriptions.GetExistingResources(node);
                if (!node.IsDisposed && resources is not null) dictionaries.Add(resources);
                if (_owner is not null && _nativeOwner is null) (_ownerChain ??= new()).Add((node, resources, node.IsDisposed));
            }
            dictionaries.Reverse();
            if (_nativeOwner is not null && MxuiApplication.IsInitialized)
            {
                var application = MxuiApplication.SharedApplication;
                dictionaries.InsertRange(0, application.Styles.Select(style => style.Resources)
                    .OfType<DrawingResourceDictionary>().Append(application.Resources));
            }
            if (!ReferenceEquals(owner is null ? null : DrawingResourceSubscriptions.GetExistingResources(owner), _declaration))
                dictionaries.Add(_declaration);
            var desiredList = new List<DrawingResourceDictionary>(dictionaries.Count);
            foreach (var dictionary in dictionaries)
                if (!desiredList.Contains(dictionary)) desiredList.Add(dictionary);
            var merged = Resources.MergedDictionaries;
            if (merged.Count == desiredList.Count)
            {
                var same = true;
                for (var i = 0; i < merged.Count; i++)
                    if (!ReferenceEquals(merged[i], desiredList[i])) { same = false; break; }
                if (same) { _ownerScopeCurrent = true; return; }
            }
            var desired = desiredList.ToArray();
            try
            {
                if (!_disposed) Resources.ReplaceMergedScope(desired);
                _ownerScopeCurrent = !_disposed;
                if (_ownerScopeCurrent && _owner is not null && !OwnerScopeUnchanged()) _dirty = true;
            }
            finally { if (_disposed) merged.Clear(); }
        }
        private bool OwnerScopeUnchanged()
        {
            if (_ownerChain is null || _owner is null || _nativeOwner is not null) return false;
            IDrawingElement? node = _owner;
            for (var index = 0; index < _ownerChain.Count; index++)
            {
                var previous = _ownerChain[index];
                if (node is null || node.IsDisposed != previous.IsDisposed || !ReferenceEquals(previous.Element, node) ||
                    !ReferenceEquals(previous.Resources, DrawingResourceSubscriptions.GetExistingResources(node))) return false;
                node = node.LogicalParent ?? node.TemplatedParent;
            }
            return node is null;
        }
        internal void Attach(IDrawingElement root)
        {
            _root = root;
            root.Disposed += Disposed;
            if (_owner is not null) _owner.AncestryChanged += Changed;
            if (_consumer is not null && !ReferenceEquals(_owner, _consumer)) _consumer.AncestryChanged += Changed;
        }
        private void Changed(object? sender, EventArgs e) => Refresh();
        private void Disposed(object? sender, EventArgs e) => Dispose();
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            if (_owner is not null) _owner.AncestryChanged -= Changed;
            if (_consumer is not null) _consumer.AncestryChanged -= Changed;
            foreach (var ancestor in _nativeAncestors) { ancestor.ParentChanged -= Changed; ancestor.Disposed -= Changed; }
            _nativeAncestors.Clear();
            _ownerChain?.Clear(); _ownerScopeCurrent = false;
            var root = _root;
            _root = null;
            var cleanup = new DrawingNotificationBatch();
            if (root is not null) { root.Disposed -= Disposed; cleanup.Run(() => root.Resources.MergedDictionaries.Remove(Resources)); }
            cleanup.Run(Resources.MergedDictionaries.Clear);
            cleanup.ThrowIfAny();
        }
    }
}
