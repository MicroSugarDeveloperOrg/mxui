using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard LayoutTransformControl.LayoutTransform: a live Transform object (RotateTransform, ScaleTransform, groups...)
// composed after the Transform matrix. Its changes re-measure the control, like a change of Transform. A projective
// (3D) transform contributes its affine part only: layout boxes are rectangles.
public partial class DrawingLayoutTransformControl
{
    public static readonly BindableProperty<DrawingLayoutTransformControl, global::MicroSugar.Mxui.Rendering.Transform?> LayoutTransformProperty =
        BindableProperty<DrawingLayoutTransformControl, global::MicroSugar.Mxui.Rendering.Transform?>.Create(nameof(LayoutTransform), null,
            validateValue: static (_, v) => v is null || Valid(v.Value),
            propertyChanged: static (control, old, transform) => control.LayoutTransformSourceChanged(old, transform),
            options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Transform object applied to the child's layout box (after <see cref="Transform"/>).</summary>
    public global::MicroSugar.Mxui.Rendering.Transform? LayoutTransform { get => GetValue(LayoutTransformProperty); set => SetValue(LayoutTransformProperty, value); }

    // a.Concat(b) applies b first: the matrix Transform first, then the LayoutTransform object.
    private DrawingTransform Effective => LayoutTransform is { } source ? source.Value.Concat(Transform) : Transform;

    private void LayoutTransformSourceChanged(global::MicroSugar.Mxui.Rendering.Transform? old, global::MicroSugar.Mxui.Rendering.Transform? transform)
    {
        if (old is not null) old.Changed -= LayoutTransformChanged;
        if (transform is not null) transform.Changed += LayoutTransformChanged;
    }
    private void LayoutTransformChanged(object? sender, EventArgs e) { if (!IsDisposed) InvalidateMeasure(); }
}
