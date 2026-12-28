using Microsoft.UI.Xaml;
using MicroSugar.Mxui.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MicroSugar.Mxui.WinUI;

internal sealed class WinUiDragSource : IDisposable
{
    private readonly Microsoft.UI.Xaml.UIElement _view;
    private readonly SystemDragSourceSession _session;
    private readonly bool _canDrag;
    private readonly List<IRandomAccessStream> _streams = new();
    private SoftwareBitmap? _preview;
    private FileExportBatch? _files;
    private ModifierKeys _modifiers;
    private bool _disposed, _armed, _nativeActive;
    private Windows.Foundation.Point _origin;
    private Guid _nativeId;
    private readonly Microsoft.UI.Xaml.Input.PointerEventHandler _press, _move;
    internal WinUiDragSource(Microsoft.UI.Xaml.UIElement view, ISystemDragSource source)
    {
        _view = view; _session = new(source); _canDrag = view.CanDrag; view.CanDrag = false;
        _press = Press; _move = Move;
        view.AddHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, _press, true);
        view.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, _move, true);
        view.DragStarting += Starting; view.DropCompleted += Completed;
    }
    private void Press(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        if (_disposed || _nativeActive) return;
        var keys = args.KeyModifiers;
        var point = args.GetCurrentPoint(_view); _origin = point.Position; _armed = point.Properties.IsLeftButtonPressed;
        _modifiers = ((keys & Windows.System.VirtualKeyModifiers.Control) != 0 ? ModifierKeys.Ctrl : 0) |
            ((keys & Windows.System.VirtualKeyModifiers.Menu) != 0 ? ModifierKeys.Alt : 0) | ((keys & Windows.System.VirtualKeyModifiers.Shift) != 0 ? ModifierKeys.Shift : 0);
        var touch = point.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse;
        _armed &= _session.Prepare(new(point.Position.X, point.Position.Y), touch ? null : _modifiers);
        _view.CanDrag = _armed;
    }
    private async void Move(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        var point = args.GetCurrentPoint(_view);
        if (_disposed || !_armed || _nativeActive || !point.Properties.IsLeftButtonPressed ||
            Math.Abs(point.Position.X - _origin.X) < 4 && Math.Abs(point.Position.Y - _origin.Y) < 4) return;
        _armed = false;
        var id = _session.Request?.Id ?? Guid.Empty;
        try { var result = await _view.StartDragAsync(point); Finish(result, id); }
        catch { Finish(DataPackageOperation.None, id); }
    }
    private async void Starting(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.DragStartingEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            _armed = false;
            if (_disposed || _session.Request is not { } request) { args.Cancel = true; return; }
            await ClipboardPlatform.PopulateDataPackageAsync(args.Data, request.Data, _streams);
            args.AllowedOperations = DataPackageOperation.Copy;
            _files = request.Files?.Retain();
            if (_files is not null) await ClipboardPlatform.AddFilesAsync(args.Data, _files);
            if (_disposed || _session.Request?.Id != request.Id) { args.Cancel = true; Clear(); return; }
            _preview = WinUIIconBitmap.CreateDragPreview(request.Preview, (_view as FrameworkElement)?.XamlRoot?.RasterizationScale ?? 1);
            args.DragUI.SetContentFromSoftwareBitmap(_preview, new Windows.Foundation.Point(0, 0));
            if (!_session.Start()) { args.Cancel = true; Clear(); }
            else { _nativeActive = true; _nativeId = request.Id; }
        }
        catch { args.Cancel = true; _session.Complete(DragEffect.None, true); Clear(); }
        finally { deferral.Complete(); }
    }
    private void Completed(Microsoft.UI.Xaml.UIElement sender, DropCompletedEventArgs args)
        => Finish(args.DropResult, _nativeId);
    private void Finish(DataPackageOperation result, Guid id)
    {
        // DropCompleted and StartDragAsync can both finish the same operation.
        // A late continuation must not release the next drag's native streams.
        if (id == Guid.Empty) return;
        if (id != _nativeId)
        {
            if (!_nativeActive && _session.Request?.Id == id)
            { _session.Complete(DragEffect.None, true); if (!_disposed) _view.CanDrag = false; }
            return;
        }
        _nativeId = Guid.Empty;
        _nativeActive = false; Clear();
        if (!_disposed) _view.CanDrag = false;
        if (_disposed) _view.DropCompleted -= Completed;
        _session.Complete(result == DataPackageOperation.Copy ? DragEffect.Copy : DragEffect.None, result == DataPackageOperation.None);
    }
    private void Clear() { foreach (var stream in _streams) stream.Dispose(); _streams.Clear(); _preview?.Dispose(); _preview = null; _files?.Dispose(); _files = null; }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _view.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, _press); _view.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, _move); _view.DragStarting -= Starting;
        _view.CanDrag = _canDrag;
        _session.Dispose(); if (!_nativeActive) { _view.DropCompleted -= Completed; Clear(); }
    }
}
