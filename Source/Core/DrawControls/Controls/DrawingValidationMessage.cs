using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;

/// <summary>An ordinary measured error hint. Borrowed target, no native handler or manual layout callback.</summary>
public sealed class DrawingValidationMessage : DrawingTextBlock
{
    public static readonly BindableProperty<DrawingValidationMessage, IDataValidationHost?> TargetProperty =
        BindableProperty<DrawingValidationMessage, IDataValidationHost?>.Create(nameof(Target), null,
            propertyChanged: static (hint, old, current) => hint.ChangeTarget(old, current));
    public IDataValidationHost? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    bool _suspended;
    public DrawingValidationMessage() { IsHitTestVisible = false; IsVisible = false; Wrapping = Rendering.TextLayoutWrapping.Wrap; }
    void ChangeTarget(IDataValidationHost? old, IDataValidationHost? current)
    {
        if (old is not null) old.ValidationErrorsChanged -= Changed;
        if (old is IDrawingElement previous) previous.Disposed -= TargetDisposed;
        if (current is not null && !_suspended) current.ValidationErrorsChanged += Changed;
        if (current is IDrawingElement element) element.Disposed += TargetDisposed;
        Refresh();
    }
    void TargetDisposed(object? sender, EventArgs args) => Target = null;
    void Changed(object? sender, EventArgs args) => Refresh();
    void Refresh() { if (IsDisposed) return; Text = Target?.ValidationMessage; IsVisible = Target?.HasValidationErrors == true; }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        base.OnVisualRootChanged(args);
        if (Target is { } target) target.ValidationErrorsChanged -= Changed;
        _suspended = args.NewRoot is null;
        if (!_suspended && Target is { } current) current.ValidationErrorsChanged += Changed;
        Refresh();
    }
    protected override void OnDispose()
    { ChangeTarget(Target, null); base.OnDispose(); }
}
