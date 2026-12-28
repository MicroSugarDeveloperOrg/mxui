namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional notification for topology-dependent host plans, before public tree notifications.</summary>
public interface IDrawingTreeRevisionHost
{
    void VisualTreeChanged();
}

/// <summary>Optional UI-thread transaction for coalescing host invalidations, not property/tree notifications.</summary>
public interface IDrawingUpdateHost
{
    /// <summary>Nested, idempotently disposable scope. State changes remain synchronous; the outermost
    /// completion publishes pending host work. A disposed host must not be reused.</summary>
    IDisposable BeginUpdate();
}

/// <summary>Optional destination for a descendant's current damage. Does not raise its Invalidated event.</summary>
public interface IDrawingInvalidationHost
{
    /// <summary>Record a live descendant's mutation before its normal invalidation bubbles.
    /// Unknown bounds fall back to full repaint. Recording must not recursively invalidate the source.</summary>
    void RecordInvalidation(IDrawingElement source);
}
