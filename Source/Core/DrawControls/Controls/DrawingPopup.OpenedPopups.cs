namespace MicroSugar.Mxui.DrawControls;

// Standard Popup.OpenedPopups: the popups currently open directly inside this popup, in the order they were opened. A
// mounted popup registers with its nearest enclosing popup (found from its placement target, otherwise its logical
// owner) and leaves when it unmounts; popups nested deeper belong to their own enclosing popup.
public partial class DrawingPopup
{
    private List<DrawingPopup>? _openedPopups;
    private DrawingPopup? _openedIn;
    private static readonly IReadOnlyList<DrawingPopup> NoPopups = Array.Empty<DrawingPopup>();
    /// <summary>The popups currently open directly inside this popup, in the order they were opened.</summary>
    public IReadOnlyList<DrawingPopup> OpenedPopups => _openedPopups is { Count: > 0 } opened ? opened.AsReadOnly() : NoPopups;

    private void RegisterOpened()
    {
        UnregisterOpened();
        for (var element = PlacementTarget ?? LogicalParent; element is not null; element = element.VisualParent ?? element.LogicalParent)
            if (element is DrawingPopup parent && !ReferenceEquals(parent, this))
            {
                (parent._openedPopups ??= new()).Add(this);
                _openedIn = parent;
                return;
            }
    }

    private void UnregisterOpened()
    {
        var parent = _openedIn; _openedIn = null;
        parent?._openedPopups?.Remove(this);
    }
}
