using MicroSugar.Mxui.Media;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IPopup"/> handler backed by an ArkUI overlay node mounted onto the
/// anchor window root Stack (above the drawing surface and <c>OhosNativeOverlay</c> slots).
/// Honors the locked Popup focus-loss rule: when <see cref="IPopup.StaysOpen"/> is false,
/// losing focus, pressing back, or tapping outside dismisses the popup and reports
/// <see cref="IPopup.OnClosed"/> so <see cref="IPopup.IsOpen"/> never stays stuck at true.
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<OhosArkUINode>>, IPopupHandler, IBackgroundSetter
{
    private const int OverlayBaseZIndex = 10000;
    private static int _openDepth;

    private bool _isOpen;
    private Color? _backgroundColor;
    private OhosArkUINode? _hostRoot;
    private OhosArkUINode? _backdrop;
    private HarmonyOSWindow? _window;
    private int _zOrder;

    public PopupHandler() : base(PopupMapper, PopupCommandMapper) { }

    public bool IsNativeOpen => _isOpen;

    /// <summary>A popup marks itself open once its command is accepted. Without a place on screen it must not.</summary>
    public new bool Invoke(string command, object? args = null)
        => base.Invoke(command, args) && (command != PopupCommands.Open || _isOpen);

    internal OhosArkUINode? MountedHostRoot => _hostRoot;
    internal OhosArkUINode? DismissBackdrop => _backdrop;

    public void SetBackground(Brush? brush)
    {
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        if (Nullable.Equals(_backgroundColor, color)) return;
        _backgroundColor = color;
        if (VirtualView?.Child?.Handler?.PlatformView?.View is OhosArkUINode child)
            child.SetBackgroundColor(color);
    }

    public static IPropertyMapper<IPopup, IPopupHandler> PopupMapper =
        new PropertyMapper<IPopup, IPopupHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IPopup.Child)] = MapChild,
        };

    public static ICommandMapper<IPopup, IPopupHandler> PopupCommandMapper =
        new CommandMapper<IPopup, IPopupHandler>(ViewHandler.ViewCommandMapper)
        {
            [PopupCommands.Open] = MapOpen,
            [PopupCommands.Close] = MapClose,
            [nameof(IPopup.IsPopupSupported)] = MapIsPopupSupported,
        };

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var node = OhosArkUINode.ForView(OhosArkUINodeType.Stack);
        node.SetClipToBounds(false);
        return new PlatformView<OhosArkUINode>(node, node.NativeHandle, node.Dispose);
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<OhosArkUINode> platformView) { }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<OhosArkUINode> platformView)
    {
        _isOpen = false;
        _backgroundColor = null;
        DetachOverlay(platformView.View);
        platformView.View?.ClearChildren();
    }

    /// <summary>
    /// Called on an outside tap, and by the window on Back and when it loses focus.
    /// Light-dismisses the popup unless <see cref="IPopup.StaysOpen"/> is true.
    /// </summary>
    public bool NotifyHostDismissSignal()
    {
        if (!_isOpen || VirtualView is not { } popup || popup.StaysOpen)
            return false;
        DismissCore(popup);
        return true;
    }

    private void DismissCore(IPopup popup)
    {
        if (!_isOpen) return;
        _isOpen = false;
        var container = PlatformView?.View;
        DetachOverlay(container);
        container?.ClearChildren();
        popup.OnClosed(EventArgs.Empty);
    }

    /// <summary>The placed bounds relative to the anchor, or null when there is no place on screen.</summary>
    private Rect? AttachAndPosition(IPopup virtualView, OhosArkUINode container)
    {
        var (hostRoot, anchorRect) = ResolveAnchorGeometry(virtualView);
        if (hostRoot is null || hostRoot.IsDisposed)
        {
            DetachOverlay(container);
            return null;
        }

        if (!ReferenceEquals(_hostRoot, hostRoot))
        {
            DetachOverlay(container);
            _hostRoot = hostRoot;
            _zOrder = OverlayBaseZIndex + (System.Threading.Interlocked.Add(ref _openDepth, 2));
            _window = MxuiPlatformCommands.ResolveWindow(hostRoot);
            _window?.Popups.Add(this);
        }

        // Manage light-dismiss backdrop directly under the popup container.
        if (!virtualView.StaysOpen)
        {
            if (_backdrop is null || _backdrop.IsDisposed)
            {
                _backdrop = OhosArkUINode.ForView(OhosArkUINodeType.Stack);
                _backdrop.SetBackgroundColor(new Color(0, 0, 0, 0));
                _backdrop.NativeBackend?.RegisterClick(_backdrop.NativeHandle);
                _backdrop.NativeClicked += OnBackdropClicked;
            }
            if (!ReferenceEquals(_backdrop.Parent, hostRoot))
                hostRoot.AddChild(_backdrop);
            _backdrop.SetZIndex(_zOrder);
            double hostW = hostRoot.LastLogicalFrame.Width;
            double hostH = hostRoot.LastLogicalFrame.Height;
            MxuiPlatformCommands.ApplyFrame(_backdrop, new Rect(0, 0, Math.Max(0, hostW), Math.Max(0, hostH)));
            _backdrop.SetVisible(true);
        }
        else if (_backdrop is not null)
        {
            _backdrop.NativeClicked -= OnBackdropClicked;
            _hostRoot?.RemoveChild(_backdrop);
            _backdrop.Dispose();
            _backdrop = null;
        }

        if (!ReferenceEquals(container.Parent, hostRoot))
            hostRoot.AddChild(container);
        container.SetZIndex(_zOrder + 1);

        var popupWidth = double.IsFinite(virtualView.Width) && virtualView.Width > 0 ? virtualView.Width : container.LastLogicalFrame.Width;
        var popupHeight = double.IsFinite(virtualView.Height) && virtualView.Height > 0 ? virtualView.Height : container.LastLogicalFrame.Height;
        var size = new Size(Math.Max(0, popupWidth), Math.Max(0, popupHeight));

        var placed = virtualView.PlacementTarget is null
            ? new Point((anchorRect.Width - size.Width) / 2 + virtualView.HorizontalOffset, (anchorRect.Height - size.Height) / 2 + virtualView.VerticalOffset)
            : PopupAnchorPlacement.Place(anchorRect, size, virtualView.Placement, virtualView.HorizontalOffset, virtualView.VerticalOffset);
        var hostBounds = virtualView is IPopupPlacementRegion { PlacementRegion: { } region }
            ? region
            : new Rect(0, 0, Math.Max(0, hostRoot.LastLogicalFrame.Width), Math.Max(0, hostRoot.LastLogicalFrame.Height));
        var fitted = hostBounds.Width > 0 && hostBounds.Height > 0 && size.Width > 0 && size.Height > 0
            ? PopupAnchorPlacement.Fit(anchorRect, new Rect(placed.X, placed.Y, size.Width, size.Height), hostBounds, virtualView.Placement, virtualView.FlipOnOverflow)
            : new Rect(placed.X, placed.Y, size.Width, size.Height);

        MxuiPlatformCommands.ApplyFrame(container, fitted);
        container.SetVisible(true);

        if (virtualView.Child?.Handler?.PlatformView?.View is OhosArkUINode child && !child.IsDisposed)
            MxuiPlatformCommands.ApplyFrame(child, new Rect(0, 0, fitted.Width, fitted.Height));

        return new Rect(fitted.X - anchorRect.X, fitted.Y - anchorRect.Y, fitted.Width, fitted.Height);
    }

    private void OnBackdropClicked() => NotifyHostDismissSignal();

    private void DetachOverlay(OhosArkUINode? container)
    {
        if (container is not null && !container.IsDisposed)
        {
            container.SetVisible(false);
            if (_hostRoot is not null && ReferenceEquals(container.Parent, _hostRoot))
                _hostRoot.RemoveChild(container);
        }
        if (_backdrop is not null)
        {
            _backdrop.NativeClicked -= OnBackdropClicked;
            if (_hostRoot is not null && ReferenceEquals(_backdrop.Parent, _hostRoot))
                _hostRoot.RemoveChild(_backdrop);
            _backdrop.Dispose();
            _backdrop = null;
        }
        _hostRoot = null;
        _window?.Popups.Remove(this);
        _window = null;
    }

    private static (OhosArkUINode? HostRoot, Rect AnchorRect) ResolveAnchorGeometry(IPopup virtualView)
    {
        if (virtualView.PlacementTarget is null)
        {
            // Without a target the bridge decides: the middle of the window in use.
            var window = HarmonyOSContext.Windows.All.FirstOrDefault(static item => item.IsFocused) ?? HarmonyOSContext.Windows.Primary;
            if (window?.ContentRoot is not { NodeType: OhosArkUINodeType.Stack } root) return (null, default);
            return (root, new Rect(0, 0, root.LastLogicalFrame.Width, root.LastLogicalFrame.Height));
        }

        var anchor = virtualView.PlacementTarget.Handler?.PlatformView?.View as OhosArkUINode;
        if (anchor is null || anchor.IsDisposed)
            return (null, default);

        Rect anchorRect;
        if (virtualView is IPopupAnchorBounds { AnchorBounds: { } explicitBounds })
        {
            anchorRect = explicitBounds;
        }
        else
        {
            anchorRect = new Rect(0, 0, Math.Max(0, anchor.LastLogicalFrame.Width), Math.Max(0, anchor.LastLogicalFrame.Height));
        }

        // A tree that is not in a window would take the popup without showing it.
        var (top, offset) = MxuiPlatformCommands.Locate(anchor);
        return top is { IsRootContent: true, NodeType: OhosArkUINodeType.Stack }
            ? (top, anchorRect.Offset(offset.X, offset.Y)) : (null, default);
    }

    private static void MapChild(IPopupHandler handler, IPopup virtualView)
    {
        if (handler.PlatformView?.View is not { } container) return;
        container.ClearChildren();
        if (virtualView.Child?.Handler?.PlatformView?.View is OhosArkUINode child)
        {
            if (handler is PopupHandler ph && ph._backgroundColor is { } bg)
                child.SetBackgroundColor(bg);
            container.AddChild(child);
        }
    }

    private static void MapIsPopupSupported(IPopupHandler handler, IPopup virtualView, object? args)
    {
        if (args is PopupSupportRequest request)
            request.TrySetResult(true);
    }

    private static void MapOpen(IPopupHandler handler, IPopup virtualView, object? args)
    {
        if (handler is not PopupHandler ph || handler.PlatformView?.View is not { } container)
            return;
        if (!ph._isOpen)
        {
            MapChild(handler, virtualView);
            if (ph.AttachAndPosition(virtualView, container) is not { } placed)
            {
                container.ClearChildren();
                return;
            }
            ph._isOpen = true;
            virtualView.OnOpened(EventArgs.Empty);
            // Feedback for a popup that is not open yet is ignored.
            if (ph._isOpen) PopupPlacementFeedback.Report(virtualView, placed);
        }
        else if (ph.AttachAndPosition(virtualView, container) is { } moved)
        {
            PopupPlacementFeedback.Report(virtualView, moved);
        }
        else
        {
            // Its anchor left the window.
            ph.DismissCore(virtualView);
        }
    }

    private static void MapClose(IPopupHandler handler, IPopup virtualView, object? args)
    {
        if (handler is PopupHandler ph)
            ph.DismissCore(virtualView);
    }
}
