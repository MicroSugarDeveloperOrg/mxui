using global::Android.Graphics;
using global::Android.Graphics.Drawables;
using MicroSugar.Mxui.Media;
using AndroidRect = global::Android.Graphics.Rect;
using AndroidRectF = global::Android.Graphics.RectF;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 画 <see cref="ImageBrush"/> 的 Drawable：把 <see cref="ImageProjection"/> 算出的
/// "源图哪一块 → 盒子哪个矩形"直接交给 <c>Canvas.DrawBitmap(src, dst)</c>。
///
/// <para>
/// <b>为什么不把图像塞进现成的 <see cref="BrushDrawable"/></b>（渐变那样两形态合一）：
/// 那边合并两种渐变的理由是"宿主差异只在造哪个 shader，都是 shader 路"。
/// 图像走的是<b>另一套绘制机制</b>（<c>DrawBitmap</c> 而不是 <c>Paint.Shader</c>），
/// 还要额外带 <c>Bitmap</c>、<c>density</c> 与解码状态。塞进去只会让它变成三形态联合，
/// 收益为零。两边共用的东西（<c>Bounds</c> 自己送上门、<c>SetAlpha</c> 语义、
/// <c>SetColorFilter</c> 空实现）本来就靠基类契约，不靠同处一个文件。
/// </para>
///
/// <para>
/// <b>为什么不需要 <c>BitmapShader</c> + <c>Matrix</c></b>：那是本结构定型之前的旧方案。
/// <c>Canvas.DrawBitmap(Bitmap, Rect src, RectF dst, Paint)</c> 的入参形状与
/// <see cref="ImageProjection"/> 的 <c>SourceRectPx</c> / <c>DestRectPx</c>
/// <b>逐字对应</b>，绕 <c>BitmapShader</c> 还得把这两个矩形再翻译成一套 3×3 矩阵，纯属自找。
/// （渐变的径向分支用 <c>LocalMatrix</c> 是因为 <c>RadialGradient</c> 没有"椭圆半径"入参、
/// 别无选择；贴图这边有得选。）
/// </para>
///
/// <para>
/// <b>四档全部自绘，没有"原生快路径"档</b>：Android 的 <c>BitmapDrawable</c> + <c>Gravity</c>
/// 确实能表达 <c>Fill</c>（<c>Gravity.apply</c> 的 <c>FILL</c> 分支把矩形直接铺满 bounds、
/// 忽略自身尺寸）与 <c>None</c>（<c>CENTER</c> 分支），但<b>表达不了 contain / cover</b>；
/// 而 <c>None</c> 那条路的尺寸是 <c>bitmap.Width × mTargetDensity ÷ bitmap.Density</c> ——
/// <b>两个输入都不在我们手里</b>（分别由解码方式与 <c>BitmapDrawable</c> 的构造重载决定），
/// 与 Core 的"图像像素 = 逻辑单位"构成第二条密度权威。四条路走同一套算术才是单一口径。
/// </para>
///
/// <para>
/// <b>命名遮蔽提醒</b>：<c>Rect</c> 会被 <c>MicroSugar.Mxui.Rect</c> 静默遮蔽
/// （本命名空间嵌套在 <c>MicroSugar.Mxui</c> 之下，外层命名空间优先于 using），
/// 而裸写 <c>Android.Graphics.Rect</c> 又会被解析成
/// <c>MicroSugar.Mxui.Android.Graphics.Rect</c>。所以走别名 + <c>global::</c>。
/// </para>
/// </summary>
internal sealed class ImageDrawable : Drawable
{
    readonly Bitmap _bitmap;
    readonly ImageBrush _brush;

    /// <summary>
    /// 本机密度（1 逻辑像素 = 多少个物理像素）。<b>构造期定死</b>，不在每次 <c>Draw</c> 现查。
    ///
    /// <para>
    /// 为什么定死是安全的：密度只与屏幕 dpi / 显示缩放有关，<b>不随窗口尺寸或旋转变化</b>；
    /// 而真正会变的 <c>Bounds</c> 每次 <c>OnBoundsChange</c> 都重读。两者分工明确。
    /// </para>
    /// <para>
    /// 这也是刻意<b>不持 <c>Context</c></b> 的原因：持 Activity 的 <c>Context</c>
    /// 是 Android 侧最常见的泄漏形态，而这里的全部需求只是这一个 <c>float</c>。
    /// </para>
    /// </summary>
    readonly float _density;

