namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional UI-thread counters. Does not retain controls, data or templates;
/// counts work across all updates (including preparation preceding a failed commit).
/// Assign to RealizationDiagnostics explicitly; no per-item events or subscriptions.</summary>
public sealed class DrawingItemsRealizationDiagnostics
{
    public long CreatedContainers { get; internal set; }
    public long ReusedContainers { get; internal set; }
    public long RetainedContainers { get; internal set; }
    public long AttachedContainers { get; internal set; }
    public long DetachedContainers { get; internal set; }
    public long RealizationUpdates { get; internal set; }

    public void Reset()
    {
        CreatedContainers = ReusedContainers = RetainedContainers = 0;
        AttachedContainers = DetachedContainers = RealizationUpdates = 0;
    }
}
