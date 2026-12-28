using global::Android.Graphics;
using global::Android.Graphics.Drawables;
using AndroidRect = global::Android.Graphics.Rect;
using AndroidRectF = global::Android.Graphics.RectF;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 把"填充 Drawable + 一圈描边"合成一个 Drawable。
///
/// <para>
/// <b>为什么需要这层包装，而不是直接给视图设两个 Drawable</b>：
/// Android 的 <c>View</c> 只有<b>一个</b> <c>Background</c> 槽位。要同时画填充与描边，
/// 要么用 <c>LayerDrawable</c>（多层）、要么自己在一个 Drawable 里画两遍。
/// 这里选后者，因为 <c>LayerDrawable</c> 对"内层尺寸"的处理有额外的 inset/padding 语义
/// （它会按层给宿主视图注入 padding），而我们的边框是<b>画在盒子内侧、不改变内容位置</b>的
/// —— 内容位置由 Core 的 <c>Border.ContentInset</c> 在布局阶段就算好了，
/// 平台再插一层 inset 会导致内容被推两次。
/// </para>
///
/// <para>
/// <b>绘制顺序 = z 序</b>：先 <c>fill</c> 后 <c>border</c>。
/// 这与 <see cref="IBorder"/> 里定的规则一致（描边压在填充之上、子视图压在两者之上），
/// 且这里是同一个 Drawable 内部的两步，不依赖任何平台的层叠约定。
/// </para>
///
/// <para>
/// <b>为什么描边用 <c>Paint</c> 手画而不是 <c>GradientDrawable.SetStroke</c></b>：
/// Android 的 <c>GradientDrawable</c> 描边<b>不支持逐边不同的宽度</b>（只有一根统一线宽），
/// 也画不出"只有某一边有边框"这种 Mxui <see cref="Thickness"/> 允许的组合。
/// <c>Paint</c> + <c>RectF</c>/<c>Path</c> 能如实表达四边，代价只是多几行。
/// </para>
///
/// <para>
/// <b>尺寸从哪来</b>：与 <see cref="BrushDrawable"/> 一致 —— Drawable 的 <c>Bounds</c>
/// 由 View 自己在 <c>onSizeChanged</c> 里设，不需要从 Core 的 SetFrame 再喂一遍。
/// </para>
/// </summary>
internal sealed class BorderDrawable : Drawable
{
    // 内层填充（纯色 ColorDrawable / 渐变 BrushDrawable / 贴图 ImageDrawable / null = 没有）。
    //
    // 注意这里<b>只要求"是个 Drawable"</b>——本类只对它做 SetBounds + Draw，
    // 对填充的具体机制一无所知。贴图接进来时圆角、描边、四边不等宽全部自动成立，
    // 零新增代码（这正是当初把填充抽象成 Drawable 换来的收益）。
    readonly Drawable? _fill;

    // 描边参数。已由 handler 侧钳制成非负。
    readonly Thickness _thickness;
    readonly Color _color;
    readonly CornerRadius _cornerRadius;

    Paint? _borderPaint;
    Paint? _fillPaint;

    public BorderDrawable(Drawable? fill, Thickness thickness, Color color, CornerRadius cornerRadius)
    {
        _fill = fill;
        _thickness = thickness;
        _color = color;
        _cornerRadius = cornerRadius;
    }

    /// <summary>
    /// 透明度取填充与描边的<b>合成</b>结果。Drawable 的 <c>Opacity</c> 只影响 Android 是否需要
    /// 为这一层额外合成，报保守值（半透明）不会出错，报错了才会花屏 —— 所以带 alpha 一律报半透明。
    ///
    /// <para>
    /// <b>2026-09 修</b>：原实现只看描边颜色（<c>_color.A</c>），<b>完全没看内层填充</b> ——
    /// 于是"半透明纯色填充 + 不透明描边"这种组合会被报成 <c>Opaque</c>，
    /// 与上面那句承诺正好相反。半透明 PNG 的贴图填充同样会撞上。
    /// </para>
    ///
    /// <para>
    /// 判据取 <c>!= Opaque</c> 而不是 <c>== Translucent</c>：内层可能报 <c>Transparent</c>（-2）
    /// 或 <c>Unknown</c>（0），前者是"全透"、后者是"不知道"。两者都<b>不是</b>"确定不透明"，
    /// 所以一律按保守值报。报保守值只是多合成一层，没有正确性代价。
    /// </para>
    /// </summary>
    public override int Opacity
    {
        get
        {
            if (_fill is not null && _fill.Opacity != (int)Format.Opaque)
                return (int)Format.Translucent;

            return _color.A < 255 ? (int)Format.Translucent : (int)Format.Opaque;
        }
    }

