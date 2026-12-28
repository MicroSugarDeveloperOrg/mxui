using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A borrowed visual decoration in target-local coordinates. Opt in to input explicitly.</summary>
public class DrawingAdorner : DrawingDecorator, IDrawingAdorner
{
    public static readonly BindableProperty<DrawingAdorner, IDrawingElement?> AdornedElementProperty =
        BindableProperty<DrawingAdorner, IDrawingElement?>.Create(nameof(AdornedElement), null,
            options: BindablePropertyOptions.AffectsArrange);
    public IDrawingElement? AdornedElement { get => GetValue(AdornedElementProperty); set => SetValue(AdornedElementProperty, value); }
    public DrawingAdorner() { IsHitTestVisible = false; ClipToBounds = false; }
    public DrawingAdorner(IDrawingElement element) : this() => AdornedElement = element ?? throw new ArgumentNullException(nameof(element));
}
