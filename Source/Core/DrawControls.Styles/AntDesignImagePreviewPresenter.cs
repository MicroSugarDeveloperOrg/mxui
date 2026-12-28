namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme motion on the generic functional viewport; dragging follows the pointer immediately.</summary>
public sealed class AntDesignImagePreviewPresenter : DrawingImagePreviewPresenter
{
    private readonly Transitions _motion = new() { new DrawingTransformTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = DrawingEasing.EaseOut } };
    public AntDesignImagePreviewPresenter() { TransformHost.Transitions = _motion; }
    protected override void OnPanStateChanged() { TransformHost.Transitions = IsPointerDragging ? null : _motion; base.OnPanStateChanged(); }
}
