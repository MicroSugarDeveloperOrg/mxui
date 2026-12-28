using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui;

/// <summary>A grid borrows definitions; it never disposes or mutates an external source.</summary>
internal sealed class GridDefinitionObserver<T> : IDisposable where T : BindableObject
{
    private readonly IList<T> source;
    private readonly Action changed;
    private T[] items = [];
    private bool disposed;
    internal GridDefinitionObserver(IList<T> source, Action changed)
    {
        this.source = source; this.changed = changed;
        Refresh();
        if (source is INotifyCollectionChanged observable) observable.CollectionChanged += CollectionChanged;
    }
    internal IReadOnlyList<T> Items => items;
    internal static bool IsValid(IList<T>? source)
    {
        if (source is null || source.Count > 4096) return false;
        var seen = new HashSet<T>(IdentityComparer.Instance);
        foreach (var item in source) if (item is null || !seen.Add(item)) return false;
        return true;
    }
    private sealed class IdentityComparer : IEqualityComparer<T>
    {
        internal static readonly IdentityComparer Instance = new();
        public bool Equals(T? left, T? right) => ReferenceEquals(left, right);
        public int GetHashCode(T value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
    private void Refresh()
    {
        if (!IsValid(source)) throw new ArgumentException("Grid definitions require up to 4096 non-null, distinct items.");
        var next = source.ToArray();
        foreach (var item in items) item.PropertyChanged -= ItemChanged;
        items = next;
        foreach (var item in items) item.PropertyChanged += ItemChanged;
    }
    private void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
    { if (!disposed) { Refresh(); changed(); } }
    private void ItemChanged(object? sender, PropertyChangedEventArgs args) { if (!disposed) changed(); }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (source is INotifyCollectionChanged observable) observable.CollectionChanged -= CollectionChanged;
        foreach (var item in items) item.PropertyChanged -= ItemChanged;
        items = [];
    }
}
