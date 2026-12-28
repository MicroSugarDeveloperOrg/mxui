using System.Globalization;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK;

internal sealed class GtkDragSource : IDisposable
{
    private readonly Native.Gtk.Widget _view;
    private readonly Native.Gdk.EventSignal _press, _move, _release;
    private readonly SystemDragSourceSession _session;
    private Point _origin;
    private string[] _formats = Array.Empty<string>();
    private IntPtr _context;
    private UIntPtr _get, _begin, _end, _failure, _destroy;
    private Native.Gtk.Widget? _preview;
    private Native.CssProvider? _css;
    private bool _disposed, _failed, _nativeActive, _detached;
    private GCHandle _keepAlive;
    private FileExportBatch? _files;
    private DataTransferPackage _nativeData = DataTransferPackage.Empty;
    internal GtkDragSource(Native.Gtk.Widget view, ISystemDragSource source)
    {
        Native.GtkThread.Initialize();
        _view = view; _session = new(source);
        Native.Abi.gtk_widget_add_events(view.Handle, (int)(Native.Gdk.EventMask.ButtonPressMask | Native.Gdk.EventMask.ButtonReleaseMask | Native.Gdk.EventMask.PointerMotionMask));
        _press = new(view.Handle, "button-press-event", e => { Press(new Native.Gdk.PointerEvent(e)); return false; });
        _move = new(view.Handle, "motion-notify-event", e => { Move(new Native.Gdk.PointerEvent(e)); return false; });
        _release = new(view.Handle, "button-release-event", _ => { if (!_session.IsActive) _session.Complete(DragEffect.None); return false; });
        ConnectDragSignals(view.Handle, new WeakReference<GtkDragSource>(this));
    }