    /// <summary>
    /// 绘制画笔。跨帧复用是安全的 —— 它只带 <c>Alpha</c> 与重采样开关，不带尺寸依赖
    /// （几何每次都现算）。与 <see cref="BrushDrawable"/> 的 <c>_paint</c> 不同，
    /// 这里<b>不需要</b>在 <c>OnBoundsChange</c> 里作废：那个缓存的失效原因是 shader 几何
    /// 由 bounds 构造而来，而我们每帧直接算矩形，没有任何"过期的几何"可留。
    /// </summary>
    Paint? _paint;

    /// <summary>Drawable 自带的整体透明度（View 做淡入淡出时会调 <c>SetAlpha</c>）。</summary>
    int _alpha = 255;

    /// <param name="bitmap">已解码的位图。<b>本类只是借用，绝不 Dispose / Recycle 它</b>（见下）。</param>
    /// <param name="brush">提供 <see cref="ImageStretch"/> 语义。</param>
    /// <param name="density">
    /// 本机密度。传 0 或负值时按 1 处理 —— 取不到 Context 时 <c>Dpi.Of</c> 会返回 1，
    /// 但这里再兜一次，避免除零把盒子算成无穷大后静默不画（那时症状是"图不见了"，
    /// 而原因在密度上，极难反推）。
    /// </param>
    public ImageDrawable(Bitmap bitmap, ImageBrush brush, float density)
    {
        _bitmap = bitmap;
        _brush = brush;
        _density = density > 0f ? density : 1f;
    }

    /// <summary>
    /// 告诉 Android 这张图透不透。问位图自己的 <c>HasAlpha</c> 而不是猜 ——
    /// Android 会据此决定是否为这一层额外合成，报保守值（半透明）不会出错，报错了才会花屏。
    /// </summary>
    public override int Opacity
        => _bitmap.HasAlpha ? (int)Format.Translucent : (int)Format.Opaque;

    public override void Draw(Canvas canvas)
    {
        var bounds = Bounds;
        if (bounds is null || bounds.Width() <= 0 || bounds.Height() <= 0) return;

        // 物理 bounds → 逻辑盒子。ImageProjection 的契约是<b>逻辑像素</b>（见其类型注释）。
        var box = new Size(bounds.Width() / _density, bounds.Height() / _density);

        // 图像的自然像素数被当作<b>逻辑单位</b>用 —— 与 CSS 的 background-size:auto、
        // 以及 WinForms 侧 ImagePainter 是同一条语义。既不用 bitmap.Density，
        // 也不做任何预处理缩放（解码时不传 Options，见 ImageDecoder）。
        var natural = new Size(_bitmap.Width, _bitmap.Height);

        var projection = ImageProjection.Project(_brush, natural, box);
        if (projection.IsDegenerate) return;

        var dest = projection.DestRectPx;

        // 逻辑矩形 → 物理矩形。这里必须乘 density：投影的产物与实际绘制坐标不同单位
        //（WinForms 侧踩过同一处 —— GDI+ 坐标是物理的，而 ImageProjection 给的是逻辑的）。
        using var src = new AndroidRect(0, 0, _bitmap.Width, _bitmap.Height);
        using var dst = new AndroidRectF(
            (float)(dest.X * _density),
            (float)(dest.Y * _density),
            (float)((dest.X + dest.Width) * _density),
            (float)((dest.Y + dest.Height) * _density));

        var paint = _paint ??= CreatePaint();
        paint.Alpha = _alpha;

        // 溢出裁剪：四档一律裁，不是"只裁会溢出的两档"。
        // UniformToFill 与"图比盒子大的 None"必然让 dst 越界，那是<b>正常情况</b>
        //（ImageProjection 的类型注释明写"不要假定它在盒内"）。
        // 为什么不省这两档：Drawable.Draw(canvas) 拿到的 canvas <b>没有按 bounds 裁过</b>
        //（View.drawBackground 只做 setBounds + draw，不 clip），通常被父容器的
        // clipChildren 兜住 —— 但那是<b>依赖别人的策略</b>。矩形裁剪是直线、无锯齿，
        // 成本只是一次 Save/Restore。与 iOS/macOS 那轮"MasksToBounds 四档全开"
        // 也是同一套决策，省得将来两边对不上账。
        canvas.Save();
        canvas.ClipRect(bounds);
        // src 传整张图（四种 Stretch 目前都取全图，SourceRectPx 是为将来的
        // 裁剪/九宫格语义预留的位置），缩放由 src→dst 的尺寸差完成。
        canvas.DrawBitmap(_bitmap, src, dst, paint);
        canvas.Restore();
    }

