using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Wasm;

internal sealed class WasmDragSource : IDisposable
{
    private readonly SystemDragSourceSession _session;
    private readonly Func<double, double, int, string?> _prepare;
    private readonly Func<bool> _started;
    private readonly Action<bool> _ended;
    private int _handle;
    internal WasmDragSource(JSObject view, ISystemDragSource source)
    {
        _session = new(source); _prepare = Prepare; _started = _session.Start; _ended = copy => _session.Complete(copy ? DragEffect.Copy : DragEffect.None, !copy);
        _handle = Bind(view, new WeakReference<WasmDragSource>(this));
    }

    private static int Bind(JSObject view, WeakReference<WasmDragSource> weak) =>
        DomDragDropInterop.BindDragSource(view,
            (x, y, keys) => weak.TryGetTarget(out var source) ? source._prepare(x, y, keys) : null,
            () => weak.TryGetTarget(out var source) && source._started(),
            copy => { if (weak.TryGetTarget(out var source)) source._ended(copy); });

    ~WasmDragSource()
    {
        if (_handle != 0)
            ThreadPool.UnsafeQueueUserWorkItem(static handle => DomDragDropInterop.UnbindDragSource(handle), _handle, false);
    }
    private string? Prepare(double x, double y, int modifiers)
    {
        if (!_session.Prepare(new(x, y), modifiers < 0 ? null : (ModifierKeys)modifiers) || _session.Request is not { } request) return null;
        try
        {
        using var buffer = new System.IO.MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject(); json.WriteStartObject("formats");
            foreach (var format in request.Data.Formats) json.WriteBase64String(format, request.Data.GetBytes(format)!);
            json.WriteEndObject();
            if (request.Files is { } files)
            {
                // Browser dragstart requires ready synchronous File objects. Staging
                // is already local VFS data; never read a native/GPU surface here.
                if (files.Files.Sum(file => file.Length) > DataTransferPackage.MaximumBytes) throw new InvalidOperationException("Browser file drag exceeds its 16 MiB budget.");
                json.WriteStartArray("files");
                foreach (var file in files.Files)
                { json.WriteStartObject(); json.WriteString("name", file.Name); json.WriteString("type", file.ContentType ?? "application/octet-stream"); json.WriteBase64String("bytes", System.IO.File.ReadAllBytes(file.Path)); json.WriteEndObject(); }
                json.WriteEndArray();
            }
            json.WriteStartObject("preview"); json.WriteString("label", request.Preview.Label);
            static string Color(Media.Color c) => $"rgba({c.R},{c.G},{c.B},{(c.A / 255d).ToString(System.Globalization.CultureInfo.InvariantCulture)})";
            json.WriteString("foreground", Color(request.Preview.Foreground)); json.WriteString("background", Color(request.Preview.Background)); json.WriteString("border", Color(request.Preview.Border));
            if (request.Preview.GetImage() is { } image) { json.WriteNumber("width", image.PixelWidth); json.WriteNumber("height", image.PixelHeight); json.WriteBase64String("pixels", image.Rgba32); }
            json.WriteEndObject(); json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
        }
        catch { _session.Complete(DragEffect.None, true); return null; }
    }
    public void Dispose()
    {
        GC.SuppressFinalize(this);
        var handle = _handle; _handle = 0;
        try { if (handle != 0) DomDragDropInterop.UnbindDragSource(handle); }
        finally { _session.Dispose(); }
    }
}
