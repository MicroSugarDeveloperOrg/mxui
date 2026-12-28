using System.Windows.Forms;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms;

internal sealed class WinFormsDragSource : IDisposable
{
    private readonly Control _view;
    private readonly SystemDragSourceSession _session;
    private System.Drawing.Point _origin;
    private bool _disposed, _nativeActive;
    private WinFormsDragPreview? _preview;
    internal WinFormsDragSource(Control view, ISystemDragSource source)
    {
        _view = view; _session = new(source);
        view.MouseDown += Press; view.MouseMove += Move; view.MouseUp += Release; view.QueryContinueDrag += Query; view.GiveFeedback += Feedback; view.Disposed += Closed;
    }
    private void Press(object? sender, MouseEventArgs args)
    {
        if (args.Button != MouseButtons.Left || _session.IsActive || _disposed) return;
        _origin = args.Location; var scale = _view.DeviceDpi / 96d; var keys = Control.ModifierKeys;
        var modifiers = ((keys & Keys.Alt) != 0 ? ModifierKeys.Alt : 0) | ((keys & Keys.Control) != 0 ? ModifierKeys.Ctrl : 0) | ((keys & Keys.Shift) != 0 ? ModifierKeys.Shift : 0);
        _session.Prepare(new(args.X / scale, args.Y / scale), modifiers);
    }
    private void Move(object? sender, MouseEventArgs args)
    {
        if (_disposed || _session.Request is not { } request || _session.IsActive || (Control.MouseButtons & MouseButtons.Left) == 0) return;
        var threshold = SystemInformation.DragSize;
        if (Math.Abs(args.X - _origin.X) < threshold.Width / 2 && Math.Abs(args.Y - _origin.Y) < threshold.Height / 2) return;
        try
        {
            using var preview = new WinFormsDragPreview(request.Preview, _view.DeviceDpi / 96d);
            var data = ClipboardPlatform.CreateDataObject(request.Data);
            using var files = request.Files?.Retain();
            if (files is not null) ClipboardPlatform.AddFiles(data, files);
            if (!_session.Start()) return;
            _nativeActive = true;
            _preview = preview; preview.FollowPointer(); preview.Show();
            var result = _view.DoDragDrop(data, DragDropEffects.Copy);
            _session.Complete(result == DragDropEffects.Copy ? DragEffect.Copy : DragEffect.None, result == DragDropEffects.None);
        }
        catch { _session.Complete(DragEffect.None, true); }
        finally { _preview = null; _nativeActive = false; if (_disposed) _view.QueryContinueDrag -= Query; }
    }
    private void Feedback(object? sender, GiveFeedbackEventArgs args) => _preview?.FollowPointer();
    private void Query(object? sender, QueryContinueDragEventArgs args) { _preview?.FollowPointer(); if (_disposed || args.EscapePressed) args.Action = DragAction.Cancel; }
    private void Release(object? sender, MouseEventArgs args) { if (!_session.IsActive) _session.Complete(DragEffect.None); }
    private void Closed(object? sender, EventArgs args) => Dispose();
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _session.Dispose();
        _view.GiveFeedback -= Feedback; _view.MouseDown -= Press; _view.MouseMove -= Move; _view.MouseUp -= Release; _view.Disposed -= Closed;
        // OLE owns the modal loop until DoDragDrop returns. Keep its cancellation
        // callback alive if the scene/window is removed from inside that loop.
        if (!_nativeActive) _view.QueryContinueDrag -= Query;
    }
}
