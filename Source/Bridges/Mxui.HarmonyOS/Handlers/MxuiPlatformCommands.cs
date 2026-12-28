namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Platform-level command mapper shared by all HarmonyOS ArkUI view handlers.
/// Converts logical Core frames (vp) to physical pixels using the owning window's density,
/// and applies root-only safe-area translation without double-deducting content size.
/// </summary>
public static class MxuiPlatformCommands
{
    public static readonly ICommandMapper Default = new CommandMapper<IVirtualView, IViewHandler>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    private static void MapSetFrame(IViewHandler handler, IVirtualView virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (handler.PlatformView?.View is not OhosArkUINode node) return;
        ApplyFrame(node, rect);
    }

    public static void ApplyFrame(OhosArkUINode node, Rect rect)
    {
        ArgumentNullException.ThrowIfNull(node);

        var window = ResolveWindow(node);
        double density = window?.Density is > 0 ? window.Density : 1.0;

        int left = (int)Math.Round(rect.X * density);
        int top = (int)Math.Round(rect.Y * density);
        // Text must never get less than it was measured with: a fraction of a pixel moves its last character to a new line.
        double exactWidth = rect.Width * density;
        int width = Math.Max(0, (int)(node.NodeType == OhosArkUINodeType.Text ? Math.Ceiling(exactWidth - 0.001) : Math.Round(exactWidth)));
        int height = Math.Max(0, (int)Math.Round(rect.Height * density));

        // Root content view only: translate into the usable safe-area origin.
        // Do NOT subtract insets from width/height — Core already laid out inside ClientWidth/ClientHeight.
        if (node.IsRootContent && window is { AutoSafeAreaPadding: true })
        {
            left += window.AvoidAreaPx.Left;
            top += window.AvoidAreaPx.Top;
        }

        node.SetFrame(rect, left, top, width, height);
    }

    /// <summary>The top of the node's tree and the node's position in it, less what its scroll containers have scrolled.</summary>
    internal static (OhosArkUINode Top, Point Offset) Locate(OhosArkUINode node)
    {
        double x = 0, y = 0;
        while (!node.IsRootContent && node.Parent is { IsDisposed: false } parent)
        {
            x += node.LastLogicalFrame.X;
            y += node.LastLogicalFrame.Y;
            if (parent.NodeType == OhosArkUINodeType.Scroll)
            {
                double density = ResolveWindow(parent)?.Density is > 0 and var d ? d : 1;
                x -= parent.HorizontalOffsetPx / density;
                y -= parent.VerticalOffsetPx / density;
            }
            node = parent;
        }
        return (node, new Point(x, y));
    }

    /// <summary>The window that shows a node, or the main window while the node is in none.</summary>
    public static HarmonyOSWindow? ResolveWindow(OhosArkUINode node)
    {
        var current = node;
        while (current is not null)
        {
            if (current.WindowId != 0 && HarmonyOSContext.Windows.TryGet(current.WindowId, out var win))
                return win;
            current = current.Parent;
        }
        return HarmonyOSContext.Windows.Primary;
    }
}
