namespace MicroSugar.Mxui.Input;

/// <summary>Optional handler-independent context menu request, in the source's local logical pixels.</summary>
public interface IContextMenuSource
{
    bool TryOpenContextMenu(Point point);
}
