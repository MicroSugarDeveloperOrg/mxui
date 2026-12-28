using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public enum SkeletonKind { Article, Avatar, Button, Input, Image, Node }
public enum SkeletonSize { Small, Medium, Large }
public enum SkeletonShape { Default, Circle, Square, Round }

/// <summary>Ant Design placeholder appearance. Width fractions are logical, mirrored in RTL.</summary>
public static class SkeletonAssist
{
    public static readonly BindableProperty<DrawingSkeleton, SkeletonKind> KindProperty = BindableProperty<DrawingSkeleton, SkeletonKind>.CreateAttached("SkeletonKind", SkeletonKind.Article, validateValue: static (_, v) => v >= SkeletonKind.Article && v <= SkeletonKind.Node, options: BindablePropertyOptions.AffectsMeasure);
    public static SkeletonKind GetKind(DrawingSkeleton element) => element.GetValue(KindProperty);
    public static void SetKind(DrawingSkeleton element, SkeletonKind value) => element.SetValue(KindProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, SkeletonSize> SizeProperty = BindableProperty<DrawingSkeleton, SkeletonSize>.CreateAttached("SkeletonSize", SkeletonSize.Medium, validateValue: static (_, v) => v >= SkeletonSize.Small && v <= SkeletonSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public static SkeletonSize GetSize(DrawingSkeleton element) => element.GetValue(SizeProperty);
    public static void SetSize(DrawingSkeleton element, SkeletonSize value) => element.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, SkeletonShape> ShapeProperty = BindableProperty<DrawingSkeleton, SkeletonShape>.CreateAttached("SkeletonShape", SkeletonShape.Default, validateValue: static (_, v) => v >= SkeletonShape.Default && v <= SkeletonShape.Round, options: BindablePropertyOptions.AffectsMeasure);
    public static SkeletonShape GetShape(DrawingSkeleton element) => element.GetValue(ShapeProperty);
    public static void SetShape(DrawingSkeleton element, SkeletonShape value) => element.SetValue(ShapeProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, bool> IsActiveProperty = BindableProperty<DrawingSkeleton, bool>.CreateAttached("SkeletonIsActive", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetIsActive(DrawingSkeleton element) => element.GetValue(IsActiveProperty);
    public static void SetIsActive(DrawingSkeleton element, bool value) => element.SetValue(IsActiveProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, bool> IsRoundProperty = BindableProperty<DrawingSkeleton, bool>.CreateAttached("SkeletonIsRound", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetIsRound(DrawingSkeleton element) => element.GetValue(IsRoundProperty);
    public static void SetIsRound(DrawingSkeleton element, bool value) => element.SetValue(IsRoundProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, bool> ShowAvatarProperty = BindableProperty<DrawingSkeleton, bool>.CreateAttached("SkeletonShowAvatar", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetShowAvatar(DrawingSkeleton element) => element.GetValue(ShowAvatarProperty);
    public static void SetShowAvatar(DrawingSkeleton element, bool value) => element.SetValue(ShowAvatarProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, bool> ShowTitleProperty = BindableProperty<DrawingSkeleton, bool>.CreateAttached("SkeletonShowTitle", true, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetShowTitle(DrawingSkeleton element) => element.GetValue(ShowTitleProperty);
    public static void SetShowTitle(DrawingSkeleton element, bool value) => element.SetValue(ShowTitleProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, bool> ShowParagraphProperty = BindableProperty<DrawingSkeleton, bool>.CreateAttached("SkeletonShowParagraph", true, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetShowParagraph(DrawingSkeleton element) => element.GetValue(ShowParagraphProperty);
    public static void SetShowParagraph(DrawingSkeleton element, bool value) => element.SetValue(ShowParagraphProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, bool> IsBlockProperty = BindableProperty<DrawingSkeleton, bool>.CreateAttached("SkeletonIsBlock", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetIsBlock(DrawingSkeleton element) => element.GetValue(IsBlockProperty);
    public static void SetIsBlock(DrawingSkeleton element, bool value) => element.SetValue(IsBlockProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, int> RowsProperty = BindableProperty<DrawingSkeleton, int>.CreateAttached("SkeletonRows", 3, validateValue: static (_, v) => v >= 0 && v <= 1000, options: BindablePropertyOptions.AffectsMeasure);
    public static int GetRows(DrawingSkeleton element) => element.GetValue(RowsProperty);
    public static void SetRows(DrawingSkeleton element, int value) => element.SetValue(RowsProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, double> TitleWidthProperty = BindableProperty<DrawingSkeleton, double>.CreateAttached("SkeletonTitleWidth", .38, validateValue: static (_, v) => FiniteFraction(v), options: BindablePropertyOptions.AffectsMeasure);
    public static double GetTitleWidth(DrawingSkeleton element) => element.GetValue(TitleWidthProperty);
    public static void SetTitleWidth(DrawingSkeleton element, double value) => element.SetValue(TitleWidthProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, double> LastLineWidthProperty = BindableProperty<DrawingSkeleton, double>.CreateAttached("SkeletonLastLineWidth", .61, validateValue: static (_, v) => FiniteFraction(v), options: BindablePropertyOptions.AffectsMeasure);
    public static double GetLastLineWidth(DrawingSkeleton element) => element.GetValue(LastLineWidthProperty);
    public static void SetLastLineWidth(DrawingSkeleton element, double value) => element.SetValue(LastLineWidthProperty, value);
    public static readonly BindableProperty<DrawingSkeleton, IReadOnlyList<double>?> RowWidthsProperty = BindableProperty<DrawingSkeleton, IReadOnlyList<double>?>.CreateAttached("SkeletonRowWidths", null, validateValue: static (_, v) => v is null || v.All(FiniteFraction), options: BindablePropertyOptions.AffectsMeasure);
    public static IReadOnlyList<double>? GetRowWidths(DrawingSkeleton element) => element.GetValue(RowWidthsProperty);
    public static void SetRowWidths(DrawingSkeleton element, IReadOnlyList<double>? value) => element.SetValue(RowWidthsProperty, value);
    private static bool FiniteFraction(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 && v <= 1;
}

