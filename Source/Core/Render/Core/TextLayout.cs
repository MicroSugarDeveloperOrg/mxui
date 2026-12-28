using System.Threading;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Immutable measured text plus an optional backend-owned native layout resource. Concrete backends
/// create instances; callers must dispose them. A layout belongs to the backend/generation that created it.
/// </summary>
public abstract class TextLayout : IDisposable
{
    private int _disposed;
    private readonly int _layoutThread = Environment.CurrentManagedThreadId;
    private ITextGeometry? _geometryView;
    internal Func<bool>? GeometryIsCurrent { get; set; }
    internal TextLayoutScope? Scope { get; set; }

    /// <summary>False once this layout is disposed, or the backend, device or scale it was shaped for has changed:
    /// create it again. It never throws and its cost is constant. True does not mean that any drawing context accepts the
    /// layout; a layout still belongs to the surface that created it.</summary>
    public bool IsCurrent => !IsDisposed && GeometryIsCurrent?.Invoke() != false && Scope?.IsCurrent != false && IsSurfaceCurrent;
    /// <summary>Returns false after the shaping surface becomes invalid. Must not throw.</summary>
    protected virtual bool IsSurfaceCurrent => true;

    /// <summary>Borrow geometry until disposal or backend invalidation. Legacy layouts return false.</summary>
    public bool TryGetGeometry(out ITextGeometry? geometry)
    {
        VerifyGeometryAccess();
        if (_geometryView is null && CreateGeometryCore() is { } native)
            _geometryView = new BorrowedTextGeometry(this, native);
        geometry = _geometryView;
        return geometry is not null;
    }

    protected virtual ITextGeometry? CreateGeometryCore() => null;
    protected virtual void ValidateGeometryGeneration() { }
    /// <summary>Throws on disposal, cross-thread access or an obsolete layout generation.</summary>
    protected internal void VerifyGeometryAccess()
    {
        ThrowIfDisposed();
        if (_layoutThread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Text geometry belongs to the layout thread.");
        if (GeometryIsCurrent?.Invoke() == false) throw new InvalidOperationException("The layout generation changed.");
        ValidateGeometryGeneration();
    }

    protected TextLayout(TextLayoutRequest request, TextLayoutMetrics metrics)
    {
        Request = request ?? throw new ArgumentNullException(nameof(request));
        Metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        ValidateTextRanges(request, metrics);
    }

    public TextLayoutRequest Request { get; }
    public TextLayoutMetrics Metrics { get; }
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        DisposeCore();
        GC.SuppressFinalize(this);
    }

    /// <summary>Allows drawing adapters to reject a layout used after release.</summary>
    protected void ThrowIfDisposed()
    {
        if (IsDisposed) throw new ObjectDisposedException(GetType().FullName);
    }

    protected abstract void DisposeCore();

    private static void ValidateTextRanges(TextLayoutRequest request, TextLayoutMetrics metrics)
    {
        var previousEnd = 0;
        foreach (var line in metrics.Lines)
        {
            int end;
            try { end = checked(line.TextStart + line.TextLength); }
            catch (OverflowException) { throw new ArgumentException("A line text range overflows.", nameof(metrics)); }
            if (line.TextStart < previousEnd || end > request.Text.Length)
                throw new ArgumentException("Line text ranges must be ordered, non-overlapping and inside the request text.", nameof(metrics));
            previousEnd = end;
        }
    }
}
