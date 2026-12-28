using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using UIKit;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.iOS;

internal sealed class IosDragSource : IDisposable
{
    private readonly UIView _view;
    private readonly SystemDragSourceSession _session;
    private readonly NativeDelegate _delegate;
    private readonly UIDragInteraction _interaction;
    private NSItemProvider? _provider;
    private UIDragItem? _item;
    private UIView? _preview;
    private UIImage? _image;
    private GCHandle _keepAlive;
    private bool _disposed, _nativeActive;
    private FileExportBatch? _files;
    private readonly List<NSItemProvider> _fileProviders = new();
    private readonly List<UIDragItem> _fileItems = new();
    internal IosDragSource(UIView view, ISystemDragSource source)
    { _view = view; _session = new(source); _delegate = new(this); _interaction = new(_delegate) { Enabled = true }; view.AddInteraction(_interaction); }
    private UIDragItem[] Prepare(IUIDragSession session)
    {
        try
        {
            var point = session.LocationInView(_view);
            if (_disposed || !_session.Prepare(new(point.X, point.Y), null) || _session.Request is not { } request) return Array.Empty<UIDragItem>();
            ClearItems(); _files = request.Files?.Retain();
            if (_files is not null)
            {
                _preview = Preview(request.Preview);
                foreach (var file in _files.Files)
                {
                    var provider = IosFileExport.Provider(_files, file);
                    _fileProviders.Add(provider);
                    if (_fileProviders.Count == 1)
                        foreach (var format in request.Data.Formats)
                        {
                            var bytes = request.Data.GetBytes(format)!;
                            provider.RegisterDataRepresentation(AppleDataTransfer.NativeFormat(format), NSItemProviderRepresentationVisibility.All,
                                completion => { using var data = NSData.FromArray(bytes); completion(data, null); return null!; });
                        }
                    var item = new UIDragItem(provider); _fileItems.Add(item);
                    item.PreviewProvider = () => _preview is { } preview ? new UIDragPreview(preview) : null!;
                }
                return _fileItems.ToArray();
            }
            _provider = new NSItemProvider();
            foreach (var format in request.Data.Formats)
            {
                var bytes = request.Data.GetBytes(format)!;
                _provider.RegisterDataRepresentation(AppleDataTransfer.NativeFormat(format), NSItemProviderRepresentationVisibility.All, completion =>
                { using var data = NSData.FromArray(bytes); completion(data, null); return null!; });
            }
            _preview = Preview(request.Preview); _item = new UIDragItem(_provider);
            _item.PreviewProvider = () => _preview is { } preview ? new UIDragPreview(preview) : null!;
            return new[] { _item };
        }
        catch { _session.Complete(DragEffect.None, true); ClearItems(); return Array.Empty<UIDragItem>(); }
    }
    private UIView Preview(SystemDragPreview preview)
    {
        if (preview.GetImage() is { } image)
        { using var cg = IOSClipboardPlatform.CreateCgImage(image); _image = new UIImage(cg); return new UIImageView(_image) { Frame = new CGRect(0, 0, image.PixelWidth, image.PixelHeight) }; }
        static UIColor Color(Media.Color c) => UIColor.FromRGBA(c.R, c.G, c.B, c.A);
        var result = new UIView(new CGRect(0, 0, 260, 48)) { BackgroundColor = Color(preview.Background) };
        result.Layer.CornerRadius = 6; result.Layer.BorderWidth = 1; result.Layer.BorderColor = Color(preview.Border).CGColor;
        result.AddSubview(new UILabel(new CGRect(10, 0, 240, 48)) { Text = preview.Label, TextColor = Color(preview.Foreground), Font = AppleFonts.SystemFont(14), Lines = 1, LineBreakMode = UILineBreakMode.TailTruncation });
        return result;
    }
    private void Begin()
    {
        _nativeActive = true; _keepAlive = GCHandle.Alloc(this);
        _session.Start();
    }
    private void End(UIDropOperation operation)
    {
        _nativeActive = false;
        if (_keepAlive.IsAllocated) _keepAlive.Free(); ClearItems();
        _session.Complete(operation == UIDropOperation.Copy ? DragEffect.Copy : DragEffect.None, operation == UIDropOperation.Cancel || operation == UIDropOperation.Forbidden);
        // Do not dispose the Objective-C delegate while its callback is running.
        if (_disposed) _view.BeginInvokeOnMainThread(Cleanup);
    }
    private void ClearItems() { foreach (var item in _fileItems) item.Dispose(); _fileItems.Clear(); foreach (var provider in _fileProviders) provider.Dispose(); _fileProviders.Clear(); _item?.Dispose(); _item = null; _provider?.Dispose(); _provider = null; _preview?.Dispose(); _preview = null; _image?.Dispose(); _image = null; _files?.Dispose(); _files = null; }
    private sealed class NativeDelegate(IosDragSource owner) : UIDragInteractionDelegate
    {
        public override UIDragItem[] GetItemsForBeginningSession(UIDragInteraction interaction, IUIDragSession session) => owner.Prepare(session);
        public override void SessionWillBegin(UIDragInteraction interaction, IUIDragSession session) => owner.Begin();
        public override void SessionDidEnd(UIDragInteraction interaction, IUIDragSession session, UIDropOperation operation) => owner.End(operation);
        public override bool SessionAllowsMoveOperation(UIDragInteraction interaction, IUIDragSession session) => false;
        public override bool SessionIsRestrictedToDraggingApplication(UIDragInteraction interaction, IUIDragSession session) => false;
        public override UITargetedDragPreview? GetPreviewForLiftingItem(UIDragInteraction interaction, UIDragItem item, IUIDragSession session)
        {
            if (owner._preview is not { } preview || owner._view.Handle == IntPtr.Zero) return null;
            using var target = new UIDragPreviewTarget(owner._view, session.LocationInView(owner._view)); using var parameters = new UIDragPreviewParameters();
            return new UITargetedDragPreview(preview, parameters, target);
        }
    }
    private void Cleanup()
    {
        try { if (_view.Handle != IntPtr.Zero) _view.RemoveInteraction(_interaction); }
        finally { ClearItems(); _interaction.Dispose(); _delegate.Dispose(); }
    }
    public void Dispose()
    { if (_disposed) return; _disposed = true; _session.Dispose(); if (!_nativeActive) Cleanup(); }
}
