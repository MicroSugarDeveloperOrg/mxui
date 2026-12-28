using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Native slots of DrawingNativeViewHost elements.
/// The DrawingContentView adapter supplies the overlay while loaded; geometry is pushed after each frame.</summary>
public sealed partial class DrawingScene : IDrawingNativeOverlaySource, MicroSugar.Mxui.Input.INativeFocusScope
{
    private readonly List<DrawingNativeViewHost> _nativeHosts = new();
    private IDrawingNativeOverlayHost? _nativeOverlay;
    private DrawingNativeViewHost? _nativeFocusTransfer;

    private bool NativeHostIsUsable(DrawingNativeViewHost host)
    {
        if (!Usable(host) || !AllowsSoftKeyboardInput(host)) return false;
        for (var node = host.VisualParent; node is not null; node = node.VisualParent)
            if (node is IDrawingPopupPresentation { IsOpen: false }) return false;
        return true;
    }

    internal bool HasFactoryFocusWithin(IDrawingPopupPresentation popup)
    {
        // IsOpen is already false when logical close begins. Its native leaf
        // still owns focus until the overlay is hidden; do not apply the new
        // modal/closed-ancestor navigation filter to this ownership observation.
        foreach (var host in _nativeHosts)
            if (host.HasFactoryNativeFocus && DrawingInputOwnership.IsWithinPopup(host, popup)) return true;
        return false;
    }

    bool MicroSugar.Mxui.Input.INativeFocusScope.HasNativeFocus
    {
        get
        {
            if (IsDisposed) return false;
            foreach (var host in _nativeHosts) if (host.HasFactoryNativeFocus && NativeHostIsUsable(host)) return true;
            return false;
        }
    }

    bool MicroSugar.Mxui.Input.INativeFocusScope.TryEnterFocus(bool reverse)
    {
        // Popup/modal owners already define focus restoration and trapping.
        // Window entry must not select an unrelated leaf behind their layer.
        if (IsDisposed || !Usable(this) || HasNativePopups || _popups?.AllowsTextInput(null) == false) return false;
        var stops = TabOrderElements(this).Where(x => x.Focusable && Usable(x) && IsSequentialTabStop(x));
        var target = reverse ? stops.LastOrDefault() : stops.FirstOrDefault();
        if (target is null) return false;
        SetFocusModality(true); SetFocus(target, reverse: reverse);
        if (ReferenceEquals(_focused, target) && target is IDrawingSequentialFocusNavigation entered) entered.EnterSequentialFocus(reverse);
        return ReferenceEquals(_focused, target) || TryGetNativeFocus(out var host, out _) && ReferenceEquals(host, target);
    }

    /// <summary>True while at least one native view is mounted above this scene's surface.</summary>
    internal bool HasMountedNativeHosts
    {
        get { foreach (var host in _nativeHosts) if (host.IsNativeMounted) return true; return false; }
    }

    // A native editor owns native focus while its drawing scene is inactive. Keep
    // its local bounds available to scrolling without moving focus back to the scene.
    internal bool TryGetNativeFocus(out DrawingNativeViewHost host, out Rect bounds)
    {
        host = null!; bounds = default;
        foreach (var candidate in _nativeHosts)
            if (candidate.HasFactoryNativeFocus && NativeHostIsUsable(candidate))
            {
                host = candidate; bounds = new Rect(0, 0, candidate.LayoutRect.Width, candidate.LayoutRect.Height);
                return !bounds.IsEmpty;
            }
        if (Window?.FocusedView is not { IsFocused: true } focused) return false;
        var rect = focused.LayoutRect;
        var x = 0d; var y = 0d;
        for (IVirtualView? node = focused as IVirtualView; node is not null; node = node.Parent)
        {
            if (node is DrawingNativeViewHost candidate)
            {
                if (!candidate.IsNativeMounted || !ReferenceEquals(candidate.VisualRoot, this)) return false;
                host = candidate; bounds = new Rect(x, y, rect.Width, rect.Height);
                return !bounds.IsEmpty;
            }
            if (node is IView view) { x += view.LayoutRect.X; y += view.LayoutRect.Y; }
        }
        return false;
    }

    internal void NativeHostFocusChanged(DrawingNativeViewHost host)
    {
        if (IsDisposed || !ReferenceEquals(host.VisualRoot, this)) return;
        if (host.HasFactoryNativeFocus && NativeHostIsUsable(host)) RevealFocus(host);
        host.InvalidateVisual();
    }