    public override void Draw(Canvas canvas)
    {
        var bounds = Bounds;
        if (bounds is null || bounds.Width() <= 0 || bounds.Height() <= 0) return;

        // 填充在下。内层 Drawable 要用同一份 bounds —— 边框是画在内侧的，
        // 不占额外的空间，两者共用整个盒子。
        // （Drawable 的 SetBounds 只有 int 四参重载在派生类型上可见，所以这里拆开传。）
        // 圆角非 0 时填充不能直接交给内层 Drawable —— ColorDrawable / BrushDrawable
        // 都是矩形通道，必须在这里按圆角画（见 DrawRoundedFill）。
        if (_fill is not null)
        {
            if (_cornerRadius.IsZero)
            {
                _fill.SetBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
                _fill.Draw(canvas);
            }
            else
            {
                DrawRoundedFill(canvas, bounds, _fill);
            }
        }

        DrawBorder(canvas, bounds);
    }

    /// <summary>
    /// 按圆角画填充 —— <c>IBorder.CornerRadius</c> 契约里"圆角同时作用于描边与填充"的
    /// Android 落地就在这里。
    ///
    /// <para>
    /// <b>纯色走 <c>Paint</c> 直接画路径</b>：<c>Canvas.ClipPath</c> 的边缘<b>没有抗锯齿</b>，
    /// 而 <c>Paint</c> + <c>AntiAlias</c> 有 —— 没有描边盖住边缘时差别肉眼可见。
    /// </para>
    ///
    /// <para>
    /// <b>渐变等其余 Drawable 只能 <c>ClipPath</c></b>：内层的 <see cref="BrushDrawable"/>
    /// 自带 shader 几何，唯一不侵入它内部实现的通用路就是整层裁剪。
    /// 边缘锯齿被描边盖住（有描边时）或轻微可见（无描边时）——
    /// 后者是 <c>ClipPath</c> 的真实平台边界，写在这里而不是假装没有。
    /// </para>
    /// </summary>
    void DrawRoundedFill(Canvas canvas, AndroidRect bounds, Drawable fill)
    {
        float x = bounds.Left;
        float y = bounds.Top;
        float w = bounds.Width();
        float h = bounds.Height();

        if (fill is ColorDrawable solid)
        {
            var paint = _fillPaint ??= CreateFillPaint();
            paint.Color = solid.Color;
            using var path = BuildRoundedRectPath(x, y, w, h, _cornerRadius);
            canvas.DrawPath(path, paint);
            return;
        }

        using var clip = BuildRoundedRectPath(x, y, w, h, _cornerRadius);
        canvas.Save();
        canvas.ClipPath(clip);
        fill.SetBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fill.Draw(canvas);
        canvas.Restore();
    }

    /// <summary>
    /// 四边等宽且无圆角时走 <c>DrawRect</c> 快路径；否则拼一条闭合 <c>Path</c>。
    ///
    /// <para>
    /// <b>描边矩形要向内收缩半个笔画宽</b>：Android 的 <c>Paint.Style.Stroke</c>
    /// 与 GDI+ 一样是<b>以路径为中心</b>向两侧各画半个线宽。若按盒子外边界画，
    /// 外圈一半会落到 bounds 之外被裁掉，看起来比设定值细一半。
    /// </para>
    ///
    /// <para>
    /// <b>四边不等宽只能用一条路径</b>：Android 的 <c>Path</c> 只有一支 <c>Paint</c>，
    /// 无法逐边设宽。真实的四边不等宽（例如只要左边框）用"四条独立的线段"来画 ——
    /// 见下面 <see cref="DrawUnevenBorder"/>。
    /// </para>
    /// </summary>
    void DrawBorder(Canvas canvas, AndroidRect bounds)
    {
        double maxThickness = Math.Max(
            Math.Max(_thickness.Left, _thickness.Top),
            Math.Max(_thickness.Right, _thickness.Bottom));
        if (maxThickness <= 0d || _color.A == 0) return;

        // 画笔按需创建、跨帧复用。颜色与线宽每次现填，所以复用是安全的。
        var paint = _borderPaint ??= CreatePaint();
        paint.Color = _color;

        bool uniform = _thickness.Left == _thickness.Top
                    && _thickness.Top == _thickness.Right
                    && _thickness.Right == _thickness.Bottom;

        if (uniform && _cornerRadius.IsZero)
        {
            float w = (float)_thickness.Left;
            float half = w / 2f;
            float rw = bounds.Width() - w;
            float rh = bounds.Height() - w;
            if (rw < 0f || rh < 0f) return;

            paint.StrokeWidth = w;
            paint.SetStyle(Paint.Style.Stroke);
            canvas.DrawRect(
                bounds.Left + half, bounds.Top + half,
                bounds.Left + half + rw, bounds.Top + half + rh,
                paint);
            return;
        }

        // 圆角走路径；四边不等宽但无圆角时走四条独立线段
        // （同一支笔按最大线宽描出来是 Android 单支笔的真实边界，
        //   而四条线段能如实表达逐边宽度 —— 见 DrawUnevenBorder 的注释）。
        if (_cornerRadius.IsZero && !uniform)
        {
            DrawUnevenBorder(canvas, bounds, paint);
            return;
        }

        DrawRoundedBorder(canvas, bounds, uniform, paint);
    }

