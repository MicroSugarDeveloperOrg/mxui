namespace MicroSugar.Mxui.DrawControls;

// Standard StyledElement / Visual events on top of Mxui's root and property notifications.
public abstract partial class DrawingElement
{
    /// <summary>The effective DataContext changed (set locally or inherited).</summary>
    public event EventHandler? DataContextChanged;
    /// <summary>The element joined a visual root (standard AttachedToVisualTree).</summary>
    public event EventHandler<DrawingRootChangedEventArgs>? AttachedToVisualTree;
    /// <summary>The element left its visual root.</summary>
    public event EventHandler<DrawingRootChangedEventArgs>? DetachedFromVisualTree;
    /// <summary>The element joined a logical root.</summary>
    public event EventHandler<DrawingRootChangedEventArgs>? AttachedToLogicalTree;
    /// <summary>The element left its logical root.</summary>
    public event EventHandler<DrawingRootChangedEventArgs>? DetachedFromLogicalTree;

    private void RaiseTreeAttachment(DrawingRootChangedEventArgs e, bool visual)
    {
        if (e.OldRoot is null && e.NewRoot is not null)
        {
            if (!visual) MarkInitialized();
            (visual ? AttachedToVisualTree : AttachedToLogicalTree)?.Invoke(this, e);
            if (!visual) RaiseResourcesChanged();
        }
        else if (e.OldRoot is not null && e.NewRoot is null) (visual ? DetachedFromVisualTree : DetachedFromLogicalTree)?.Invoke(this, e);
    }
}