    internal bool MoveFocusFromNativeHost(DrawingNativeViewHost host, bool reverse)
    {
        if (IsDisposed || !ReferenceEquals(host.VisualRoot, this) || !host.IsNativeMounted || !NativeHostIsUsable(host)) return false;
        if (_popups?.AllowsTextInput(null) == false)
        {
            // The native subtree owns its internal traversal. At its edge, give
            // the same modal trap the actual logical origin without activating it.
            RestoreLogicalFocus(host);
            return DismissPopup(new KeyEventArgs(MicroSugar.Mxui.Input.Key.Tab,
                reverse ? MicroSugar.Mxui.Input.ModifierKeys.Shift : MicroSugar.Mxui.Input.ModifierKeys.None));
        }
        var items = TabOrderElements(this).Where(x => x.Focusable && Usable(x) && (ReferenceEquals(x, host) || IsSequentialTabStop(x))).ToArray();
        var index = Array.FindIndex(items, item => ReferenceEquals(item, host));
        if (index < 0) return false;
        var next = index + (reverse ? -1 : 1);
        if (next < 0 || next >= items.Length)
            return _nativeOverlay?.OwnerView is { } owner && Window is MicroSugar.Mxui.Input.IWindowFocusNavigation navigation &&
                navigation.TryMoveFocusFrom(owner, reverse);
        SetFocusModality(true);
        SetFocus(items[next], reverse: reverse);
        return true;
    }

    internal bool DismissFactoryPopupKey(DrawingNativeViewHost host, KeyEventArgs args)
        => !IsDisposed && ReferenceEquals(host.VisualRoot, this) && host.HasFactoryNativeFocus &&
            NativeHostIsUsable(host) && PopupKeyboardRoot._popups?.DismissKey(args) == true;

    internal IDrawingElement? ViewportFocus => TryGetNativeFocus(out var host, out _) ? host : IsFocused ? FocusedElement : null;

    public void SetNativeOverlayHost(IDrawingNativeOverlayHost? host)
    {
        if (ReferenceEquals(_nativeOverlay, host)) return;
        var cleanup = new DrawingNotificationBatch();
        foreach (var entry in _nativeHosts.ToArray()) cleanup.Run(entry.Disconnect);
        _nativeOverlay = host;
        if (host is not null)
            foreach (var entry in _nativeHosts.ToArray()) cleanup.Run(() => entry.Connect(this, host));
        cleanup.ThrowIfAny();
        if (_nativeHosts.Count > 0) InvalidateVisual();
    }

    // An element may ask for the variant that is in effect anyway. It matters once the application changes.
    internal void RefreshNativeHostThemes()
    {
        foreach (var host in _nativeHosts.ToArray()) host.RefreshNativeThemeScope();
    }

    internal void RegisterNativeHost(DrawingNativeViewHost host)
    {
        if (IsDisposed || _nativeHosts.Contains(host)) return;
        _nativeHosts.Add(host);
        if (_nativeOverlay is { } overlay) host.Connect(this, overlay);
    }

    internal void UnregisterNativeHost(DrawingNativeViewHost host)
    {
        if (!_nativeHosts.Remove(host)) return;
        host.ForgetScene(this);
    }

    private void ReleaseNativeHosts()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var host in _nativeHosts.ToArray()) cleanup.Run(() => host.ForgetScene(this));
        _nativeHosts.Clear(); _nativeOverlay = null;
        cleanup.ThrowIfAny();
    }

    /// <summary>Called after a frame is rendered so native views move together with drawn content.</summary>
    internal void SyncNativeHosts()
    {
        if (_nativeOverlay is null || _nativeHosts.Count == 0) return;
        var sceneBounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        var cleanup = new DrawingNotificationBatch();
        for (var index = 0; index < _nativeHosts.Count; index++)
        {
            var host = _nativeHosts[index];
            if (!host.IsNativeMounted) continue;
            var order = index;
            cleanup.Run(() =>
            {
                var visible = host.IsVisible && AllowsSoftKeyboardInput(host);
                var bounds = ToScene(host, new Rect(0, 0, host.LayoutRect.Width, host.LayoutRect.Height));
                var clip = Intersect(sceneBounds, bounds);
                for (var element = host.VisualParent; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
                {
                    if (!element.IsVisible || element is IDrawingPopupPresentation { IsOpen: false }) visible = false;
                    if (element is DrawingElement { ClipToBounds: true } clipping)
                        clip = Intersect(clip, ToScene(clipping, new Rect(0, 0, clipping.LayoutRect.Width, clipping.LayoutRect.Height)));
                }
                host.SyncOverlay(bounds, clip, visible && clip.Width > 0 && clip.Height > 0, order);
            });
        }
        cleanup.ThrowIfAny();
    }

    /// <summary>Same projection as native popup anchors: layout offsets plus presentation transforms.
    /// Rotation/skew is reduced to the axis-aligned bounding box (transforms on native views are ignored).</summary>
    private Rect ToScene(IDrawingElement target, Rect local)
    {
        var matrix = DrawingTransform.Identity;
        for (var element = target; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
            matrix = DrawingTransform.Translation(element.LayoutRect.X, element.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(element)).Concat(matrix);
        var a = matrix.TransformPoint(new Point(local.Left, local.Top));
        var b = matrix.TransformPoint(new Point(local.Right, local.Top));
        var c = matrix.TransformPoint(new Point(local.Left, local.Bottom));
        var d = matrix.TransformPoint(new Point(local.Right, local.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }

    private static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left); var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right); var bottom = Math.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : new Rect(left, top, 0, 0);
    }
}
