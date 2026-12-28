namespace MicroSugar.Mxui.DrawControls;

/// <summary>Replaceable functional strip. Attach returns an idempotent subscription lease;
/// a failed Attach must unwind its partial work. The lease owns neither owner nor items.</summary>
public interface IDrawingToolBarPresenter : IDrawingBorrowedItemsPresenter
{
    IDisposable Attach(IDrawingToolBarPresentationContext context);
}

/// <summary>UI-thread, template-local collaboration. Snapshots are read-only and retain item identity.
/// Old revisions/sessions cannot publish. No mutable owner collection or concrete control is exposed.</summary>
public interface IDrawingToolBarPresentationContext
{
    bool IsActive { get; }
    long Revision { get; }
    IReadOnlyList<IDrawingElement> Items { get; }
    IReadOnlyList<IDrawingElement> InlineItems { get; }
    IReadOnlyList<IDrawingElement> OverflowItems { get; }
    Orientation Orientation { get; }
    double Spacing { get; }
    bool CanOverflow { get; }
    double OverflowButtonExtent { get; }
    bool IsOverflowOpen { get; }
    /// <summary>Optional template chrome for the strip to measure/arrange, not to restyle.</summary>
    IDrawingElement? OverflowButton { get; }
    event EventHandler? Changed;
    DrawingToolBarOverflowMode GetOverflowMode(IDrawingElement item);
    /// <summary>Copies and validates a complete, ordered partition of current visible members.
    /// Returns false for inactive/stale sessions; invalid current proposals throw ArgumentException.
    /// Accepted plans update borrowed visuals and owner navigation/state, not item commands.</summary>
    bool PublishPartition(long revision, IReadOnlyList<IDrawingElement> inlineItems,
        IReadOnlyList<IDrawingElement> overflowItems);
}