    /// <summary>
    /// 尺寸变了<b>不做任何事</b>：本类的几何每帧从当前 <c>Bounds</c> 现算，
    /// 没有任何依赖尺寸的缓存要作废 —— 这是"不做投影缓存"换来的简化
    ///（对照 <see cref="BrushDrawable"/>：它必须在这里作废 shader 画笔）。
    ///
    /// <para>
    /// 不缓存投影的理由：<c>Project</c> 是纯算术（几次乘除），每帧额外造一个 <c>Rect</c>
    /// 与一个 <c>RectF</c>，比在"作废—重算"之间维护一个状态机简单得多、出错面小得多。
    /// 若日后实测发现动画场景有 GC 压力，再照 <c>BrushDrawable._paint</c> 那个模式加缓存 ——
    /// 现在加是过早优化。
    /// </para>
    /// </summary>
    protected override void OnBoundsChange(AndroidRect bounds)
    {
    }

    public override void SetAlpha(int alpha)
    {
        if (_alpha == alpha) return;
        _alpha = alpha;
        InvalidateSelf();
    }

    /// <summary>
    /// 色彩滤镜：刻意留空，理由与 <see cref="BrushDrawable"/> 相同 ——
    /// 框架没有任何地方会给背景下发滤镜，"接受了却不生效"比"明确不支持"更难查。
    /// </summary>
    public override void SetColorFilter(ColorFilter? colorFilter)
    {
    }

    /// <summary>
    /// 只放掉自己的画笔。<b>⚠️ 绝不 Dispose / Recycle <see cref="_bitmap"/></b> ——
    /// 它由 <see cref="ImageDecoder"/> 解码、可能还被别的 Drawable 引用，
    /// 本类只是借用。回收时机一旦与"最后一个引用消失"错位，native 侧已回收而托管侧还在画，
    /// <c>DrawBitmap</c> 会直接抛。
    ///
    /// <para>
    /// 与 WinForms 侧刻意不同：那边 <c>ImagePainter</c> 显式 Dispose 位图，因为 GDI+ 的
    /// <c>Bitmap</c> 是纯非托管句柄，不 Dispose 就是泄漏。Android 的位图像素在 native heap、
    /// 由 GC 统一释放，显式回收反而是制造悬崖。<b>各平台按自己的所有权模型来。</b>
    /// </para>
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _paint?.Dispose();
            _paint = null;
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// 位图绘制画笔。<c>FilterBitmap</c> 显式打开（其实也是默认值）——
    /// 写出来是为了标明这里<b>没有</b>别的重采样旋钮可用。
    ///
    /// <para>
    /// <b>平台边界（不假装处理了）</b>：Android 的 <c>Paint</c> 只有"滤波开/关"这一档，
    /// 没有 WinForms <c>HighQualityBicubic</c> 那种插值质量等级。
    /// 放大时双线性明显偏糊，缩小比例大时（<c>UniformToFill</c> 常见）会有摩尔纹。
    /// </para>
    /// </summary>
    static Paint CreatePaint()
    {
        var paint = new Paint();
        paint.FilterBitmap = true;
        return paint;
    }
}
