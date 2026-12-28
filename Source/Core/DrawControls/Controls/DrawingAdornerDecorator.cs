namespace MicroSugar.Mxui.DrawControls;

/// <summary>Provides a scoped overlay above a borrowed content subtree, below scene popups.</summary>
public class DrawingAdornerDecorator : DrawingDecorator
{
    public DrawingAdornerLayer AdornerLayer { get; } = new() { ZIndex = int.MaxValue };
    public DrawingAdornerDecorator() { Children.Add(AdornerLayer); LogicalOnlyChildren.Add(AdornerLayer); }
    protected override void OnChildChanging() => Children.Remove(AdornerLayer);
    protected override void OnChildChanged() { if (!IsDisposed) Children.Add(AdornerLayer); }
    protected override Size MeasureOverride(Size constraint) => Child is null ? Size.Zero : base.MeasureOverride(constraint);
    protected override void ArrangeOverride(Size size)
    {
        if (Child is not null) base.ArrangeOverride(size);
        AdornerLayer.Arrange(new Rect(size));
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(AdornerLayer.Dispose);
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
