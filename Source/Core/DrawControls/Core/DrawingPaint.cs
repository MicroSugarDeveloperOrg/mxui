using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// 在自绘控件的 OnDraw 里用任意画刷绘制。后端支持这种画刷就直接画；不支持时自动降级，
/// 不用自己判断 <see cref="IBrushDrawingContext" />、<see cref="IStyledStrokeDrawingContext" /> 等可选接口。
/// </summary>
/// <remarks>
/// 降级顺序：渐变描边转成轮廓路径再填充；后端不支持的画刷改用代表色（渐变取第一个色标）。
/// 画刷的 Opacity 和 Transform 对填充和描边都生效。
/// </remarks>
/// <example>
/// <code>
/// static readonly DrawingPen Ribbon = new(gradient, thickness: 6, lineCap: DrawingLineCap.Round);
/// protected override void OnDraw(IDrawingContext context)
/// {
///     context.FillRoundedRectangle(bounds, new CornerRadius(12), background);
///     context.StrokePath(curve, Ribbon);
/// }
/// </code>
/// </example>
public static class DrawingPaint
{
    /// <summary>用画刷填充矩形。</summary>
    public static void FillRectangle(this IDrawingContext context, Rect bounds, Brush brush)
        => DrawingBrushPainter.FillRectangle(Check(context), bounds, Check(brush));

    /// <summary>用画刷填充圆角矩形。</summary>
    public static void FillRoundedRectangle(this IDrawingContext context, Rect bounds, CornerRadius corners, Brush brush)
        => DrawingBrushPainter.FillRoundedRectangle(Check(context), bounds, corners, Check(brush));

    /// <summary>用画刷填充 <paramref name="bounds" /> 的内切椭圆。</summary>
    public static void FillEllipse(this IDrawingContext context, Rect bounds, Brush brush)
        => DrawingBrushPainter.FillEllipse(Check(context), bounds, Check(brush));

    /// <summary>用画刷填充路径，画刷按路径的外框展开。</summary>
    public static void FillPath(this IDrawingContext context, DrawingPath path, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        Check(context); Check(brush);
        if (Check(path).Bounds is Rect bounds) DrawingBrushPainter.FillPath(context, path, bounds, brush, fillRule);
    }

    /// <summary>用画刷填充路径，画刷按 <paramref name="brushBounds" /> 展开，例如让几个图形共用一条渐变。</summary>
    public static void FillPath(this IDrawingContext context, DrawingPath path, Rect brushBounds, Brush brush)
        => DrawingBrushPainter.FillPath(Check(context), Check(path), brushBounds, Check(brush));

    /// <inheritdoc cref="FillPath(IDrawingContext, DrawingPath, Rect, Brush)" />
    public static void FillPath(this IDrawingContext context, DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule)
        => DrawingBrushPainter.FillPath(Check(context), Check(path), brushBounds, Check(brush), fillRule);

    /// <summary>
    /// 用画笔描边，画刷可以是渐变或图片。渐变描边的轮廓按路径对象缓存：重复绘制同一个
    /// <see cref="DrawingPath" /> 只计算一次，每帧新建路径则每帧计算一次。
    /// </summary>
    /// <param name="context">绘制上下文。</param>
    /// <param name="path">要描边的路径。</param>
    /// <param name="pen">画刷、线宽、线帽、连接和虚线。</param>
    /// <param name="brushBounds">画刷展开的范围；不指定时用描边后的外框，包含线宽。</param>
    public static void StrokePath(this IDrawingContext context, DrawingPath path, DrawingPen pen, Rect? brushBounds = null)
        => DrawingBrushPainter.StrokePath(Check(context), Check(path), brushBounds, Check(pen).Brush, pen.Style);

    /// <summary>用画笔画一条线段。</summary>
    public static void DrawLine(this IDrawingContext context, Point start, Point end, DrawingPen pen)
        => DrawingBrushPainter.StrokePath(Check(context),
            new DrawingPathBuilder().MoveTo(start.X, start.Y).LineTo(end.X, end.Y).Build(), null, Check(pen).Brush, pen.Style);

    private static T Check<T>(T value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? name = null) where T : class
        => value ?? throw new ArgumentNullException(name);
}
