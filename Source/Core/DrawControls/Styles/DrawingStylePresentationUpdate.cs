namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template presentation work after the transaction's current cascade values settle.</summary>
internal sealed class DrawingStylePresentationUpdate(Action refresh)
{
    // A distinct key keeps presentation separate from the control's pseudo-state
    // notification. Outside a transaction, the caller refreshes synchronously.
    internal bool Defer() => DrawingStyleUpdateBatch.Defer(this, refresh);
    internal void Cancel() => DrawingStyleUpdateBatch.Forget(this);
}
