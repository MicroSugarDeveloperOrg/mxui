using global::Android.Graphics;
using global::Android.Graphics.Drawables;
using MicroSugar.Mxui.Media;
using AndroidRect = global::Android.Graphics.Rect;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 用 Android 的渐变 shader 画 <see cref="LinearGradientBrush"/> 或
/// <see cref="RadialGradientBrush"/> 的 Drawable。
///
/// <para>
/// <b>两种渐变合并在同一个类里</b>：Android 的背景只能挂一个 <c>Drawable</c>，
/// 而圆角包装层（<see cref="BorderDrawable"/>）消费填充时走的是
/// <c>fill.SetBounds(...)</c> + <c>fill.Draw(canvas)</c> 这条通用路，
/// 对填充的具体类型一无所知。拆成两个类只会让包装层的 <c>_fill</c> 字段
/// 变成联合类型，却换不来任何收益 —— 两种渐变的宿主差异只在于"造哪个 shader"。
/// </para>
///
/// <para>
/// <b>为什么不用现成的 <c>GradientDrawable</c></b>：它确实自伸缩、用起来最省事，
/// 但它的方向只能是 8 个固定值（<c>Orientation</c> 枚举），表达不了任意角度 ——
/// 而 Mxui 的 Brush 用的是任意起止点。<c>LinearGradient</c> shader 收的是
/// "两个端点 + 沿途比例"，正好是 <see cref="LinearGradientProjection"/> 的产物形状。
/// </para>
///
/// <para>
/// <b>为什么不需要 SetFrame 通路</b>：Drawable 的 <c>setBounds</c> 由 View 自己在尺寸变化时调
/// （<c>View.onSizeChanged</c> 里对 background 调 <c>setBounds(0, 0, w, h)</c>），
/// 所以它天然知道自己的真实尺寸 —— 尺寸同步是平台自己送上门来的，不用我们从 Core 的
/// SetFrame 再喂一遍。<see cref="OnBoundsChange"/> 里把缓存作废即可。
/// </para>
///
/// <para>
/// <b>命名遮蔽提醒</b>：本文件用别名的原因是 <c>Rect</c> 会被
/// <c>MicroSugar.Mxui.Rect</c> 静默遮蔽（Bridge 的命名空间嵌套在 <c>MicroSugar.Mxui</c> 之下，
/// 外层命名空间优先于 using），而裸写 <c>Android.Graphics.Rect</c> 又会被解析成
/// <c>MicroSugar.Mxui.Android.Graphics.Rect</c> 这个不存在的相对路径。所以走 <c>global::</c>。
/// </para>
/// </summary>
internal sealed class BrushDrawable : Drawable
{
    // 两种形态只有一个非 null。用两个字段而不是一个 Brush + 类型判断，
    // 是为了让 Draw 热路径上的分支最少 —— 而且构造期就定死了形态，运行期不可能变。
    readonly LinearGradientBrush? _linear;
    readonly RadialGradientBrush? _radial;

    // shader 的几何依赖 bounds，尺寸一变就得重建 —— 缓存是为了避免同尺寸下反复构造。
    Paint? _paint;

    // Drawable 自带的整体透明度（View 做淡入淡出时会调 SetAlpha），与色标自身的 alpha 相乘。
    int _alpha = 255;

    public BrushDrawable(LinearGradientBrush gradient)
    {
        _linear = gradient;
    }

    public BrushDrawable(RadialGradientBrush gradient)
    {
        _radial = gradient;
    }

    /// <summary>
    /// 告诉 Android 这个背景透不透。返回值取 <see cref="Format"/> 里的那两个负常量
    /// （<c>-1</c> 不透明 / <c>-3</c> 半透明）—— 这不是形式主义：Android 会据此决定
    /// 是否需要为这一层额外合成。有色标带 alpha 就报半透明。
    /// </summary>
    public override int Opacity
    {
        get
        {
            var stops = Stops;
            foreach (var stop in stops)
            {
                if (stop.Color.A < 255) return (int)Format.Translucent;
            }

            return (int)Format.Opaque;
        }
    }

    /// <summary>当前形态的色标序列。构造期已保证只有一个非 null。</summary>
    IReadOnlyList<GradientStop> Stops
        => _linear is not null ? (IReadOnlyList<GradientStop>)_linear.GradientStops : _radial!.GradientStops;

