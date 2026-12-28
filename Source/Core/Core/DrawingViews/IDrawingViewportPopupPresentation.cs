using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional viewport placement/modal capability. Hosts do not identify concrete controls.</summary>
public interface IDrawingViewportPopupPresentation : IDrawingPopupPresentation
{
    bool IsModal { get; }
    Brush? MaskBrush { get; }
    string? StackGroup { get; }
    double StackGap { get; }
    Rect PlaceInViewport(Size viewport, double stackOffset);
}

public enum DrawerEdge { Left, Top, Right, Bottom }
public enum NotificationPlacement { TopLeft, TopRight, BottomLeft, BottomRight, TopCenter, BottomCenter }
public enum NotificationKind { Information, Success, Warning, Error }

public interface IDrawingDrawer : IDrawingPopup
{
    object? Title { get; set; }
    DrawerEdge Edge { get; set; }
    double Extent { get; set; }
    bool IsModal { get; set; }
    bool Show(IDrawingElement target);
}
public interface IDrawingNotification : IDrawingPopup
{
    object? Title { get; set; }
    NotificationKind Kind { get; set; }
    NotificationPlacement Position { get; set; }
    TimeSpan Duration { get; set; }
    bool Show(IDrawingElement target);
}
public interface IDrawingOverlayMessageBox : IDrawingPopup
{
    object? Title { get; set; }
    MessageBoxButtons Buttons { get; set; }
    MessageBoxResult Result { get; }
    string OkText { get; set; }
    string CancelText { get; set; }
    string YesText { get; set; }
    string NoText { get; set; }
    Task<MessageBoxResult> ShowAsync(IDrawingElement target);
    void Complete(MessageBoxResult result);
}

/// <summary>Optional group context prepared in logical stack order before paint-order placement.</summary>
public interface IDrawingPopupStackParticipant
{
    void PrepareStack(Size viewport, IReadOnlyList<IDrawingViewportPopupPresentation> items, int index);
}
