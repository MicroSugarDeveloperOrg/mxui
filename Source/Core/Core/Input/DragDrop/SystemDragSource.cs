using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>Optional native source capability, registered by the existing UseDragDrop.
/// Bind on the UI thread; the lease owns native event subscriptions, not the view.</summary>
public interface ISystemDragSourceProvider
{
    bool IsDragSourceSupported { get; }
    IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source);
}

/// <summary>Selection snapshot contract. Null modifiers mean the platform's native
/// long-press gesture. Implementations must not remove source data on completion.</summary>
public interface ISystemDragSource
{
    SystemDragRequest? PrepareSystemDrag(Point position, ModifierKeys? modifiers);
    void SystemDragStarted(SystemDragRequest request);
    void SystemDragCompleted(SystemDragRequest request, DragEffect effect, bool canceled);
}

/// <summary>Copy-only native transaction. Move is deliberately not advertised:
/// cross-process deletion needs a separate application transaction contract.</summary>
public sealed class SystemDragRequest : IDisposable
{
    public Guid Id { get; } = Guid.NewGuid();
    public DataTransferPackage Data { get; }
    public SystemDragPreview Preview { get; }
    public FileExportBatch? Files { get; }
    public SystemDragRequest(DataTransferPackage data, SystemDragPreview? preview = null, FileExportBatch? files = null)
    {
        Data = data ?? throw new ArgumentNullException(nameof(data));
        if (data.Formats.Count == 0 && files is null) throw new ArgumentException("A drag needs data.", nameof(data));
        Preview = preview ?? new SystemDragPreview(data.GetText() ?? "Copy");
        Files = files?.Retain();
    }
    public DataTransferPackage GetNativeData() => Files is null ? Data : Data.WithUris(Files.Files.Select(file => new Uri(file.Path)));
    public void Dispose() => Files?.Dispose();
}

/// <summary>Owned, renderer-independent preview. Optional RGBA is supplied by the
/// application, never captured from a live GPU surface. Native badges use these colors.</summary>
public sealed class SystemDragPreview
{
    private readonly byte[]? _pixels;
    private readonly int _width, _height;
    public string Label { get; }
    public Color Foreground { get; }
    public Color Background { get; }
    public Color Border { get; }
    public SystemDragPreview(string label, Color? foreground = null, Color? background = null, Color? border = null, ClipboardImage? image = null)
    {
        if (label is null) throw new ArgumentNullException(nameof(label));
        var length = Math.Min(120, label.Length);
        if (length < label.Length && char.IsHighSurrogate(label[length - 1])) length--;
        Label = (length < label.Length ? label.Substring(0, length) + "…" : label).Replace('\r', ' ').Replace('\n', ' ');
        Foreground = foreground ?? Colors.Black; Background = background ?? Colors.White; Border = border ?? Color.FromRgb(128, 128, 128);
        if (image is not null)
        {
            if (image.PixelWidth > 1024 || image.PixelHeight > 1024) throw new ArgumentException("Drag previews are limited to 1024 pixels per axis.", nameof(image));
            _width = image.PixelWidth; _height = image.PixelHeight; _pixels = (byte[])image.Rgba32.Clone();
        }
    }
    public ClipboardImage? GetImage() => _pixels is null ? null : new(_width, _height, (byte[])_pixels.Clone());
}

/// <summary>One binding's transaction state. Native callbacks finish at most once,
/// disposal cancels logically and drops snapshots even when an OS owns a modal loop.</summary>
public sealed class SystemDragSourceSession : IDisposable
{
    private readonly ISystemDragSource _source;
    private bool _disposed;
    public SystemDragRequest? Request { get; private set; }
    public bool IsActive { get; private set; }
    public SystemDragSourceSession(ISystemDragSource source) => _source = source ?? throw new ArgumentNullException(nameof(source));
    public bool Prepare(Point point, ModifierKeys? modifiers)
    {
        if (_disposed || IsActive) return false;
        Request?.Dispose(); Request = null;
        try { Request = _source.PrepareSystemDrag(point, modifiers); return Request is not null; }
        catch { return false; }
    }
    public bool Start()
    {
        if (_disposed || IsActive || Request is not { } request) return false;
        IsActive = true;
        try { _source.SystemDragStarted(request); return !_disposed && IsActive; }
        catch { Complete(DragEffect.None, true); return false; }
    }
    public void Complete(DragEffect effect, bool canceled = false)
    {
        var request = Request; Request = null;
        var active = IsActive; IsActive = false;
        if (request is null) return;
        try { if (active) _source.SystemDragCompleted(request, effect == DragEffect.Copy && !canceled ? DragEffect.Copy : DragEffect.None, canceled); }
        catch { /* Never throw from a native completion callback. */ }
        finally { request.Dispose(); }
    }
    public void Dispose() { if (_disposed) return; _disposed = true; Complete(DragEffect.None, true); }
}

public static class SystemDragSourceExtensions
{
    public static bool CanStartSystemDrag(this IDragDropProvider provider) => provider is ISystemDragSourceProvider { IsDragSourceSupported: true };
    public static IDisposable? BindDragSource(this IDragDropProvider provider, IPlatformView view, ISystemDragSource source)
        => provider is ISystemDragSourceProvider { IsDragSourceSupported: true } native ? native.BindDragSource(view, source) : null;
}
