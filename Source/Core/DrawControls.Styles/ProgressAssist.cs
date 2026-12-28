using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls.Styles;
public enum ProgressShape { Line, Circle, Dashboard }
public enum ProgressStatus { Normal, Active, Success, Exception }
/// <summary>Optional Ant Design presentation. Core range values remain skin-independent.</summary>
public enum ProgressLineCap { Round, Butt, Square }
public enum ProgressTextPosition { OutsideEnd, InsideStart, InsideCenter, InsideEnd }
public enum ProgressGapPosition { Bottom, Top, Left, Right }
public static class ProgressAssist
{
    public static readonly BindableProperty<DrawingProgressBar, ProgressShape> ShapeProperty = BindableProperty<DrawingProgressBar, ProgressShape>.CreateAttached("ProgressShape", ProgressShape.Line, options: BindablePropertyOptions.AffectsMeasure);
    public static ProgressShape GetShape(DrawingProgressBar c) => c.GetValue(ShapeProperty);
    public static void SetShape(DrawingProgressBar c, ProgressShape v) => c.SetValue(ShapeProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, ProgressStatus> StatusProperty = BindableProperty<DrawingProgressBar, ProgressStatus>.CreateAttached("ProgressStatus", ProgressStatus.Normal, options: BindablePropertyOptions.AffectsRender);
    public static ProgressStatus GetStatus(DrawingProgressBar c) => c.GetValue(StatusProperty);
    public static void SetStatus(DrawingProgressBar c, ProgressStatus v) => c.SetValue(StatusProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, int> StepsProperty = BindableProperty<DrawingProgressBar, int>.CreateAttached("ProgressSteps", 0, validateValue: static (_, v) => v >= 0 && v <= 1000, options: BindablePropertyOptions.AffectsRender);
    public static int GetSteps(DrawingProgressBar c) => c.GetValue(StepsProperty);
    public static void SetSteps(DrawingProgressBar c, int v) => c.SetValue(StepsProperty, v);

    public static readonly BindableProperty<DrawingProgressBar, double> StrokeThicknessProperty = BindableProperty<DrawingProgressBar, double>.CreateAttached("StrokeThickness", 0d, validateValue: static (_, v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static double GetStrokeThickness(DrawingProgressBar c) => c.GetValue(StrokeThicknessProperty);
    public static void SetStrokeThickness(DrawingProgressBar c, double v) => c.SetValue(StrokeThicknessProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, ProgressLineCap> LineCapProperty = BindableProperty<DrawingProgressBar, ProgressLineCap>.CreateAttached("LineCap", ProgressLineCap.Round, options: BindablePropertyOptions.AffectsRender);
    public static ProgressLineCap GetLineCap(DrawingProgressBar c) => c.GetValue(LineCapProperty);
    public static void SetLineCap(DrawingProgressBar c, ProgressLineCap v) => c.SetValue(LineCapProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, ProgressTextPosition> TextPositionProperty = BindableProperty<DrawingProgressBar, ProgressTextPosition>.CreateAttached("TextPosition", ProgressTextPosition.OutsideEnd, options: BindablePropertyOptions.AffectsMeasure);
    public static ProgressTextPosition GetTextPosition(DrawingProgressBar c) => c.GetValue(TextPositionProperty);
    public static void SetTextPosition(DrawingProgressBar c, ProgressTextPosition v) => c.SetValue(TextPositionProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, double> GapDegreesProperty = BindableProperty<DrawingProgressBar, double>.CreateAttached("GapDegrees", 75d, validateValue: static (_, v) => v >= 0 && v <= 295, options: BindablePropertyOptions.AffectsRender);
    public static double GetGapDegrees(DrawingProgressBar c) => c.GetValue(GapDegreesProperty);
    public static void SetGapDegrees(DrawingProgressBar c, double v) => c.SetValue(GapDegreesProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, ProgressGapPosition> GapPositionProperty = BindableProperty<DrawingProgressBar, ProgressGapPosition>.CreateAttached("GapPosition", ProgressGapPosition.Bottom, options: BindablePropertyOptions.AffectsRender);
    public static ProgressGapPosition GetGapPosition(DrawingProgressBar c) => c.GetValue(GapPositionProperty);
    public static void SetGapPosition(DrawingProgressBar c, ProgressGapPosition v) => c.SetValue(GapPositionProperty, v);

    public static readonly BindableProperty<DrawingProgressBar, Brush?> SuccessBrushProperty = BindableProperty<DrawingProgressBar, Brush?>.CreateAttached("SuccessBrush", null, options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetSuccessBrush(DrawingProgressBar c) => c.GetValue(SuccessBrushProperty);
    public static void SetSuccessBrush(DrawingProgressBar c, Brush? v) => c.SetValue(SuccessBrushProperty, v);
    public static readonly BindableProperty<DrawingProgressBar, double> StepGapProperty = BindableProperty<DrawingProgressBar, double>.CreateAttached("StepGap", 2d, validateValue: static (_, v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0, options: BindablePropertyOptions.AffectsRender);
    public static double GetStepGap(DrawingProgressBar c) => c.GetValue(StepGapProperty);
    public static void SetStepGap(DrawingProgressBar c, double v) => c.SetValue(StepGapProperty, v);
}