    /// <summary>
    /// 把 <see cref="Media.Color"/> 按 Android 的 ARGB 打包成一个 <c>int</c>。
    /// 通道顺序与我们的 <c>Color</c> 一致，只是要移位。两种渐变共用。
    ///
    /// <para>
    /// 参数类型写全名：本文件 <c>using global::Android.Graphics;</c> 带进来了
    /// <c>Android.Graphics.Color</c>，与 <c>MicroSugar.Mxui.Media.Color</c> 构成
    /// CS0104 二义（实测踩到），裸写 <c>Color</c> 过不了编译。
    /// </para>
    /// </summary>
    static int PackColor(in MicroSugar.Mxui.Media.Color c)
        => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;

    public override void Draw(Canvas canvas)
    {
        var bounds = Bounds;
        if (bounds is null || bounds.Width() <= 0 || bounds.Height() <= 0) return;

        _paint ??= CreatePaint(bounds);
        if (_paint is null) return;

        _paint.Alpha = _alpha;
        canvas.DrawRect(bounds, _paint);
    }

    /// <summary>
    /// 尺寸变了就作废缓存的画笔。这是本方案里"跟随布局"的全部代价 ——
    /// 不作废的话，shader 的几何会一直停在首次绘制时的尺寸上，
    /// 表现为"窗口拉伸后渐变还是老样子"。
    /// </summary>
    protected override void OnBoundsChange(AndroidRect bounds)
    {
        _paint?.Dispose();
        _paint = null;
    }

    public override void SetAlpha(int alpha)
    {
        if (_alpha == alpha) return;
        _alpha = alpha;
        InvalidateSelf();
    }

    /// <summary>
    /// 色彩滤镜：刻意留空。<see cref="Drawable"/> 要求必须实现它，
    /// 但框架没有任何地方会给背景下发滤镜 —— "接受了却不生效"比"明确不支持"更难查，
    /// 所以这里空实现并在注释里说清，而不是假装处理了。
    /// </summary>
    public override void SetColorFilter(ColorFilter? colorFilter)
    {
    }

    Paint? CreatePaint(AndroidRect bounds)
    {
        // Android 的 bounds 是物理像素，而 Core 的尺寸是逻辑像素 —— 这里<b>不需要</b>换算：
        // 投影里方向/半径比例/色标比例都是尺度无关的，像素几何随盒子线性缩放，
        // 用物理像素算出来的正是物理像素该有的样子。
        var box = new Size(bounds.Width(), bounds.Height());

        var shader = _linear is not null
            ? CreateLinearShader(_linear, box)
            : _radial is not null ? CreateRadialShader(_radial, box) : null;

        if (shader is null) return null;

        var paint = new Paint();
        paint.SetShader(shader);
        return paint;
    }

