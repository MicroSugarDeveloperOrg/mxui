using System.Runtime.InteropServices;
using AppKit;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.macOS;

internal sealed class MacDragSource : IDisposable
{
    private readonly NSView _view;
    private readonly SystemDragSourceSession _session;
    private NSObject? _monitor;
    private NSEvent? _press;
    private CGPoint _origin;
    private NativeSource? _source;
    private NSPasteboardItem? _pasteboard;
    private NSDraggingItem? _item;
    private NSImage? _image;
    private GCHandle _keepAlive;
    private bool _disposed, _nativeActive;
    private FileExportBatch? _files;
    private readonly List<NSDraggingItem> _fileItems = new();
    internal MacDragSource(NSView view, ISystemDragSource source)
    {
        _view = view; _session = new(source);
        var reference = new WeakReference<MacDragSource>(this);
        NSObject? registered = null;
        _monitor = registered = NSEvent.AddLocalMonitorForEventsMatchingMask(
            NSEventMask.LeftMouseDown | NSEventMask.LeftMouseDragged | NSEventMask.LeftMouseUp, args =>
            {
                if (reference.TryGetTarget(out var owner)) return owner.Pointer(args);
                if (registered is { } monitor)
                {
                    registered = null;
                    NSEvent.RemoveMonitor(monitor);
                    monitor.Dispose();
                }
                return args;
            });
    }
    private NSEvent Pointer(NSEvent args)
    {
        if (_disposed || _view.Handle == IntPtr.Zero || _view.Window is not { } window || args.Window?.Handle != window.Handle) return args;
        try
        {
            var point = _view.ConvertPointFromView(args.LocationInWindow, null);
            if (args.Type == NSEventType.LeftMouseDown)
            {
                if (_nativeActive) return args;
                _press = null; _session.Complete(DragEffect.None);
                if (!IsPointerSource(window, args)) return args;
                _origin = point; _press = args;
                _session.Prepare(new(point.X, point.Y), MacKeyMap.ToModifiers(args.ModifierFlags));
            }
            else if (args.Type == NSEventType.LeftMouseUp && !_session.IsActive) { _press = null; _session.Complete(DragEffect.None); }
            else if (args.Type == NSEventType.LeftMouseDragged && !_nativeActive && _session.Request is { } request &&
                (Math.Abs(point.X - _origin.X) >= 4 || Math.Abs(point.Y - _origin.Y) >= 4))
            {
                _files = request.Files?.Retain();
                _pasteboard = new NSPasteboardItem();
                foreach (var format in request.Data.Formats) { using var bytes = NSData.FromArray(request.Data.GetBytes(format)!); if (!_pasteboard.SetDataForType(bytes, AppleDataTransfer.NativeFormat(format))) throw new InvalidOperationException("Drag format rejected."); }
                _item = new NSDraggingItem(_pasteboard); _image = Image(request.Preview);
                _item.SetDraggingFrame(new CGRect(point.X, point.Y, _image.Size.Width, _image.Size.Height), _image);
                if (_files is not null)
                    foreach (var file in _files.Files)
                    {
                        using var url = NSUrl.FromFilename(file.Path);
                        using var writer = new NSPasteboardItem();
                        writer.SetStringForType(url.AbsoluteString!, "public.file-url");
                        if (_fileItems.Count == 0)
                            foreach (var format in request.Data.Formats) { using var bytes = NSData.FromArray(request.Data.GetBytes(format)!); writer.SetDataForType(bytes, AppleDataTransfer.NativeFormat(format)); }
                        var item = new NSDraggingItem(writer); _fileItems.Add(item);
                        item.SetDraggingFrame(new CGRect(point.X, point.Y, _image.Size.Width, _image.Size.Height), _image);
                    }
                _source = new(this); _keepAlive = GCHandle.Alloc(this); _nativeActive = true;
                if (!_session.Start()) { End(NSDragOperation.None); return null!; }
                _view.BeginDraggingSession(_files is null ? new[] { _item } : _fileItems.ToArray(), _press ?? args, _source); _press = null; return null!;
            }
        }
        catch { End(NSDragOperation.None); }
        return args;
    }
    private bool IsPointerSource(NSWindow window, NSEvent args)
    {
        if (_view.IsHiddenOrHasHiddenAncestor || window.ContentView is not { } content) return false;
        // HitTest takes its parent's coordinates. A window-scoped monitor must
        // not arm a hidden/covered render surface belonging to another dock tab.
        var point = content.Superview?.ConvertPointFromView(args.LocationInWindow, null) ?? args.LocationInWindow;
        for (var hit = content.HitTest(point); hit is not null; hit = hit.Superview)
            if (hit.Handle == _view.Handle) return true;
        return false;
    }
    private static NSImage Image(SystemDragPreview preview)
    {
        if (preview.GetImage() is { } image) { using var cg = MacOSClipboardPlatform.CreateCgImage(image); return new NSImage(cg, new CGSize(image.PixelWidth, image.PixelHeight)); }
        return NSImage.ImageWithSize(new CGSize(260, 48), true, rect =>
        {
            static NSColor Color(Media.Color c) => c.ToNSColor();
            using var background = Color(preview.Background); background.SetFill(); NSBezierPath.FillRect(rect);
            using var border = Color(preview.Border); border.SetStroke(); NSBezierPath.StrokeRect(new CGRect(.5, .5, 259, 47));
            using var foreground = Color(preview.Foreground); using var font = NSFont.SystemFontOfSize(14);
            using var text = new NSAttributedString(preview.Label, new NSStringAttributes { Font = font, ForegroundColor = foreground }); text.DrawString(new CGRect(10, 13, 240, 24)); return true;
        });
    }
    private void End(NSDragOperation operation)
    {
        _nativeActive = false;
        var source = _source; _source = null; var item = _item; _item = null; var image = _image; _image = null; var pasteboard = _pasteboard; _pasteboard = null;
        _press = null; if (_keepAlive.IsAllocated) _keepAlive.Free();
        var fileItems = _fileItems.ToArray(); _fileItems.Clear(); var files = _files; _files = null;
        // Release the Objective-C callback object after the native callback returns.
        NSApplication.SharedApplication.BeginInvokeOnMainThread(() => { source?.Dispose(); item?.Dispose(); image?.Dispose(); pasteboard?.Dispose(); foreach (var fileItem in fileItems) fileItem.Dispose(); files?.Dispose(); });
        _session.Complete(operation == NSDragOperation.Copy ? DragEffect.Copy : DragEffect.None, operation == NSDragOperation.None);
    }
    private sealed class NativeSource(MacDragSource owner) : NSDraggingSource
    {
        [Export("draggingSession:sourceOperationMaskForDraggingContext:")]
        public NSDragOperation OperationMask(NSDraggingSession session, NSDraggingContext context) => NSDragOperation.Copy;
        [Export("draggingSession:endedAtPoint:operation:")]
        public void Ended(NSDraggingSession session, CGPoint point, NSDragOperation operation) => owner.End(operation);
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        var monitor = _monitor; _monitor = null; if (monitor is not null) { NSEvent.RemoveMonitor(monitor); monitor.Dispose(); }
        _session.Dispose(); _press = null;
        if (!_nativeActive) End(NSDragOperation.None);
    }
}
