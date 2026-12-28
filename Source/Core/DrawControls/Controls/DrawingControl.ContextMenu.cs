using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingControl
{
    public static readonly BindableProperty<DrawingControl, IDrawingContextMenu?> ContextMenuProperty =
        BindableProperty<DrawingControl, IDrawingContextMenu?>.Create(nameof(ContextMenu), null,
            validateValue: static (control, menu) => DrawingContentControl.CanAcceptSlot(control, menu, control.ContextMenu),
            propertyChanged: static (control, old, menu) => control.ChangeContextMenu(old, menu));
    public IDrawingContextMenu? ContextMenu { get => GetValue(ContextMenuProperty); set => SetValue(ContextMenuProperty, value); }
    private void ChangeContextMenu(IDrawingContextMenu? old, IDrawingContextMenu? menu)
    {
        if (old is not null) { old.Close(false); old.Disposed -= ContextMenuDisposed; LogicalOnlyChildren.Remove(old); }
        if (menu is not null) { LogicalOnlyChildren.Add(menu); menu.Disposed += ContextMenuDisposed; }
    }
    private void ContextMenuDisposed(object? sender, EventArgs e) { if (ReferenceEquals(sender, ContextMenu)) ContextMenu = null; }
}

// Standard Control.ContextFlyout: a flyout shown at the control on a context request when it has no ContextMenu.
public abstract partial class DrawingControl
{
    public static readonly BindableProperty<DrawingControl, IDrawingFlyout?> ContextFlyoutProperty =
        BindableProperty<DrawingControl, IDrawingFlyout?>.Create(nameof(ContextFlyout), null,
            propertyChanged: static (control, old, flyout) =>
            {
                if (old is not null) { old.Hide(); control.LogicalOnlyChildren.Remove(old); }
                if (flyout is not null) control.LogicalOnlyChildren.Add(flyout);
            });
    /// <summary>Flyout opened on a context request (right click, menu key, long press); ContextMenu takes precedence.</summary>
    public IDrawingFlyout? ContextFlyout { get => GetValue(ContextFlyoutProperty); set => SetValue(ContextFlyoutProperty, value); }
}