    /// <summary>
    /// 线性渐变：把投影出的像素轴线端点交给 <c>LinearGradient</c>。
    /// </summary>
    static Shader? CreateLinearShader(LinearGradientBrush gradient, Size box)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box); // standard SpreadMethod
        var projection = LinearGradientProjection.Project(gradient, box);

        var stops = projection.GradientStops;
        if (stops.Count < 2) return null;

        var start = projection.AxisStart;
        var end = projection.AxisEnd;
        if (start.Equals(end)) return null;   // 还没布局，画不出有意义的东西

        var colors = new int[stops.Count];
        var positions = new float[stops.Count];
        for (int i = 0; i < stops.Count; i++)
        {
            colors[i] = PackColor(stops[i].Color);
            positions[i] = (float)stops[i].Offset;
        }

        // Clamp：色标本来就允许不铺满 [0,1]（渐变只占元素一部分），
        // 轴以外的部分按最近的端色延伸 —— 这与 CSS 的行为、以及 WinForms 那边
        // "被迫补齐两端"的视觉效果完全一致。
        // 那个 `!`：绑定的 TileMode.Clamp 被标成了可空，但它是个静态单例，实际不会是 null。
        return new LinearGradient(
            (float)start.X, (float)start.Y, (float)end.X, (float)end.Y,
            colors, positions, Shader.TileMode.Clamp!);
    }

    /// <summary>
    /// 径向渐变：单圆 <c>RadialGradient</c> + <c>LocalMatrix</c> 非等比缩放。
    ///
    /// <para>
    /// <b>为什么不用双圆构造表达椭圆</b>：<c>RadialGradient</c> 的双圆重载
    /// （<c>startX/Y/startRadius → endX/Y/endRadius</c>）确实能一步画出焦点偏移 + 椭圆，
    /// 但它<b>只收 <c>Int64[]</c> 色标</b>（已用 Cecil 核对全部五个重载的签名），
    /// 与本类现有的 <c>int</c> 打包路径对不上，得为此单独维护一套颜色数组。
    /// 而矩阵缩放只要一行，且缩放出的椭圆在几何上是精确的 ——
    /// <c>LocalMatrix</c> 作用于 shader 的<b>输入坐标</b>，把 X 压扁就得到 X 向半径更短的椭圆。
    /// </para>
    ///
    /// <para>
    /// <b>焦点偏移怎么处理</b>：单圆构造的圆心就是焦点，所以
    /// <see cref="RadialGradientBrush.Origin"/> 在这条路上<b>无法表达</b> ——
    /// 这与 iOS / macOS 的降级是同一个理由、同一份代价，已在
    /// <see cref="RadialGradientBrush"/> 的类型注释里声明为契约。
    /// 圆心与焦点重合（默认）时本路径精确；不重合时按"焦点 = 圆心"渲染，
    /// 而不是硬凑一个看起来像但不准的近似。
    /// </para>
    ///
    /// <para>
    /// <b>矩阵怎么算</b>：shader 坐标以 <c>(0,0)</c> 为圆心。
    /// 先把坐标系原点搬到盒子里的圆心（平移 <c>cx, cy</c>），
    /// 再用一个单位圆 shader 的半径 <c>1</c> 放大到目标像素半径。
    /// 由于 X 与 Y 的缩放因子不同（<c>rx</c> vs <c>ry</c>），得到的正是椭圆；
    /// 若 <c>rx == ry</c> 则退化成正圆。
    /// </para>
    ///
    /// <para>
    /// <b>为什么半径用 <c>max(rx, ry)</c> 而另一轴靠矩阵缩小</b>：
    /// 单圆 shader 的半径只是一个缩放基准，取大值再压小轴可以避免"小轴被放大到模糊"
    /// （shader 内部按半径归一化的精度更高）。两者数学上等价，但取大值在极端宽高比下
    /// 数值更稳，也不会让半径小于 1 像素而丢掉渐变。
    /// </para>
    /// </summary>
    static Shader? CreateRadialShader(RadialGradientBrush gradient, Size box)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box);
        var projection = RadialGradientProjection.Project(gradient, box);

        var stops = projection.GradientStops;
        if (stops.Count < 2) return null;

        // 半径为 0 = 还没布局（宽或高为 0）。Android 的 RadialGradient 在半径 0 时会抛，
        // 而且硬画也画不出任何东西 —— 直接放弃本次绘制，等真实布局到来再画。
        if (projection.RadiusXPx <= 0d || projection.RadiusYPx <= 0d) return null;

        var colors = new int[stops.Count];
        var positions = new float[stops.Count];
        for (int i = 0; i < stops.Count; i++)
        {
            colors[i] = PackColor(stops[i].Color);
            positions[i] = (float)stops[i].Offset;
        }

        // 半径基准取较大的那一轴，另一轴交给矩阵压扁 —— 见方法注释。
        double baseRadius = Math.Max(projection.RadiusXPx, projection.RadiusYPx);

        var shader = new RadialGradient(
            0f, 0f, (float)baseRadius,
            colors, positions, Shader.TileMode.Clamp!);

        // 矩阵：单位圆 shader（圆心在原点）→ 平移到盒子里的圆心 → 各轴缩放到目标像素半径。
        // 用 SetLocalMatrix（而非构造期传参）是因为 Android 没有"椭圆半径"的入参，
        // 矩阵是绑定里唯一能表达的通道。
        var matrix = new Matrix();
        matrix.PostTranslate((float)projection.CenterPx.X, (float)projection.CenterPx.Y);
        matrix.PreScale(
            (float)(projection.RadiusXPx / baseRadius),
            (float)(projection.RadiusYPx / baseRadius));
        shader.SetLocalMatrix(matrix);
        matrix.Dispose();

        return shader;
    }
}
