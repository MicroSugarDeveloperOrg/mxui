using System.Collections.Specialized;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

internal sealed class DrawingPageScope : IDisposable
{
    private readonly DrawingScene _scene;
    private DrawingStyleScope[] _scopes = Array.Empty<DrawingStyleScope>();
    private readonly DrawingResourceDictionary _resources = new();
    private readonly List<IDisposable> _leases = new();
    private readonly object _themeToken = new();
    private bool _disposed, _refreshingStyles, _stylesPending;
    internal DrawingPageScope(DrawingScene scene, bool hasApplicationScope)
    {
        _scene = scene;
        // Application fallback is inserted at index zero; page resources follow it.
        scene.Resources.MergedDictionaries.Insert(hasApplicationScope ? 1 : 0, _resources);
    }
    internal void SetScopes(IReadOnlyList<DrawingStyleScope> scopes)
    {
        if (_disposed || _scopes.SequenceEqual(scopes)) return;
        var previous = _scopes;
        foreach (var scope in _scopes) { scope.Styles.CollectionChanged -= StylesChanged; scope.ThemeChanged -= ThemeChanged; }
        _scopes = scopes.ToArray();
        foreach (var scope in _scopes) { scope.Styles.CollectionChanged += StylesChanged; scope.ThemeChanged += ThemeChanged; }
        try { RefreshStyles(); RefreshTheme(); }
        catch (Exception error)
        {
            // Restore subscriptions and resources to the last committed page on failed installation.
            foreach (var scope in _scopes) { scope.Styles.CollectionChanged -= StylesChanged; scope.ThemeChanged -= ThemeChanged; }
            _scopes = previous;
            foreach (var scope in _scopes) { scope.Styles.CollectionChanged += StylesChanged; scope.ThemeChanged += ThemeChanged; }
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(RefreshStyles); cleanup.Run(RefreshTheme); cleanup.ThrowIfAny(); throw;
        }
    }
    private void StylesChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshStyles();
    private void ThemeChanged(object? sender, EventArgs e) => RefreshTheme();
    private void RefreshStyles()
    {
        if (_disposed || _scene.IsDisposed) return;
        if (_refreshingStyles) { _stylesPending = true; return; }
        _refreshingStyles = true;
        try
        {
            var remaining = 8;
            do
            {
                _stylesPending = false; RefreshStylesCore();
                if (_disposed || _scene.IsDisposed) return;
            } while (_stylesPending && --remaining > 0);
            if (_stylesPending) throw new InvalidOperationException("Style scope changes did not converge.");
        }
        finally { _refreshingStyles = false; }
    }
    private void RefreshStylesCore()
    {
        if (_disposed || _scene.IsDisposed) return;
        var cleanup = new DrawingNotificationBatch();
        var retired = _leases.ToArray(); _leases.Clear();
        foreach (var lease in retired.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose); cleanup.ThrowIfAny();
        if (_disposed || _scene.IsDisposed) return;
        var scopes = _scopes.ToArray(); var styles = scopes.Select(scope => scope.Styles.ToArray()).ToArray();
        var desired = scopes.SelectMany((scope, index) => styles[index].Select(s => s.Resources)
            .OfType<DrawingResourceDictionary>().Append(scope.Resources)).ToArray();
        var merged = _resources.MergedDictionaries;
        for (var i = 0; i < desired.Length; i++)
        {
            if (i < merged.Count && ReferenceEquals(merged[i], desired[i])) continue;
            var existing = merged.IndexOf(desired[i]);
            if (existing >= 0) merged.RemoveAt(existing);
            merged.Insert(i, desired[i]);
        }
        while (merged.Count > desired.Length) merged.RemoveAt(merged.Count - 1);
        try
        {
            for (var i = 0; i < scopes.Length; i++)
                foreach (var style in styles[i])
                {
                    if (_disposed || _scene.IsDisposed) return;
                    var lease = style.Attach(_scene, applicationScope: true, scopeDepth: i + 1);
                    if (_disposed || _scene.IsDisposed) { lease.Dispose(); return; }
                    _leases.Add(lease);
                }
        }
        catch (Exception error)
        {
            cleanup.Run(() => throw error);
            var failed = _leases.ToArray(); _leases.Clear();
            foreach (var lease in failed.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw;
        }
    }
    private void RefreshTheme()
    {
        if (_disposed || _scene.IsDisposed) return;
        var requested = _scopes.Select(s => s.RequestedThemeVariant).LastOrDefault(v => !v.Equals(MicroSugar.Mxui.ThemeVariant.Default));
        if (requested is null) _scene.ClearValueFromProvider(DrawingElement.ThemeVariantProperty, _themeToken);
        else _scene.SetValueFromProvider(DrawingElement.ThemeVariantProperty, requested.Key, BindableValuePriority.Style, _themeToken);
        _scene.RefreshNativeHostThemes();
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var scope in _scopes) { scope.Styles.CollectionChanged -= StylesChanged; scope.ThemeChanged -= ThemeChanged; }
        var cleanup = new DrawingNotificationBatch();
        var retired = _leases.ToArray(); _leases.Clear();
        foreach (var lease in retired.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose); _scopes = Array.Empty<DrawingStyleScope>();
        cleanup.Run(() => _scene.Resources.MergedDictionaries.Remove(_resources));
        cleanup.Run(() => _resources.MergedDictionaries.Clear());
        if (!_scene.IsDisposed) cleanup.Run(() => _scene.ClearValueFromProvider(DrawingElement.ThemeVariantProperty, _themeToken));
        cleanup.ThrowIfAny();
    }
}
