namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// 场景绘制剔除的纯判定函数（阶段三：Android 不透明模式部分重绘的剔除层）。
///
/// <para>
/// <b>设计约束（逐条对应 Paint 的调用姿势）</b>：
/// ① 剔除只跳过元素<b>自身绘制</b>，子树递归照常 —— 子元素可经 RenderTransform 越出
/// 父元素墨迹界，每个子元素有自己的判定（父层只付出一次变换拼接，远低于绘制成本）；
/// ② <see cref="SkipSubtree"/> 是唯一的"连子树一起跳"通道：仅当元素 ClipToBounds 且其
/// 布局界与脏区不相交 —— 子元素被父裁剪传播锁死（与 DrawingDamageTracker.Visit 的
/// 裁剪传播语义一致），不可能可见；
/// ③ 带栅格效果的元素永不剔除 —— 模糊/阴影的合成输出越出墨迹界，漏掉边缘是渲染错误；
/// ④ paramref <c>name=cull</c> 为 null（全失效帧）恒返回不剔除，行为与剔除前逐位一致。
/// </para>
/// </summary>
public static class SceneCuller
{
    /// <summary>
    /// 是否跳过元素<b>自身绘制</b>（子树仍会递归）。
    /// <paramref name="inkBounds"/> 传 null 表示墨迹界未知（LocalInkBounds 为空）——
    /// 无法证明不相关时不剔除。
    /// </summary>
    public static bool ShouldSkipDraw(DrawingTransform sceneTransform, Rect? inkBounds,
        bool hasRasterEffect, Rect? cull)
        => ShouldSkipDraw(sceneTransform, inkBounds, hasRasterEffect, cull, null);

    internal static bool ShouldSkipDraw(DrawingTransform sceneTransform, Rect? inkBounds,
        bool hasRasterEffect, Rect? cull, IReadOnlyList<Rect>? sparse)
    {
        if (cull is not { } region || hasRasterEffect || inkBounds is not { } ink) return false;
        var bounds = TransformBounds(sceneTransform, ink);
        if (!Intersects(bounds, region)) return true;
        if (sparse is null) return false;
        for (var index = 0; index < sparse.Count; index++)
            if (Intersects(bounds, sparse[index])) return false;
        return true;
    }

    /// <summary>
    /// 是否连子树一起跳过：仅 ClipToBounds 元素 —— 它的裁剪矩形随变换传播给子树，
    /// 布局界不碰脏区时子元素不可能可见。
    /// </summary>
    public static bool SkipSubtree(DrawingTransform sceneTransform, bool clipToBounds,
        Rect layoutBounds, bool hasRasterEffect, Rect? cull)
    {
        if (!clipToBounds || hasRasterEffect) return false;
        if (cull is not { } region) return false;
        return !Intersects(TransformBounds(sceneTransform, layoutBounds), region);
    }

    /// <summary>墨迹界口径与 DamageTracker.Visit 一致：裁剪元素用布局界，否则用墨迹界。</summary>
    public static Rect? ResolveInkBounds(bool clipToBounds, Rect layoutBounds, Rect? localInkBounds)
        => clipToBounds ? layoutBounds : localInkBounds;

    internal static Rect TransformBounds(DrawingTransform transform, Rect rectangle)
    {
        if (transform.M12 == 0 && transform.M21 == 0)
        {
            var x1 = transform.M11 * rectangle.Left + transform.OffsetX; var x2 = transform.M11 * rectangle.Right + transform.OffsetX;
            var y1 = transform.M22 * rectangle.Top + transform.OffsetY; var y2 = transform.M22 * rectangle.Bottom + transform.OffsetY;
            return new Rect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
        }
        var a = transform.TransformPoint(new Point(rectangle.Left, rectangle.Top));
        var b = transform.TransformPoint(new Point(rectangle.Right, rectangle.Top));
        var c = transform.TransformPoint(new Point(rectangle.Left, rectangle.Bottom));
        var d = transform.TransformPoint(new Point(rectangle.Right, rectangle.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }

    internal static bool Intersects(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left);
        var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top;
    }
}
