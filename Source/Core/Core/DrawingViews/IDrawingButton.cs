using System.Windows.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Styleable self-drawn button sharing IView, but not IButton, IVirtualView or IViewHandler.</summary>
public interface IDrawingButton : IDrawingContentControl
{
    /// <summary>Explicit accessibility name; null uses string Content. Set a name for rich or data content.</summary>
    string? AutomationName { get; set; }
    Brush? FocusIndicatorBrush { get; set; }
    bool IsEnabledEffective { get; }
    bool IsPressed { get; }
    bool IsHovered { get; }
    ICommand? Command { get; set; }
    object? CommandParameter { get; set; }
    /// <summary>Scene-local command shortcut; text-entry keys require Ctrl/Cmd/Alt, or use F1–F24.</summary>
    KeyGesture? HotKey { get; set; }
    IDrawingFlyout? Flyout { get; set; }
    event EventHandler<ClickEventArgs>? Click;
    void OnClick(ClickEventArgs? e = null);
}