    /// <summary>
    /// 圆角描边。半径钳制到"半宽 / 半高"—— 与 CSS / WPF 同一条规则，
    /// 否则用户设了比盒子还大的圆角时会画出交叠的弧。
    /// </summary>
    void DrawRoundedBorder(Canvas canvas, AndroidRect bounds, bool uniform, Paint borderPaint)
    {
        float penWidth = uniform
            ? (float)_thickness.Left
            : (float)Math.Max(
                Math.Max(_thickness.Left, _thickness.Top),
                Math.Max(_thickness.Right, _thickness.Bottom));

        float half = penWidth / 2f;
        float x = bounds.Left + half;
        float y = bounds.Top + half;
        float w = bounds.Width() - penWidth;
        float h = bounds.Height() - penWidth;
        if (w < 0f || h < 0f) return;

        // 圆角几何（钳制规则、弧的拼法）与填充共用同一个 BuildRoundedRectPath。
        using var path = BuildRoundedRectPath(x, y, w, h, _cornerRadius);

        borderPaint.StrokeWidth = penWidth;
        borderPaint.SetStyle(Paint.Style.Stroke);
        canvas.DrawPath(path, borderPaint);
    }

    /// <summary>
    /// 拼一条圆角矩形路径（八段弧 + 直线闭合）。填充与描边共用 ——
    /// 描边侧先内缩半个笔画宽再调进来，填充侧原样传整个 bounds，
    /// 两处的圆角几何因此永远一致。
    ///
    /// <para>
    /// 半径钳制到"半宽 / 半高"—— 与 CSS / WPF 同一条规则，
    /// 否则用户设了比盒子还大的圆角时会画出交叠的弧。
    /// </para>
    ///
    /// <para>
    /// Android 的 <c>Path</c> 没有"自动连直线"（不像 GDI+ 的 <c>ArcTo</c> 会补上），
    /// 所以要显式 <c>MoveTo</c>/<c>LineTo</c> 才能闭合。
    /// 类型写全名：<c>System.IO.Path</c> 与 <c>Android.Graphics.Path</c> 同名（CS0104）。
    /// </para>
    /// </summary>
    static global::Android.Graphics.Path BuildRoundedRectPath(
        float x, float y, float w, float h, CornerRadius cornerRadius)
    {
        float maxR = Math.Min(w, h) / 2f;
        float tl = Math.Min(Math.Max(0f, (float)cornerRadius.TopLeft), maxR);
        float tr = Math.Min(Math.Max(0f, (float)cornerRadius.TopRight), maxR);
        float br = Math.Min(Math.Max(0f, (float)cornerRadius.BottomRight), maxR);
        float bl = Math.Min(Math.Max(0f, (float)cornerRadius.BottomLeft), maxR);

        var path = new global::Android.Graphics.Path();
        path.MoveTo(x + tl, y);
        path.LineTo(x + w - tr, y);
        if (tr > 0f) path.ArcTo(new AndroidRectF(x + w - tr * 2f, y, x + w, y + tr * 2f), -90f, 90f, false);
        path.LineTo(x + w, y + h - br);
        if (br > 0f) path.ArcTo(new AndroidRectF(x + w - br * 2f, y + h - br * 2f, x + w, y + h), 0f, 90f, false);
        path.LineTo(x + bl, y + h);
        if (bl > 0f) path.ArcTo(new AndroidRectF(x, y + h - bl * 2f, x + bl * 2f, y + h), 90f, 90f, false);
        path.LineTo(x, y + tl);
        if (tl > 0f) path.ArcTo(new AndroidRectF(x, y, x + tl * 2f, y + tl * 2f), 180f, 90f, false);
        path.Close();
        return path;
    }

