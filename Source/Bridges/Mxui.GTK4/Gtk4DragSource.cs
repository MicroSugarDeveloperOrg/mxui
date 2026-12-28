using System.Globalization;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK4;

internal sealed class Gtk4DragSource : IDisposable
{
    private readonly Gtk.Widget _view;
    private readonly Gtk.DragSource _drag = Gtk.DragSource.New();
    private readonly SystemDragSourceSession _session;
    private readonly Gtk4OwnedSignals _signals = new();
    private readonly GObject.ReturningSignalHandler<Gtk.DragSource, Gtk.DragSource.PrepareSignalArgs, Gdk.ContentProvider> _prepare;
    private readonly GObject.SignalHandler<Gtk.DragSource, Gtk.DragSource.DragBeginSignalArgs> _begin;
    private readonly GObject.SignalHandler<Gtk.DragSource, Gtk.DragSource.DragEndSignalArgs> _end;
    private readonly GObject.ReturningSignalHandler<Gtk.DragSource, Gtk.DragSource.DragCancelSignalArgs, bool> _cancel;
    private Gdk.ContentProvider? _content;
    private Gdk.Texture? _texture;
    private Gtk.Widget? _preview;
    private Gtk.DragIcon? _icon;
    private Gtk.CssProvider? _css;
    private Gdk.Display? _display;
    private bool _disposed, _canceled, _nativeActive, _detached;
    private GCHandle _keepAlive;
    private FileExportBatch? _files;
    internal Gtk4DragSource(Gtk.Widget view, ISystemDragSource source)
    {
        _view = view; _session = new(source); _drag.Actions = Gdk.DragAction.Copy;
        // Only a running drag keeps this object alive (_keepAlive); the view's controller must not.
        _prepare = _signals.Weak<Gtk.DragSource, Gtk.DragSource.PrepareSignalArgs, Gdk.ContentProvider>(Prepare);
        _begin = _signals.Weak<Gtk.DragSource, Gtk.DragSource.DragBeginSignalArgs>(Begin);
        _end = _signals.Weak<Gtk.DragSource, Gtk.DragSource.DragEndSignalArgs>(End);
        _cancel = _signals.Weak<Gtk.DragSource, Gtk.DragSource.DragCancelSignalArgs, bool>(Cancel);
        _drag.OnPrepare += _prepare; _drag.OnDragBegin += _begin; _drag.OnDragEnd += _end; _drag.OnDragCancel += _cancel;
        view.AddController(_drag);
    }
    private Gdk.ContentProvider Prepare(Gtk.DragSource sender, Gtk.DragSource.PrepareSignalArgs args)
    {
        try
        {
            var scale = GtkViewLayout.GetLogicalToGtkScale(_view);
            if (_disposed || !_session.Prepare(new(args.X / scale, args.Y / scale), Gtk4KeyMap.ToModifiers(sender.GetCurrentEventState())) || _session.Request is not { } request) return null!;
            Clear(); _files = request.Files?.Retain(); _canceled = false; _content = Gtk4ClipboardData.CreateProvider(request.GetNativeData()); return _content!;
        }
        catch { _session.Complete(DragEffect.None, true); Clear(); return null!; }
    }
    private void Begin(Gtk.DragSource sender, Gtk.DragSource.DragBeginSignalArgs args)
    {
        try
        {
            _nativeActive = true; _keepAlive = GCHandle.Alloc(this);
            if (!_session.Start() || _session.Request is not { } request) { sender.DragCancel(); return; }
            if (request.Preview.GetImage() is { } image)
            {
                using var bytes = GLib.Bytes.New(image.Rgba32); using var builder = Gdk.MemoryTextureBuilder.New();
                builder.Width = image.PixelWidth; builder.Height = image.PixelHeight; builder.Stride = (ulong)(image.PixelWidth * 4); builder.Bytes = bytes; builder.Format = Gdk.MemoryFormat.R8g8b8a8;
                _texture = builder.Build(); sender.SetIcon(_texture, 0, 0); return;
            }
            var label = Gtk.Label.New(request.Preview.Label); label.SetMarginStart(10); label.SetMarginEnd(10); label.SetMarginTop(8); label.SetMarginBottom(8); label.SetMaxWidthChars(32); label.SetEllipsize(Pango.EllipsizeMode.End);
            var frame = Gtk.Frame.New(null); frame.Child = label; _preview = frame;
            var name = "mxui-drag-" + Guid.NewGuid().ToString("N"); frame.AddCssClass(name);
            static string Color(Media.Color c) => $"rgba({c.R},{c.G},{c.B},{(c.A / 255d).ToString(CultureInfo.InvariantCulture)})";
            _css = Gtk.CssProvider.New(); _css.LoadFromString($".{name} {{ background-color:{Color(request.Preview.Background)};color:{Color(request.Preview.Foreground)};border:1px solid {Color(request.Preview.Border)}; }}");
            _display = _view.GetDisplay(); Gtk.StyleContext.AddProviderForDisplay(_display, _css, 800);
            _icon = Gtk.DragIcon.GetForDrag(args.Drag); _icon.Child = frame;
        }
        catch { _canceled = true; sender.DragCancel(); }
    }
    private bool Cancel(Gtk.DragSource sender, Gtk.DragSource.DragCancelSignalArgs args) { _canceled = true; return false; }
    private void End(Gtk.DragSource sender, Gtk.DragSource.DragEndSignalArgs args)
    {
        _nativeActive = false;
        var effect = !_canceled && args.Drag.GetSelectedAction() == Gdk.DragAction.Copy ? DragEffect.Copy : DragEffect.None;
        var canceled = _canceled; Clear();
        if (_disposed) Detach();
        if (_keepAlive.IsAllocated) _keepAlive.Free();
        _session.Complete(effect, canceled);
    }
    private void Clear()
    {
        if (_icon is not null) { _icon.Child = null; _icon.Dispose(); _icon = null; }
        if (_css is not null && _display is not null) Gtk.StyleContext.RemoveProviderForDisplay(_display, _css);
        _css?.Dispose(); _css = null; _display = null;
        _preview?.Dispose(); _preview = null; _texture?.Dispose(); _texture = null; _content?.Dispose(); _content = null;
        _files?.Dispose(); _files = null;
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _session.Dispose(); _drag.DragCancel();
        if (!_nativeActive) { Clear(); Detach(); }
    }
    private void Detach()
    {
        if (_detached) return; _detached = true;
        _drag.OnPrepare -= _prepare; _drag.OnDragBegin -= _begin; _drag.OnDragEnd -= _end; _drag.OnDragCancel -= _cancel;
        _view.RemoveController(_drag); _drag.Dispose();
    }
}
