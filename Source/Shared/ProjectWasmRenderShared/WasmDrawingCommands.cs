using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

/// <summary>Bounded geometry/text packets. No JSON, reflection, or per-operation interop/arrays.</summary>
internal sealed class WasmDrawingCommands : IDisposable
{
    internal const int MaximumPacketLength = 8192;
    private readonly JSObject _session;
    private double[] _buffer = ArrayPool<double>.Shared.Rent(1024);
    private int _count;
    private List<WasmTextLayoutCache.Entry>? _layouts;
    private Dictionary<WasmTextLayoutCache.Entry, int>? _layoutIndexes;
    internal WasmDrawingCommands(JSObject session) => _session = session;
    internal void Add(int operation, ReadOnlySpan<double> values)
    {
        var packet = Reserve(operation, values.Length);
        values.CopyTo(packet);
    }
    internal void Path(int operation, ReadOnlySpan<double> path, ReadOnlySpan<double> arguments)
    {
        var packet = Reserve(operation, arguments.Length + path.Length);
        arguments.CopyTo(packet); path.CopyTo(packet.Slice(arguments.Length));
    }
    internal void Text(WasmTextLayoutCache.Entry layout, double x, double y, Color color)
    {
        // Reserve first: a full packet flushes and resets its resource indexes.
        var packet = Reserve(9, 4);
        _layouts ??= new(); _layoutIndexes ??= new();
        if (!_layoutIndexes.TryGetValue(layout, out var index))
        {
            layout.Retain(); // Cache eviction/control disposal cannot invalidate queued ink.
            index = _layouts.Count; _layouts.Add(layout); _layoutIndexes.Add(layout, index);
        }
        packet[0] = index; packet[1] = x; packet[2] = y; packet[3] = Color(color);
    }
    private Span<double> Reserve(int operation, int length)
    {
        if (length > MaximumPacketLength - 2)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (_count + length + 2 > MaximumPacketLength) Flush();
        if (_count + length + 2 > _buffer.Length)
        {
            var next = ArrayPool<double>.Shared.Rent(Math.Max(_buffer.Length * 2, _count + length + 2));
            _buffer.AsSpan(0, _count).CopyTo(next);
            ArrayPool<double>.Shared.Return(_buffer); _buffer = next;
        }
        _buffer[_count++] = operation; _buffer[_count++] = length;
        var packet = _buffer.AsSpan(_count, length); _count += length; return packet;
    }
    internal static double Color(Color color)
        => (uint)color.R | (uint)color.G << 8 | (uint)color.B << 16 | (uint)color.A << 24;
    internal void Flush()
    {
        var count = _count; _count = 0; // A failing native packet must never be replayed.
        if (count == 0) return;
        // Inclusive managed/native batch boundary; compare with JS decode and
        // dispatch scopes, never add them to this elapsed duration.
        using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Packet.Submit", "drawing");
        if (_layouts is not { Count: > 0 })
        { WasmDrawingInterop.ExecuteCommands(_session, MemoryMarshal.AsBytes(_buffer.AsSpan(0, count))); return; }
        var native = new JSObject[_layouts.Count];
        for (var index = 0; index < native.Length; index++) native[index] = _layouts[index].Native;
        DrawingSessionCleanup.Run(
            () => WasmDrawingInterop.ExecuteCommandsWithText(_session, MemoryMarshal.AsBytes(_buffer.AsSpan(0, count)), native),
            ReleaseLayouts);
    }
    private void ReleaseLayouts()
    {
        List<Exception>? errors = null;
        if (_layouts is not null)
        {
            foreach (var layout in _layouts)
                try { layout.Release(); } catch (Exception error) { (errors ??= new()).Add(error); }
            _layouts.Clear();
        }
        _layoutIndexes?.Clear();
        if (errors is { Count: 1 }) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors is { Count: > 1 }) throw new AggregateException(errors);
    }
    public void Dispose()
    {
        var buffer = _buffer; _buffer = Array.Empty<double>(); _count = 0;
        try { ReleaseLayouts(); }
        finally { if (buffer.Length > 0) ArrayPool<double>.Shared.Return(buffer); }
    }
}
