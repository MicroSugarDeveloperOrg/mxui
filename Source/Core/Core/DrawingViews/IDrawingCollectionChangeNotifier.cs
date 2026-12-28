namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional notification for custom drawing child collections. Raise after membership and parent links commit.</summary>
public interface IDrawingCollectionChangeNotifier
{
    event EventHandler? ContentsChanged;
}
