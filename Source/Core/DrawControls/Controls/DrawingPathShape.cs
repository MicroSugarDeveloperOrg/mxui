using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Visual Path leaf; the Rendering.DrawingPath remains the immutable command resource.</summary>
public class DrawingPathShape : DrawingShape, IDrawingPathShape
{
    public static readonly BindableProperty<DrawingPathShape, DrawingGeometry?> DataProperty =
        BindableProperty<DrawingPathShape, DrawingGeometry?>.Create(nameof(Data), null,
            options: BindablePropertyOptions.AffectsMeasure);
    public DrawingGeometry? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    IDrawingGeometry? IDrawingPathShape.Data
    { get => Data; set => Data = value is null ? null : DrawingGeometry.Freeze(value); }
    protected override DrawingGeometry? CreateGeometry(Size size) => Data;
}
