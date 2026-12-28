using System.Drawing.Drawing2D;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

/// <summary>UI-thread, surface-owned immutable geometry cache. Brushes, transforms and clips
/// remain session state. Native paths are borrowed only for one synchronous drawing primitive.</summary>
internal sealed class GdiPathCache : IDisposable
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly int _maximumPaths, _maximumCommands;
    private readonly Dictionary<(DrawingPath Path, DrawingFillRule Rule), LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _lru = new();
    private bool _disposed;
    internal GdiGridStrokeCache GridStrokes { get; } = new();
    internal int Count => _entries.Count;
    internal int CommandCount { get; private set; }
    internal long Creations { get; private set; }
    private sealed record Entry(DrawingPath Path, DrawingFillRule Rule, GraphicsPath Native, System.Drawing.RectangleF[]? Rectangles, double Separation);
    internal GdiPathCache(int maximumPaths = 256, int maximumCommands = 131072)
    {
        if (maximumPaths < 1 || maximumCommands < 1) throw new ArgumentOutOfRangeException(nameof(maximumPaths));
        _maximumPaths = maximumPaths; _maximumCommands = maximumCommands;
    }
    internal readonly struct Lease(GraphicsPath value, bool temporary, System.Drawing.RectangleF[]? rectangles = null, double separation = 0) : IDisposable
    {
        internal GraphicsPath Value => value;
        internal System.Drawing.RectangleF[]? Rectangles => rectangles;
        internal double Separation => separation;
        public void Dispose() { if (temporary) value.Dispose(); }
    }
    internal Lease Acquire(DrawingPath path, DrawingFillRule rule)
    {
        Check();
        var key = (path, rule);
        if (_entries.TryGetValue(key, out var node))
        {
            _lru.Remove(node); _lru.AddLast(node);
            return new(node.Value.Native, false, node.Value.Rectangles, node.Value.Separation);
        }
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Path.Create", nameof(GdiPathCache));
        var native = GdiDrawingSession.CreatePath(path);
        Creations++;
        native.FillMode = rule == DrawingFillRule.EvenOdd ? FillMode.Alternate : FillMode.Winding;
        if (path.Commands.Count > _maximumCommands) return new(native, true);
        try
        {
            while (_entries.Count >= _maximumPaths || CommandCount + path.Commands.Count > _maximumCommands)
            {
                var first = _lru.First!;
                _entries.Remove((first.Value.Path, first.Value.Rule)); _lru.RemoveFirst();
                CommandCount -= first.Value.Path.Commands.Count; first.Value.Native.Dispose();
            }
            var rectangles = RectanglesOf(path);
            node = _lru.AddLast(new Entry(path, rule, native, rectangles, MinimumSeparation(rectangles)));
            _entries.Add(key, node); CommandCount += path.Commands.Count;
            return new(native, false, node.Value.Rectangles, node.Value.Separation);
        }
        catch { native.Dispose(); throw; }
    }
    private static System.Drawing.RectangleF[]? RectanglesOf(DrawingPath path)
    {
        var commands = path.Commands;
        if (commands.Count == 0 || commands.Count > 2560 || commands.Count % 5 != 0) return null;
        for (var i = 0; i < commands.Count; i += 5)
        {
            var a = commands[i]; var b = commands[i + 1]; var c = commands[i + 2]; var d = commands[i + 3];
            if (a.Kind != DrawingPathCommandKind.MoveTo || b.Kind != DrawingPathCommandKind.LineTo ||
                c.Kind != DrawingPathCommandKind.LineTo || d.Kind != DrawingPathCommandKind.LineTo || commands[i + 4].Kind != DrawingPathCommandKind.Close ||
                a.P1.Y != b.P1.Y || b.P1.X != c.P1.X || c.P1.Y != d.P1.Y || d.P1.X != a.P1.X || b.P1.X <= a.P1.X || c.P1.Y <= a.P1.Y) return null;
            var x = (float)a.P1.X; var y = (float)a.P1.Y; var right = (float)c.P1.X; var bottom = (float)c.P1.Y;
            if (x + (right - x) != right || y + (bottom - y) != bottom) return null;
        }
        var result = new System.Drawing.RectangleF[commands.Count / 5];
        for (var i = 0; i < result.Length; i++)
        {
            var a = commands[i * 5].P1; var c = commands[i * 5 + 2].P1;
            result[i] = new((float)a.X, (float)a.Y, (float)c.X - (float)a.X, (float)c.Y - (float)a.Y);
        }
        return result;
    }
    private static double MinimumSeparation(System.Drawing.RectangleF[]? rectangles)
    {
        if (rectangles is null) return 0;
        var distance = double.PositiveInfinity;
        for (var i = 0; i < rectangles.Length; i++) for (var j = 0; j < i; j++)
        {
            var a = rectangles[i]; var b = rectangles[j];
            var gap = Math.Max(Math.Max(a.Left - b.Right, b.Left - a.Right), Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
            distance = Math.Min(distance, Math.Max(0, gap));
            if (distance == 0) return 0;
        }
        return distance;
    }
    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("GDI paths must be accessed on their owning UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(GdiPathCache));
    }
    public void Dispose()
    {
        if (_disposed) return;
        Check(); _disposed = true;
        DrawingSessionCleanup.Run(GridStrokes.Dispose, () => DrawingSessionCleanup.DisposeAll(_lru.Select(entry => entry.Native)),
            () => { _entries.Clear(); _lru.Clear(); CommandCount = 0; });
    }
}
