namespace MicroSugar.Mxui;

/// <summary>Measured content bounds in PlacementTarget-local, top-left DIP. No screen-global coordinates are required.</summary>
public readonly record struct PopupPlacementResult(Rect AnchorBounds, Rect ContentBounds, PopupPlacement Placement);

/// <summary>Optional native geometry receipt. Report only mapped, measured content; never echo requested coordinates as actual.</summary>
public interface IPopupPlacementFeedback
{
    void OnPlacementResolved(PopupPlacementResult result);
}

public static class PopupPlacementFeedback
{
    public static void Report(IPopup popup, Rect contentBounds, PopupPlacement? actualSide = null)
    {
        if (popup is not IPopupPlacementFeedback observer || !popup.IsOpen || !Valid(contentBounds)) return;
        var anchor = (popup as IPopupAnchorBounds)?.AnchorBounds ?? new Rect(0,0,
            popup.PlacementTarget is IView target ? target.LayoutRect.Width : 0,
            popup.PlacementTarget is IView targetHeight ? targetHeight.LayoutRect.Height : 0);
        if (!Valid(anchor, allowEmpty: true)) return;
        observer.OnPlacementResolved(new(anchor, contentBounds, actualSide ?? ResolveSide(anchor,contentBounds,popup.Placement)));
    }

    public static PopupPlacement ResolveSide(Rect anchor, Rect content, PopupPlacement preferred)
    {
        const double epsilon = .5;
        // Preserve the requested axis at corners; sliding along an edge is not a flip.
        if (preferred is PopupPlacement.Top or PopupPlacement.Bottom)
        { if (content.Bottom <= anchor.Top + epsilon) return PopupPlacement.Top; if (content.Top >= anchor.Bottom - epsilon) return PopupPlacement.Bottom; }
        if (preferred is PopupPlacement.Left or PopupPlacement.Right)
        { if (content.Right <= anchor.Left + epsilon) return PopupPlacement.Left; if (content.Left >= anchor.Right - epsilon) return PopupPlacement.Right; }
        if (content.Bottom <= anchor.Top + epsilon) return PopupPlacement.Top;
        if (content.Top >= anchor.Bottom - epsilon) return PopupPlacement.Bottom;
        if (content.Right <= anchor.Left + epsilon) return PopupPlacement.Left;
        if (content.Left >= anchor.Right - epsilon) return PopupPlacement.Right;
        // If the OS slides a large popup over its target, its centre still identifies
        // the presented side on the requested axis. Do not mistake a lateral slide for a flip.
        if (preferred is PopupPlacement.Top or PopupPlacement.Bottom)
            return content.Top+content.Height/2 < anchor.Top+anchor.Height/2 ? PopupPlacement.Top : PopupPlacement.Bottom;
        if (preferred is PopupPlacement.Left or PopupPlacement.Right)
            return content.Left+content.Width/2 < anchor.Left+anchor.Width/2 ? PopupPlacement.Left : PopupPlacement.Right;
        return preferred;
    }

    private static bool Valid(Rect value, bool allowEmpty = false) =>
        Finite(value.X) && Finite(value.Y) && Finite(value.Width) && Finite(value.Height) &&
        value.Width >= 0 && value.Height >= 0 && (allowEmpty || value.Width > 0 && value.Height > 0);
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
