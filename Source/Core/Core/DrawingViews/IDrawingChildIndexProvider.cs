namespace MicroSugar.Mxui.DrawControls;

/// <summary>Logical positions supplied by a virtualizing parent. Positional styles use the
/// complete item sequence instead of the currently realized visual children.</summary>
public interface IDrawingChildIndexProvider:IDrawingCollectionChangeNotifier
{
    int GetChildIndex(IDrawingElement child);
    bool TryGetTotalCount(out int count);
}
