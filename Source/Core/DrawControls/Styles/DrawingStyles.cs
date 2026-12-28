using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>An ordered, live collection of XAML or CSS styles and theme packages.</summary>
public sealed class DrawingStyles : DrawingStyleCollection, IDrawingPassiveLayoutStyle
{
    /// <summary>Coalesce theme/selector evaluation during a UI-thread tree update. Nested scopes
    /// flush when the outer scope ends. End the scope before measuring or reading styled values.
    /// Paint-triggered pseudo-state publication is coalesced to the final state.
    /// Resource dictionaries and tree/focus/binding notifications are not delayed.</summary>
    public static IDisposable BeginUpdate() => new DrawingStyleUpdateBatch();

    public DrawingResourceDictionary Resources { get; } = new();
    private readonly DrawingResourceDictionary _packageResources = new();
    public DrawingStyles()
    {
        Resources.MergedDictionaries.Add(_packageResources);
        CollectionChanged += (_, _) => RefreshResources();
    }
    private void RefreshResources()
    {
        var desired = this.Select(style => style.Resources).OfType<DrawingResourceDictionary>().ToArray();
        var dictionaries = _packageResources.MergedDictionaries;
        for (var index = 0; index < desired.Length; index++)
        {
            if (index < dictionaries.Count && ReferenceEquals(dictionaries[index], desired[index])) continue;
            var existing = dictionaries.IndexOf(desired[index]);
            if (existing >= 0) dictionaries.RemoveAt(existing);
            dictionaries.Insert(index, desired[index]);
        }
        while (dictionaries.Count > desired.Length) dictionaries.RemoveAt(dictionaries.Count - 1);
    }
    private void ValidateEntry(IDrawingStyle item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        bool ContainsThis(IDrawingStyle style) => ReferenceEquals(style, this) ||
            style is DrawingStyles styles && styles.Any(ContainsThis);
        if (ContainsThis(item)) throw new ArgumentException("Styles cannot contain a collection cycle.", nameof(item));
    }
    protected override void InsertItem(int index, IDrawingStyle item)
    { ValidateEntry(item); base.InsertItem(index, item); }
    protected override void SetItem(int index, IDrawingStyle item)
    { ValidateEntry(item); base.SetItem(index, item); }
    public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
        => new Attachment(this, root, applicationScope, scopeDepth);

    private sealed class Attachment : IDisposable
    {
        private readonly DrawingStyles _styles;
        private readonly IDrawingElement _root;
        private readonly bool _applicationScope;
        private readonly int _scopeDepth;
        private readonly List<IDisposable> _leases = new();
        private readonly IDisposable _subscription;
        private bool _disposed;
        internal Attachment(DrawingStyles styles, IDrawingElement root, bool applicationScope, int scopeDepth)
        {
            if (root is null) throw new ArgumentNullException(nameof(root));
            if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
            _styles = styles; _root = root; _applicationScope = applicationScope;
            _scopeDepth = scopeDepth;
            if (!applicationScope) root.Resources.MergedDictionaries.Add(styles.Resources);
            root.Disposed += RootDisposed;
            _subscription = new DrawingWeakCollectionSubscription<Attachment>(styles, this,
                static (attachment, sender, args) => attachment.Changed(sender, args));
            try { Refresh(); } catch { Dispose(); throw; }
        }
        private void Changed(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();
        private void RootDisposed(object? sender, EventArgs e) => Dispose();
        private void Refresh()
        {
            var cleanup = new DrawingNotificationBatch();
            foreach (var lease in _leases.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose);
            _leases.Clear();
            cleanup.ThrowIfAny();
            try { foreach (var style in _styles) _leases.Add(style.Attach(_root, _applicationScope, _scopeDepth)); }
            catch
            {
                foreach (var lease in _leases.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose);
                _leases.Clear(); cleanup.ThrowIfAny(); throw;
            }
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true; _subscription.Dispose();
            _root.Disposed -= RootDisposed;
            var cleanup = new DrawingNotificationBatch();
            foreach (var lease in _leases.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose);
            _leases.Clear();
            if (!_applicationScope) cleanup.Run(() => _root.Resources.MergedDictionaries.Remove(_styles.Resources));
            cleanup.ThrowIfAny();
        }
    }
}
