using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>AOT-safe navigation using explicit factories. Factory pages are owned here;
/// application-assigned Content remains borrowed. Retained journal pages use bounded LRU eviction.</summary>
public partial class DrawingNavigationView : DrawingTransitionContentControl, IDrawingNavigationHost, IDrawingSemanticElement
{
    private sealed record Route(Func<object?, IDrawingElement> Factory, DrawingPageCacheMode CacheMode);
    private sealed class Entry(string route, object? parameter, Route registration)
    {
        internal readonly string Route = route;
        internal readonly object? Parameter = parameter;
        internal readonly Route Registration = registration;
        internal IDrawingElement? Page;
        internal long LastUsed;
    }
    private readonly Dictionary<string, Route> _routes = new(StringComparer.Ordinal);
    private readonly List<Entry> _journal = new();
    private readonly HashSet<IDrawingElement> _owned = new();
    private int _index = -1;
    private bool _navigating;
    private long _clock;
    public string? CurrentRoute => _index >= 0 ? _journal[_index].Route : null;
    public object? CurrentParameter => _index >= 0 ? _journal[_index].Parameter : null;
    public bool CanGoBack => _index > 0;
    public bool CanGoForward => _index >= 0 && _index + 1 < _journal.Count;
    public int CachedPageCount => _journal.Count(entry => entry.Page is not null);
    /// <summary>Maximum retained pages, including the current page. Current content is never evicted.</summary>
    public static readonly BindableProperty<DrawingNavigationView, int> CacheLimitProperty =
        BindableProperty<DrawingNavigationView, int>.Create(nameof(CacheLimit), 8,
            validateValue: static (navigation, value) => { navigation.ThrowIfUnavailable(); return value >= 1; },
            propertyChanged: static (navigation, _, _) =>
            {
                navigation._navigating = true;
                try { navigation.TrimCache(); } finally { navigation._navigating = false; }
            });
    public int CacheLimit
    {
        get => GetValue(CacheLimitProperty);
        set { ThrowIfUnavailable(); SetValue(CacheLimitProperty, value); }
    }
    public event EventHandler<DrawingNavigatingEventArgs>? Navigating;
    public event EventHandler<DrawingNavigatingEventArgs>? Navigated;
    public event EventHandler? HistoryChanged;
    public void Register(string route, Func<object?, IDrawingElement> factory, DrawingPageCacheMode cacheMode = DrawingPageCacheMode.None)
    {
        ThrowIfUnavailable();
        if (string.IsNullOrWhiteSpace(route)) throw new ArgumentException("A route is required.", nameof(route));
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        if (cacheMode is not (DrawingPageCacheMode.None or DrawingPageCacheMode.Retain)) throw new ArgumentOutOfRangeException(nameof(cacheMode));
        _routes[route] = new Route(factory, cacheMode);
    }
    public bool Navigate(string route, object? parameter = null)
    {
        ThrowIfUnavailable();
        return _routes.TryGetValue(route, out var registration) && NavigateEntry(new Entry(route, parameter, registration), _index + 1, DrawingNavigationMode.New);
    }
    public bool GoBack() { ThrowIfUnavailable(); return CanGoBack && NavigateEntry(_journal[_index - 1], _index - 1, DrawingNavigationMode.Back); }
    public bool GoForward() { ThrowIfUnavailable(); return CanGoForward && NavigateEntry(_journal[_index + 1], _index + 1, DrawingNavigationMode.Forward); }
    public bool Refresh() { ThrowIfUnavailable(); return _index >= 0 && NavigateEntry(new Entry(CurrentRoute!, CurrentParameter, _journal[_index].Registration), _index, DrawingNavigationMode.Refresh); }
    private bool NavigateEntry(Entry entry, int index, DrawingNavigationMode mode)
    {
        _navigating = true;
        IDrawingElement? created = null;
        DrawingScene? focusScene = null;
        IDrawingElement? previousFocus = null;
        var old = _index >= 0 ? _journal[_index] : null;
        var args = new DrawingNavigatingEventArgs(entry.Route, entry.Parameter, mode);
        try
        {
            Navigating?.Invoke(this, args);
            if (args.Cancel || IsDisposed) return false;
            var page = entry.Page is { IsDisposed: false } cached ? cached : created = entry.Registration.Factory(entry.Parameter);
            if (page is null || page.IsDisposed || !CanAcceptContent(page) || created is not null && _owned.Contains(created))
                throw new InvalidOperationException("Page factories must return a new, live detached element.");
            if (created is not null) _owned.Add(created);
            if (DrawingTree.GetVisualRoot(this) is DrawingScene scene &&
                (Content is IDrawingElement outgoing && DrawingFocus.IsFocusWithin(outgoing) ||
                 TemplateNameScope?.Find<DrawingButton>("PART_BackButton") is { IsFocused: true }))
            {
                focusScene = scene;
                previousFocus = scene.FocusedElement;
            }
            IsTransitionReversed = mode == DrawingNavigationMode.Back;
            var cleanup = new DrawingNotificationBatch();
            try { Content = page; }
            catch (Exception error) when (ReferenceEquals(Content, page) && ReferenceEquals(page.LogicalParent, this))
            { cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw()); }
            // Lifecycle observers may throw after Content has committed. Never dispose a presented page.
            if (IsDisposed || !ReferenceEquals(Content, page)) return false;
            entry.Page = page; entry.LastUsed = ++_clock; created = null;
            Entry[] discarded = Array.Empty<Entry>();
            if (mode == DrawingNavigationMode.New)
            {
                discarded = _journal.Skip(index).ToArray();
                _journal.RemoveRange(index, _journal.Count - index); _journal.Add(entry);
            }
            else if (mode == DrawingNavigationMode.Refresh) { discarded = new[] { _journal[index] }; _journal[index] = entry; }
            _index = index;
            // Publish journal state before user Dispose callbacks, and still release all retired pages.
            foreach (var retired in discarded) cleanup.Run(() => Retire(retired));
            if (old is not null && !ReferenceEquals(old, entry) && old.Registration.CacheMode == DrawingPageCacheMode.None) cleanup.Run(() => Retire(old));
            cleanup.Run(TrimCache); cleanup.ThrowIfAny();
        }
        finally
        {
            _navigating = false;
            if (created is not null && !ReferenceEquals(Content, created))
            { if (_owned.Remove(created) && !created.IsDisposed) created.Dispose(); }
        }
        RefreshBar();
        if (focusScene is not null && Content is IDrawingElement currentPage &&
            (focusScene.FocusedElement is null || ReferenceEquals(focusScene.FocusedElement, previousFocus)))
            focusScene.FocusFirstIn(currentPage);
        HistoryChanged?.Invoke(this, EventArgs.Empty); Navigated?.Invoke(this, args); return true;
    }
    private void Retire(Entry entry)
    {
        var page = entry.Page;
        if (page is null || ReferenceEquals(Content, page)) return;
        entry.Page = null;
        if (_owned.Remove(page) && !page.IsDisposed && !DeferOutgoingDisposal(page)) page.Dispose();
    }
    private void TrimCache()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var entry in _journal.Where(entry => entry.Page is not null && !ReferenceEquals(entry.Page, Content)).OrderBy(entry => entry.LastUsed).ToArray())
            if (CachedPageCount > CacheLimit) cleanup.Run(() => Retire(entry));
        cleanup.ThrowIfAny();
    }
    public void ClearHistory()
    {
        ThrowIfUnavailable();
        _navigating = true;
        try
        {
            var current = _index >= 0 ? _journal[_index] : null;
            var discarded = _journal.Where(entry => !ReferenceEquals(entry, current)).ToArray();
            _journal.Clear(); if (current is not null) _journal.Add(current); _index = current is null ? -1 : 0;
            var cleanup = new DrawingNotificationBatch(); foreach (var entry in discarded) cleanup.Run(() => Retire(entry)); cleanup.ThrowIfAny();
        }
        finally { _navigating = false; }
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnContentChanged(object? oldContent, object? newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (_navigating || _journal.Count == 0) return;
        // Direct Content assignment starts a borrowed-content session and withdraws the old journal.
        _navigating = true;
        try
        {
            _journal.Clear(); _index = -1;
            var cleanup = new DrawingNotificationBatch();
            foreach (var page in _owned.ToArray()) if (!ReferenceEquals(page, newContent))
            { _owned.Remove(page); cleanup.Run(() => { if (!page.IsDisposed && !DeferOutgoingDisposal(page)) page.Dispose(); }); }
            cleanup.ThrowIfAny();
        }
        finally { _navigating = false; }
        RefreshBar();
        if (!IsDisposed) HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
    private void ThrowIfUnavailable()
    { if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingNavigationView)); if (_navigating) throw new InvalidOperationException("Navigation cannot be reentered."); }
    protected override void OnDispose()
    {
        Navigating = Navigated = null; HistoryChanged = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => Content = null);
        foreach (var page in _owned.ToArray()) cleanup.Run(() => { if (!page.IsDisposed) page.Dispose(); });
        _owned.Clear(); _journal.Clear(); _routes.Clear(); _index = -1;
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
