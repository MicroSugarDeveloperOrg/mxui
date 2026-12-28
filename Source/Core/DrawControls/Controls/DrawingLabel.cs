using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A lookless label. Target is borrowed, never reparented or activated as a button.</summary>
public class DrawingLabel : DrawingContentControl, IDrawingLabel
{
    public static readonly BindableProperty<DrawingLabel, IDrawingElement?> TargetProperty =
        BindableProperty<DrawingLabel, IDrawingElement?>.Create(nameof(Target), null,
            validateValue: static (label, target) => target is null || !target.IsDisposed && !ReferenceEquals(label, target),
            propertyChanged: static (label, old, target) => label.ChangeTarget(old, target));
    public IDrawingElement? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    static DrawingLabel()
    {
        DrawingTree.RegisterClassHandler<DrawingLabel, DrawingAccessKeyPressedEventArgs>(DrawingAccessKeyHandler.AccessKeyPressedEvent,
            (label, args) =>
            {
                args.Target = label.Target; args.FocusOnly = true; args.Handled = true;
            });
    }
    private void ChangeTarget(IDrawingElement? old, IDrawingElement? target)
    {
        if (old is not null) old.Disposed -= TargetDisposed;
        if (target is not null) target.Disposed += TargetDisposed;
    }
    private void TargetDisposed(object? sender, EventArgs e) { if (ReferenceEquals(sender, Target)) Target = null; }
    protected override void OnDispose() { if (Target is { } target) target.Disposed -= TargetDisposed; base.OnDispose(); }
}
