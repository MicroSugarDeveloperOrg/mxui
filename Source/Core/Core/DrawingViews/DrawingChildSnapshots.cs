namespace MicroSugar.Mxui.DrawControls;

// Internal cross-assembly contract: Render depends on Core, not DrawControls.
// Readers must not modify the array. Its membership remains stable across callbacks.
internal interface IDrawingChildSnapshotProvider
{
    IDrawingElement[] GetChildSnapshot();
}

internal static class DrawingChildSnapshots
{
    internal static IDrawingElement[] Get(IDrawingElementCollection children)
    {
        if (children is IDrawingChildSnapshotProvider provider) return provider.GetChildSnapshot();
        var result = new IDrawingElement[children.Count];
        children.CopyTo(result, 0);
        return result;
    }
}
