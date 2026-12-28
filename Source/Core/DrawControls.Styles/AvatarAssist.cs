using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public enum AvatarSize { Small, Medium, Large }
public enum AvatarShape { Circle, Square }
public static class AvatarAssist
{
    public static readonly BindableProperty<DrawingAvatar, AvatarSize> SizeProperty = BindableProperty<DrawingAvatar, AvatarSize>.CreateAttached("AvatarSize", AvatarSize.Medium, validateValue: static (_, v) => v >= AvatarSize.Small && v <= AvatarSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public static AvatarSize GetSize(DrawingAvatar owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingAvatar owner, AvatarSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingAvatar, AvatarShape> ShapeProperty = BindableProperty<DrawingAvatar, AvatarShape>.CreateAttached("AvatarShape", AvatarShape.Circle, validateValue: static (_, v) => v is AvatarShape.Circle or AvatarShape.Square, options: BindablePropertyOptions.AffectsMeasure);
    public static AvatarShape GetShape(DrawingAvatar owner) => owner.GetValue(ShapeProperty);
    public static void SetShape(DrawingAvatar owner, AvatarShape value) => owner.SetValue(ShapeProperty, value);
    public static readonly BindableProperty<DrawingAvatar, double> DiameterProperty = BindableProperty<DrawingAvatar, double>.CreateAttached("AvatarDiameter", 0d, validateValue: static (_, v) => DrawingRangeBaseFinite(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static double GetDiameter(DrawingAvatar owner) => owner.GetValue(DiameterProperty);
    public static void SetDiameter(DrawingAvatar owner, double value) => owner.SetValue(DiameterProperty, value);
    public static readonly BindableProperty<DrawingAvatar, double> GapProperty = BindableProperty<DrawingAvatar, double>.CreateAttached("AvatarGap", 4d, validateValue: static (_, v) => DrawingRangeBaseFinite(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static double GetGap(DrawingAvatar owner) => owner.GetValue(GapProperty);
    public static void SetGap(DrawingAvatar owner, double value) => owner.SetValue(GapProperty, value);
    private static bool DrawingRangeBaseFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
}

