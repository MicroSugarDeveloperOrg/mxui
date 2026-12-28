using MicroSugar.Mxui.Input;
using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

public enum MenuItemToggleType { None, CheckBox, Radio }
public interface IDrawingMenu : IDrawingTemplatedControl
{
    IDrawingElementCollection Items { get; }
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    void RefreshItems();
    void Close();
}
public interface IDrawingMenuItem : IDrawingButton
{
    object? Header { get; set; }
    object? Icon { get; set; }
    IDrawingElementCollection Items { get; }
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    void RefreshItems();
    bool IsSubMenuOpen { get; set; }
    MenuItemToggleType ToggleType { get; set; }
    bool IsChecked { get; set; }
    string? GroupName { get; set; }
    string? InputGesture { get; set; }
}
public interface IDrawingContextMenu : IDrawingPopup
{
    IDrawingElementCollection Items { get; }
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    void RefreshItems();
    bool Open(IDrawingElement target, Point? position = null);
}
public interface IDrawingContextMenuHost
{
    IDrawingContextMenu? ContextMenu { get; set; }
}
public sealed class DrawingContextRequestedEventArgs(Point? position) : DrawingRoutedEventArgs
{
    /// <summary>Position in the scene coordinate system; null for a keyboard request.</summary>
    public Point? Position { get; } = position;
}
