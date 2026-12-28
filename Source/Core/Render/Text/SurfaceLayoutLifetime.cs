namespace MicroSugar.Mxui.Rendering;

// An identity shared with drawing sessions. Retained layouts never keep the host alive.
/// <summary>Tracks the generation and scale of a surface without retaining a surface passed by reference.</summary>
public sealed class SurfaceLayoutLifetime
{
    private readonly WeakReference<IRenderSurface>? _surface;
    private readonly Func<RenderSurfaceInfo?>? _current;
    private TextLayoutScope? _scope;
    /// <summary>Marks the lifetime as unavailable when its host has been disposed.</summary>
    internal bool IsDisposed { get; set; }

    /// <summary>Permanently retires this surface and invalidates its retained layouts.</summary>
    public void Retire() => IsDisposed = true;

    /// <summary>Tracks the generation and scale of a surface without retaining a surface passed by reference.</summary>
    public SurfaceLayoutLifetime(IRenderSurface surface) => _surface = new(surface);
    /// <summary>For a drawing feature that borrows its host's surface state. Null means the surface is gone.</summary>
    public SurfaceLayoutLifetime(Func<RenderSurfaceInfo?> current) => _current = current;

    /// <summary>Returns the current surface description when available.</summary>
    public RenderSurfaceInfo? Info => IsDisposed ? null : _current is not null ? _current()
        : _surface!.TryGetTarget(out var current) ? current.Info : null;

    /// <summary>The scope shared by all layouts shaped for the current surface state.</summary>
    internal TextLayoutScope Scope
    {
        get
        {
            var info = Info ?? throw new InvalidOperationException("The text layout surface is no longer available.");
            return _scope is { } scope && scope.Matches(info) ? scope : _scope = new TextLayoutScope(info, () => Info);
        }
    }

    /// <summary>Throws on stale or incompatible layout access.</summary>
    public void Validate(long generation)
    {
        if (Info is not { } current || generation != current.Generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
    }
}

// Forward queries to the native layout without needing a live drawing session.
internal abstract class SurfaceTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics,
    object owner, long generation) : TextLayout(request, metrics)
{
    protected readonly object _owner = owner;
    protected readonly long _generation = generation;
    private readonly RenderSurfaceInfo? _shapedFor = (owner as SurfaceLayoutLifetime)?.Info;

    internal abstract TextHitTestResult HitTestText(object owner, long generation, Point point);
    internal abstract Rect GetCaretBounds(object owner, long generation, TextCaretPosition position);
    internal abstract IReadOnlyList<Rect> GetTextRangeBounds(object owner, long generation, int start, int length);

    protected override bool IsSurfaceCurrent => _owner is not SurfaceLayoutLifetime lifetime ||
        lifetime.Info is { } live && live.Generation == _generation &&
        (_shapedFor is null || live.ScaleX == _shapedFor.ScaleX && live.ScaleY == _shapedFor.ScaleY);

    protected override ITextGeometry CreateGeometryCore() => new NativeGeometry(this);
    protected override void ValidateGeometryGeneration()
    {
        if (_owner is SurfaceLayoutLifetime lifetime) lifetime.Validate(_generation);
    }

    private sealed class NativeGeometry(SurfaceTextLayout layout) : ITextGeometry
    {
        public TextHitTestResult HitTestPoint(Point point) =>
            layout.HitTestText(layout._owner, layout._generation, point);
        public Rect HitTestTextPosition(TextCaretPosition position) =>
            layout.GetCaretBounds(layout._owner, layout._generation, position);
        public IReadOnlyList<Rect> HitTestTextRange(int start, int length) =>
            layout.GetTextRangeBounds(layout._owner, layout._generation, start, length);
    }
}

internal sealed class SnapshotLayoutProvider(Func<TextLayoutRequest, TextLayout> shape, Typography.IFontCoverage? coverage = null)
    : ITextLayoutProvider, Typography.IFontCoverageSource
{
    public Typography.IFontCoverage? FontCoverage => coverage;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Text measurement belongs to the layout thread.");
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(shape, request) : shape(request);
    }

    public ITextFormatter CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));
}
