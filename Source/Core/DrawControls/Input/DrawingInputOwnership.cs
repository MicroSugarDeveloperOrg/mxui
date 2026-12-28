namespace MicroSugar.Mxui.DrawControls;

/// <summary>Defines input membership without assuming a particular theme or control type.</summary>
public static class DrawingInputOwnership
{
    // Child popups can live in another scene/native surface. Follow their anchors,
    // rather than logical parents (which also carry resources for closed popups).
    internal static bool IsWithinPopup(IDrawingElement? source, IDrawingPopupPresentation owner)
    {
        HashSet<IDrawingElement>? visited = null;
        while (source is not null)
        {
            if (owner.ContainsInputTarget(source)) return true;
            IDrawingElement? target = null;
            for (var node = source; node is not null; node = node.VisualParent)
                if (node is IDrawingPopupPresentation popup) { target = popup.PlacementTarget; break; }
            if (target is null || !(visited ??= new()).Add(target)) return false;
            source = target;
        }
        return false;
    }

    /// <summary>Composite membership including popups anchored inside the owner.</summary>
    public static bool IsWithinIncludingPopups(IDrawingElement? source, IDrawingElement owner)
    {
        HashSet<IDrawingElement>? visited = null;
        while (source is not null)
        {
            if (IsWithin(source, owner)) return true;
            IDrawingElement? target = null;
            for (var node = source; node is not null; node = node.VisualParent)
                if (node is IDrawingPopupPresentation popup) { target = popup.PlacementTarget; break; }
            if (target is null || !(visited ??= new()).Add(target)) return false;
            source = target;
        }
        return false;
    }
    /// <summary>Explicit composite membership, including independent child inputs.
    /// Use only when the composite contract intentionally owns their operation.</summary>
    public static bool IsWithin(IDrawingElement? source, IDrawingElement owner)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        for (var current = source; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, owner)) return true;
        return false;
    }
    /// <summary>True for this owner or its passive decorations. A nested focusable
    /// element or pointer input owner is an independent interaction boundary.</summary>
    public static bool BelongsTo(IDrawingElement? source, IDrawingElement owner)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        for (var current = source; current is not null; current = current.VisualParent)
        {
            if (ReferenceEquals(current, owner)) return true;
            if (current.Focusable || current is IDrawingPointerInputOwner) return false;
        }
        return false;
    }
}
