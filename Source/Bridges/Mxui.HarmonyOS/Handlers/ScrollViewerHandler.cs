using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IScrollViewer"/> handler backed by an ArkUI Scroll node
/// wrapping an inner Stack content node.
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<OhosArkUINode>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter, IFocusSetter
{
    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);

    private bool? _clipToBounds;
    private OhosArkUINode? _content;

    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    public OhosArkUINode? ContentNode => _content;

    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        PlatformView?.View?.SetClipToBounds(clipToBounds);
    }

    public void SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } node) return;
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        node.SetBackgroundColor(color);
    }

    public static IPropertyMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerMapper =
        new PropertyMapper<IScrollViewer, IScrollViewerHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IScrollViewer.HorizontalOffset)] = MapScrollOffset,
            [nameof(IScrollViewer.VerticalOffset)] = MapScrollOffset,
            [nameof(IScrollViewer.ExtentWidth)] = MapExtent,
            [nameof(IScrollViewer.ExtentHeight)] = MapExtent,
            [nameof(IScrollViewer.HorizontalScrollBarVisibility)] = MapScrollBarVisibility,
            [nameof(IScrollViewer.VerticalScrollBarVisibility)] = MapScrollBarVisibility,
        };

    public static ICommandMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerCommandMapper =
        new CommandMapper<IScrollViewer, IScrollViewerHandler>(MxuiPlatformCommands.Default)
        {
            [LayoutCommands.Add] = MapAdd,
            [LayoutCommands.Insert] = MapInsert,
            [LayoutCommands.Remove] = MapRemove,
            [LayoutCommands.Clear] = MapClear,
        };

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var scroll = OhosArkUINode.ForView(OhosArkUINodeType.Scroll);
        var content = OhosArkUINode.ForView(OhosArkUINodeType.Stack);
        _content = content;
        scroll.AddChild(content);
        return new PlatformView<OhosArkUINode>(scroll, scroll.NativeHandle, () =>
        {
            try { content.Dispose(); }
            finally { scroll.Dispose(); }
        });
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<OhosArkUINode> platformView)
    {
        platformView.View!.NativeScrolled += OnNativeScroll;
    }

    private void OnNativeScroll(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || ((ViewHandler)this).VirtualView is not IScrollViewer view) return;
        var node = PlatformView.View!;
        var scale = MxuiPlatformCommands.ResolveWindow(node)?.Density ?? 1.0;
        x = Math.Max(0, x);
        y = Math.Max(0, y);
        if ((float)(node.HorizontalOffsetPx / scale) == (float)x && (float)(node.VerticalOffsetPx / scale) == (float)y) return;
        node.AcceptOffset(x * scale, y * scale);
        view.OnScrollOffsetChanged(x, y);
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<OhosArkUINode> platformView)
    {
        platformView.View!.NativeScrolled -= OnNativeScroll;
        _content = null;
        _clipToBounds = null;
    }

    private static void MapScrollOffset(IScrollViewerHandler handler, IScrollViewer virtualView)
    {
        if (handler.PlatformView?.View is not { } scroll) return;
        double density = MxuiPlatformCommands.ResolveWindow(scroll)?.Density ?? 1.0;
        scroll.SetScrollOffsetPx(virtualView.HorizontalOffset * density, virtualView.VerticalOffset * density);
    }

    private static void MapExtent(IScrollViewerHandler handler, IScrollViewer virtualView)
    {
        if (handler.PlatformView?.View is not { } scroll) return;
        double density = MxuiPlatformCommands.ResolveWindow(scroll)?.Density ?? 1.0;
        int w = Math.Max(0, (int)Math.Round(virtualView.ExtentWidth * density));
        int h = Math.Max(0, (int)Math.Round(virtualView.ExtentHeight * density));
        scroll.SetExtentPx(w, h);
        if (handler is ScrollViewerHandler sv && sv._content is not null)
            sv._content.SetFrame(new Rect(0, 0, virtualView.ExtentWidth, virtualView.ExtentHeight), 0, 0, w, h);
    }

    private static void MapScrollBarVisibility(IScrollViewerHandler handler, IScrollViewer virtualView)
        => handler.PlatformView?.View?.SetScrollBarVisibility(
            virtualView.HorizontalScrollBarVisibility,
            virtualView.VerticalScrollBarVisibility);

    private static void MapAdd(IScrollViewerHandler handler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (handler is not ScrollViewerHandler sv || sv._content is null) return;
        if (change.Child.Handler?.PlatformView?.View is OhosArkUINode child)
            sv._content.AddChild(child);
    }

    private static void MapInsert(IScrollViewerHandler handler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (handler is not ScrollViewerHandler sv || sv._content is null) return;
        if (change.Child.Handler?.PlatformView?.View is OhosArkUINode child)
            sv._content.InsertChild(child, change.Index);
    }

    private static void MapRemove(IScrollViewerHandler handler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (handler is not ScrollViewerHandler sv || sv._content is null) return;
        if (change.Child.Handler?.PlatformView?.View is OhosArkUINode child)
            sv._content.RemoveChild(child);
    }

    private static void MapClear(IScrollViewerHandler handler, IScrollViewer virtualView, object? args)
    {
        if (handler is ScrollViewerHandler sv)
            sv._content?.ClearChildren();
    }
}