    // Only an active drag needs the strong _keepAlive handle.
    private void ConnectDragSignals(IntPtr widget, WeakReference<GtkDragSource> weak)
    {
        _get = Native.DragSignals.Get(widget, (context, selection, info, time) =>
        {
            if (weak.TryGetTarget(out var source)) source.Get(context, selection, info, time);
        });
        _begin = Native.Callbacks.ConnectWithArgument(widget, "drag-begin",
            new Native.Callbacks.Operation((_, context) => { if (weak.TryGetTarget(out var source)) source.Begin(context); }, GtkPeers.Report), after: true);
        _end = Native.Callbacks.ConnectWithArgument(widget, "drag-end",
            new Native.Callbacks.Operation((_, context) => { if (weak.TryGetTarget(out var source)) source.End(context); }, GtkPeers.Report), after: true);
        _failure = Native.DragSignals.Failed(widget, (context, result) => weak.TryGetTarget(out var source) && source.Failed(context, result));
        _destroy = Native.Callbacks.ConnectSimple(widget, "destroy",
            new Native.Callbacks.Operation((_, _) => { if (weak.TryGetTarget(out var source)) source.Dispose(); }, GtkPeers.Report), after: true);
    }
    private void Press(Native.Gdk.PointerEvent ev)
    {
        if (ev.Button != 1 || _session.IsActive || _disposed) return;
        _origin = new(ev.X, ev.Y); var scale = GtkViewLayout.GetLogicalToGtkScale(_view);
        _session.Prepare(new(_origin.X / scale, _origin.Y / scale), GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)ev.State));
    }
    private void Move(Native.Gdk.PointerEvent ev)
    {
        if (_disposed || _session.IsActive || _session.Request is not { } request || ((Native.Gdk.ModifierType)ev.State & Native.Gdk.ModifierType.Button1Mask) == 0) return;
        if (Native.Abi.gtk_drag_check_threshold(_view.Handle, (int)_origin.X, (int)_origin.Y, (int)ev.X, (int)ev.Y) == 0) return;
        try
        {
            _files = request.Files?.Retain();
            var data = _nativeData = request.GetNativeData();
            _formats = data.Formats.ToArray(); _failed = false;
            using var list = new Native.DragTargets(_formats, request.Data.Contains(DataTransferPackage.Text));
            if (!_session.Start()) { Finish(DragEffect.None, true); return; }
            _nativeActive = true; _keepAlive = GCHandle.Alloc(this);
            var context = list.Begin(_view.Handle, ev.Handle, (int)_origin.X, (int)_origin.Y);
            // Some backends run their drag loop before Begin returns.
            if (!_nativeActive) return;
            if (context == IntPtr.Zero) Finish(DragEffect.None, true);
            else if (_context == IntPtr.Zero) _context = Native.Abi.g_object_ref(context);
        }
        catch { Finish(DragEffect.None, true); }
    }
    private void Get(IntPtr context, IntPtr selection, uint info, uint time)
    {
        try
        {
            if (_session.Request is not { } request || _disposed) return;
            var format = info < _formats.Length ? _formats[info] : DataTransferPackage.Text;
            new Native.Selection(selection).Set(_nativeData.GetBytes(format)!);
        }
        catch { }
    }
    private void Begin(IntPtr context)
    {
        try
        {
            if (_context == IntPtr.Zero) _context = Native.Abi.g_object_ref(context);
            if (_session.Request is not { } request) return;
            if (request.Preview.GetImage() is { } image)
            {
                using var pixels = new Native.Pixbuf(image.PixelWidth, image.PixelHeight);
                for (var y = 0; y < image.PixelHeight; y++) Marshal.Copy(image.Rgba32, y * image.PixelWidth * 4, pixels.Pixels + y * pixels.Rowstride, image.PixelWidth * 4);
                _preview = new Native.Gtk.Image { Pixbuf = pixels };
            }
            else
            {
                var frame = new Native.Gtk.PreviewFrame(request.Preview.Label);
                _preview = frame;
                static string Color(Media.Color c) => $"rgba({c.R},{c.G},{c.B},{(c.A / 255d).ToString(CultureInfo.InvariantCulture)})";
                _css = new Native.CssProvider(); _css.LoadFromData($"* {{ background-color:{Color(request.Preview.Background)}; color:{Color(request.Preview.Foreground)}; border-color:{Color(request.Preview.Border)}; }}");
                Native.StyleContext.Get(frame.Handle).AddProvider(_css, 800);
            }
            _preview.ShowAll(); Native.Abi.gtk_drag_set_icon_widget(context, _preview.Handle, 0, 0);
        }
        catch { /* GTK may retain its default icon if preview creation fails. */ }
    }
    private bool Failed(IntPtr context, int result) { _failed = true; return false; }
    private void End(IntPtr context)
        => Finish(!_failed && Native.Abi.gdk_drag_context_get_selected_action(context) == Native.DragTargets.Copy ? DragEffect.Copy : DragEffect.None, _failed);
    private void Finish(DragEffect effect, bool canceled)
    {
        _nativeActive = false; Clear(); _nativeData = DataTransferPackage.Empty; _files?.Dispose(); _files = null;
        if (_disposed) Detach();
        if (_keepAlive.IsAllocated) _keepAlive.Free();
        _session.Complete(effect, canceled);
    }
    private void Clear() { if (_context != IntPtr.Zero) Native.Abi.g_object_unref(_context); _context = IntPtr.Zero; _formats = Array.Empty<string>(); if (_preview is { } preview) { _preview = null; Native.Abi.gtk_widget_destroy(preview.Handle); preview.Dispose(); } _css?.Dispose(); _css = null; }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _session.Dispose();
        // GTK owns the icon until drag-end, including an asynchronous cancel.
        if (_context != IntPtr.Zero) Native.Abi.gtk_drag_cancel(_context);
        if (!_nativeActive) { Clear(); _files?.Dispose(); _files = null; Detach(); }
    }
    private void Detach()
    {
        if (_detached) return; _detached = true;
        _press.Disconnect(_view.Handle);
        _move.Disconnect(_view.Handle);
        _release.Disconnect(_view.Handle);
        Native.DragSignals.Disconnect(_view.Handle, ref _get);
        Native.DragSignals.Disconnect(_view.Handle, ref _begin);
        Native.DragSignals.Disconnect(_view.Handle, ref _end);
        Native.DragSignals.Disconnect(_view.Handle, ref _failure);
        Native.DragSignals.Disconnect(_view.Handle, ref _destroy);
    }
}
