namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional scene-space damage hint. Null requires a full repaint.</summary>
public interface IDrawingDamageSource
{
    Rect? PendingDamage { get; }
}

/// <summary>Distinguishes an empty continuation tick from a full-surface repaint when PendingDamage is null.</summary>
public interface IDrawingContinuationDamageSource : IDrawingDamageSource
{
    bool HasPendingDamage { get; }
}

/// <summary>Disjoint parts of pending scene damage. Null uses PendingDamage.</summary>
public interface IDrawingRegionDamageSource : IDrawingDamageSource
{
    IReadOnlyList<Rect>? PendingDamageRegions { get; }
}
