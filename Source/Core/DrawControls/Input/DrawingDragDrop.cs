using System.Windows.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A data drop offered to <see cref="DrawingDragDrop.DropCommandProperty"/>: the data and the local drop position
/// (default while the command only decides acceptance).</summary>
public sealed record DrawingDropRequest(DataTransferPackage Data, Point Position);

/// <summary>Standard DragDrop.AllowDrop for drawing elements, with an MVVM drop command: an element that allows drops (inherited)
/// and has a DropCommand accepts data its CanExecute accepts; dropping executes it with the local position. Controls that
/// implement their own drop target keep their behaviour; the nearest target wins.</summary>
public static class DrawingDragDrop
{
    public static readonly BindableProperty<DrawingElement, bool> AllowDropProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingDragDrop), "AllowDrop", false, inherits: true);
    public static bool GetAllowDrop(DrawingElement element) => element.GetValue(AllowDropProperty);
    public static void SetAllowDrop(DrawingElement element, bool value) => element.SetValue(AllowDropProperty, value);

    public static readonly BindableProperty<DrawingElement, ICommand?> DropCommandProperty =
        BindableProperty<DrawingElement, ICommand?>.CreateAttached(typeof(DrawingDragDrop), "DropCommand", null);
    public static ICommand? GetDropCommand(DrawingElement element) => element.GetValue(DropCommandProperty);
    public static void SetDropCommand(DrawingElement element, ICommand? value) => element.SetValue(DropCommandProperty, value);

    internal static bool Accepts(IDrawingElement element, DataTransferPackage data)
        => element is DrawingElement drawing && drawing.IsInputEnabled && drawing.GetValue(AllowDropProperty) &&
           drawing.GetValue(DropCommandProperty) is { } command && command.CanExecute(new DrawingDropRequest(data, default));

    internal static bool Drop(IDrawingElement element, DataTransferPackage data, Point position)
    {
        if (element is not DrawingElement drawing || drawing.GetValue(DropCommandProperty) is not { } command) return false;
        var request = new DrawingDropRequest(data, position);
        if (!command.CanExecute(request)) return false;
        command.Execute(request);
        return true;
    }
}
