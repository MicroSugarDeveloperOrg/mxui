namespace MicroSugar.Mxui;

/// <summary>
/// 窗口的自由形状：一组基本形状的<b>并集</b>（union of primitives）。
/// 设到 <see cref="IWindow.Shape"/> 上，窗口按这组形状的并集轮廓裁剪 ——
/// 视觉与输入命中一起裁（平台支持的前提下，见 <see cref="IWindow.IsShapeSupported"/>）。
///
/// <para>区域轮廓支持矩形、椭圆与多边形的并集。需要 PNG 半透明边缘或任意
/// 贝塞尔图形时，使用透明窗口和普通自绘内容；区域裁剪不会保留半透明覆盖率。</para>
///
/// <para>
/// <b>几何用相对坐标表达</b>（与 <see cref="Media.LinearGradientBrush"/> 的渐变轴
/// 同一条约定）：<c>(0,0)</c> 是窗口客户区左上角、<c>(1,1)</c> 是右下角。
/// 选相对坐标让"窗口拉伸后形状跟着走"成为默认语义 —— 各平台在窗口尺寸变化时
/// 按当时尺寸重新投影即可，不需要应用监听 resize 重设形状。
/// </para>
///
/// <para>
/// <b>并集的正确性由构造契约保证</b>：各平台实现以"全部子路径同向缠绕 + nonzero
/// 填充规则"为前提做并集（重叠部分只画一次）。多边形的缠绕方向由
/// <see cref="WindowShapePolygon"/> 构造时统一规范，应用侧不需要关心。
/// </para>
///
/// <para>
/// <b>构造即校验</b>（与渐变色标"早失败"同一精神）：空形状、少于 3 个顶点的
/// 多边形一律在构造时抛 <see cref="ArgumentException"/> —— 一个没有任何封闭区域
/// 的形状在每个平台上都是"看起来没效果"的静默 bug，不如当场失败。
/// </para>
/// </summary>
public sealed class WindowShape
{
    /// <summary>组成并集的基本形状。构造时深拷贝，外部改动集合不影响本对象。</summary>
    public IReadOnlyList<WindowShapePrimitive> Primitives { get; }

    /// <summary>至少一个基本形状；空并集没有意义，抛 <see cref="ArgumentException"/>。</summary>
    public WindowShape(params WindowShapePrimitive[] primitives)
    {
        if (primitives is null || primitives.Length == 0)
            throw new ArgumentException("窗口形状至少需要一个基本形状（空并集没有意义）。", nameof(primitives));

        if (primitives.Any(primitive => primitive is not (WindowShapeRectangle or WindowShapeEllipse or WindowShapePolygon)))
            throw new ArgumentException("窗口形状包含空值或不支持的基本形状。", nameof(primitives));
        Primitives = Array.AsReadOnly(primitives.ToArray());
    }
}

/// <summary>窗口形状的基本形状基类。坐标全部相对窗口客户区（0,0 左上 ~ 1,1 右下）。</summary>
public abstract class WindowShapePrimitive
{
    internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>矩形（含正方形）。<see cref="Bounds"/> 为相对坐标包围盒。</summary>
public sealed class WindowShapeRectangle : WindowShapePrimitive
{
    public Rect Bounds { get; }

    public WindowShapeRectangle(Rect bounds)
    {
        if (!Finite(bounds.X) || !Finite(bounds.Y) || !Finite(bounds.Width) || !Finite(bounds.Height) ||
            !Finite(bounds.Right) || !Finite(bounds.Bottom) || bounds.Width <= 0 || bounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        Bounds = bounds;
    }
}

/// <summary>椭圆（含圆：RadiusX == RadiusY）。圆心与半径都是相对坐标。</summary>
public sealed class WindowShapeEllipse : WindowShapePrimitive
{
    public Point Center { get; }
    public double RadiusX { get; }
    public double RadiusY { get; }

    public WindowShapeEllipse(Point center, double radiusX, double radiusY)
    {
        if (!Finite(center.X) || !Finite(center.Y)) throw new ArgumentOutOfRangeException(nameof(center));
        if (!Finite(radiusX) || radiusX <= 0 || !Finite(center.X - radiusX) || !Finite(center.X + radiusX))
            throw new ArgumentOutOfRangeException(nameof(radiusX));
        if (!Finite(radiusY) || radiusY <= 0 || !Finite(center.Y - radiusY) || !Finite(center.Y + radiusY))
            throw new ArgumentOutOfRangeException(nameof(radiusY));
        Center = center;
        RadiusX = radiusX;
        RadiusY = radiusY;
    }
}

/// <summary>
/// 多边形（任意凸凹）。顶点按顺序连接、首尾自动闭合。
///
/// <para>
/// <b>缠绕方向在构造时统一规范为"屏幕坐标下的顺时针"</b>（鞋带公式判号，反向则
/// 整体倒序）—— 这不是美学偏好：各平台按 nonzero 规则做并集，两个反向缠绕的
/// 子路径重叠处会互相抵消（XOR 效果），形状凭空缺一块。规范掉方向后，应用侧
/// 任意顺序给点都是安全的。
/// </para>
/// </summary>
public sealed class WindowShapePolygon : WindowShapePrimitive
{
    public IReadOnlyList<Point> Points { get; }

    public WindowShapePolygon(params Point[] points)
    {
        if (points is null || points.Length < 3)
            throw new ArgumentException("多边形至少需要 3 个顶点。", nameof(points));

        if (points.Any(point => !Finite(point.X) || !Finite(point.Y)))
            throw new ArgumentException("多边形顶点必须是有限坐标。", nameof(points));
        Points = Array.AsReadOnly(NormalizeClockwise(points));
    }

    /// <summary>鞋带公式算有向面积；非正（逆时针/共线退化）时倒序成顺时针。</summary>
    static Point[] NormalizeClockwise(Point[] points)
    {
        double sum = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            sum += a.X * b.Y - b.X * a.Y;
        }

        // 面积为零的退化多边形（全部共线）裁不出任何区域，各平台会得到空 region ——
        // 与"少于 3 个顶点"同罪，早失败。
        if (!Finite(sum) || sum == 0)
            throw new ArgumentException("多边形顶点全部共线，围不出任何面积。", nameof(points));

        if (sum > 0) return points.ToArray();

        var reversed = new Point[points.Length];
        for (int i = 0; i < points.Length; i++)
            reversed[i] = points[points.Length - 1 - i];
        return reversed;
    }
}