    /// <summary>
    /// 四边不等宽（且无圆角）的描边：四条独立的线段，各自用自己那一侧的线宽。
    ///
    /// <para>
    /// 每条线段都要沿自己那一侧向内缩半个线宽 —— 否则该侧外缘被裁掉。
    /// 线段之间用"半个线宽"的错位对齐，让相邻两侧在角上刚好接住
    /// （这是 CSS <c>border</c> 的斜接语义在本平台最接近的近似：
    /// Android 没有"斜接角"的一步 API，两条线段的端点会有一个小台阶）。
    /// </para>
    /// </summary>
    void DrawUnevenBorder(Canvas canvas, AndroidRect bounds, Paint borderPaint)
    {
        borderPaint.SetStyle(Paint.Style.Stroke);

        float l = bounds.Left;
        float t = bounds.Top;
        float r = bounds.Right;
        float b = bounds.Bottom;

        float tw = (float)_thickness.Top;
        float rw = (float)_thickness.Right;
        float bw = (float)_thickness.Bottom;
        float lw = (float)_thickness.Left;

        // 上边：从左内缩 lw/2 到右内缩 rw/2，竖直位置内缩 tw/2。
        if (tw > 0f)
        {
            borderPaint.StrokeWidth = tw;
            canvas.DrawLine(l + lw / 2f, t + tw / 2f, r - rw / 2f, t + tw / 2f, borderPaint);
        }

        if (bw > 0f)
        {
            borderPaint.StrokeWidth = bw;
            canvas.DrawLine(l + lw / 2f, b - bw / 2f, r - rw / 2f, b - bw / 2f, borderPaint);
        }

        if (lw > 0f)
        {
            borderPaint.StrokeWidth = lw;
            canvas.DrawLine(l + lw / 2f, t + tw / 2f, l + lw / 2f, b - bw / 2f, borderPaint);
        }

        if (rw > 0f)
        {
            borderPaint.StrokeWidth = rw;
            canvas.DrawLine(r - rw / 2f, t + tw / 2f, r - rw / 2f, b - bw / 2f, borderPaint);
        }
    }

    /// <summary>
    /// 描边画笔只创建一次：颜色与线宽都是每次 <c>Draw</c> 现填的，
    /// 画笔对象本身不带尺寸依赖，可以安全复用。
    /// </summary>
    Paint CreatePaint()
    {
        var paint = new Paint();
        paint.SetStyle(Paint.Style.Stroke);
        // 抗锯齿：圆角不加会看到明显锯齿（GDI+ 那边同理 —— 它的形状绘制默认
        // 也是 SmoothingMode.None，需要显式打开，见 WinForms PanelHandler.OnPanelPaint）。
        paint.AntiAlias = true;
        return paint;
    }

    /// <summary>
    /// 圆角纯色填充的画笔。与描边画笔同理：颜色每次 Draw 现填，
    /// 画笔对象不带尺寸依赖，跨帧复用是安全的。
    /// </summary>
    Paint CreateFillPaint()
    {
        var paint = new Paint();
        paint.SetStyle(Paint.Style.Fill);
        paint.AntiAlias = true;
        return paint;
    }

    /// <summary>
    /// 尺寸变了不作废画笔 —— 本 Drawable 的描边只依赖 <c>Bounds</c>（每次 Draw 现读），
    /// 不像 <see cref="BrushDrawable"/> 需要按 bounds 重建 shader。
    /// 内层填充自己管自己的 bounds 作废。
    /// </summary>
    protected override void OnBoundsChange(AndroidRect bounds)
    {
        if (_fill is not null) _fill.SetBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    public override void SetAlpha(int alpha)
    {
        _fill?.SetAlpha(alpha);
        if (_borderPaint is not null) _borderPaint.Alpha = alpha;
        InvalidateSelf();
    }

    /// <summary>
    /// 色彩滤镜：刻意留空，理由与 <see cref="BrushDrawable"/> 相同 ——
    /// 框架从不给背景下发滤镜，"接受了却不生效"比"明确不支持"更难查。
    /// </summary>
    public override void SetColorFilter(ColorFilter? colorFilter)
    {
    }

    /// <summary>
    /// 释放内层填充。Drawable 是 native 资源，包装层被回收时要把它一起带上。
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _borderPaint?.Dispose();
            _borderPaint = null;
            _fillPaint?.Dispose();
            _fillPaint = null;
            _fill?.Dispose();
        }

        base.Dispose(disposing);
    }
}
