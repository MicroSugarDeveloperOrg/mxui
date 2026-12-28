using MicroSugar.Mxui.Media;
using AView = Android.Views.View;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 的「背景填充器」：把 <see cref="Brush"/> 落成 <c>View.Background</c> 上的 Drawable。
///
/// <para>
/// <b>为什么抽成独立类，而不是复制一份</b>：Android 的 View <b>只有一个 <c>Background</c> 槽位</b>，
/// 填充与描边两个能力共用它（合成逻辑见 <see cref="ApplyTo"/>）；而这份逻辑同时被两类容器需要 ——
/// <see cref="PanelHandler"/>（<see cref="IBackgroundSetter"/> 与 <see cref="IBorderSetter"/> 都要）
/// 与只要背景、不要边框的 <see cref="ScrollViewerHandler"/>（落点是最外层滚动容器，
/// 对齐 WPF 的 <c>ScrollViewer.Background</c>）。
/// 它内部有状态（当前填充、当前描边、贴图解码缓存），<b>复制一份就会有两份真相</b>
/// —— 所以是"抽出来、两个 handler 各持一个实例"。
/// </para>
///
/// <para>
/// <b>落点由调用方决定</b>：<see cref="ApplyTo"/> 接收"要上背景的那个视图" ——
/// 于是"画外层视口"（ScrollViewer 传最外层 <c>NestedScrollView</c>）与"画容器自身"
/// （Panel 传自己的 <c>FrameLayout</c>）共用同一份代码，不需要为落点分叉。
/// </para>
///
/// <para>
/// <b>支持哪些形态</b>：见 <see cref="CreateFill"/>。认不出的形态与解码失败一律收敛成
/// "不干预"（<c>Background = null</c>）—— 这是 <see cref="IBackgroundSetter"/> 的"绝不抛"契约。
/// </para>
/// </summary>
internal sealed class BackgroundPainter
{
    // 最近一次下发的填充与边框。
    //
    // <b>为什么必须缓存背景</b>：Android 的 View 只有一个 Background 槽位，而"填充 + 边框"
    // 两个能力共用它（见 ApplyTo）。任一侧变化时都要拿"这一刻"的两个值重建整个
    // Drawable —— 所以两边都得留着。这与 WinForms 那边必须缓存 _background 是同一个原因。
    Brush? _background;

    /// <summary>
    /// 贴图的解码缓存（<see cref="ImageSource"/> → <c>Bitmap</c>，一格）。
    ///
    /// <para>
    /// <b>为什么挂在这里而不是 <see cref="ImageDrawable"/> 上</b>：后者是被 View 持有的
    /// 短命对象 —— 每次 <c>Background</c> 赋值就换代一次。缓存放它身上等于"每换一次背景就重新解码"。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 它只借住 <c>Bitmap</c>，绝不回收</b>：同一个位图同时被 View 的背景引用，
    /// 回收时机无法与"最后一个引用消失"对齐。详见 <see cref="ImageDecoder"/> 的所有权一节。
    /// </para>
    /// </summary>
    readonly ImageDecoder _image = new();

    Thickness _borderThickness = Thickness.Zero;
    Brush? _borderBrush;
    CornerRadius _cornerRadius = CornerRadius.Zero;

    /// <summary>
    /// 记下新的填充值。<b>不立即落地</b> —— 落地要调 <see cref="ApplyTo"/>
    /// （记值与落地分开，调用方才能在两个值都更新完之后只重建一次 Drawable）。
    /// </summary>
    public void SetBackground(Brush? brush) => _background = brush;

    /// <summary>
    /// 记下新的描边值。<b>不立即落地</b> —— 落地要调 <see cref="ApplyTo"/>。
    /// </summary>
    public void SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        _borderThickness = thickness;
        _borderBrush = brush;
        _cornerRadius = cornerRadius;
    }

    /// <summary>
    /// 清空全部状态（填充 / 描边 / 贴图缓存）。由 handler 在 <c>DisconnectHandler</c> 里调用 ——
    /// 视图可能被复用，留着上一轮的画笔会让它继续按旧值绘制。
    /// </summary>
    public void Reset()
    {
        _background = null;
        _borderBrush = null;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;

        // 只断引用、不回收 Bitmap —— 那个位图可能还被 View 正在用的旧背景 Drawable 引用着，
        // 回收时机无法对齐。详见 ImageDecoder 的所有权注释。
        _image.Clear();
    }

    /// <summary>
    /// 按"这一刻的填充 + 边框"重建 <c>view.Background</c>。
    ///
    /// <para>
    /// <b>三种结果</b>：
    /// <list type="bullet">
    /// <item>只有填充（无边框）—— 直接挂填充 Drawable，不套包装层。</item>
    /// <item>有边框 —— 套 <see cref="BorderDrawable"/>（内部先画填充再画描边）。
    /// 填充为 <c>null</c> 时传 <c>null</c> 进去，Drawable 只画描边。</item>
    /// <item>两者都没有 —— <c>Background = null</c>。
    /// 注意 Android 里"没有背景"与"透明背景"是两回事 —— 前者让下层透出来，
    /// 后者是画一层透明上去（对触摸/命中也有差别）。这里要的正是前者，
    /// 于是 <c>ScrollViewer</c> 的"透明"与其它容器一样是真透明。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>闲时为什么要撤下 Drawable</b>：套着包装层会让每帧都多跑一次 Drawable.Draw，
    /// 纯色无边框的容器没有理由付这个成本 —— 所以"不需要包装"时不套。
    /// </para>
    /// </summary>
    public void ApplyTo(AView? view)
    {
        if (view is null) return;

        var fill = CreateFill(_background, view);
        bool roundedFill = fill is not null && !_cornerRadius.IsZero;

        // 注意 Android.Graphics.Color 的构造顺序是 (R, G, B, A)，与我们的 ARGB 相反。
        // 类型写全名是因为本文件同时 using 了 MicroSugar.Mxui.Media（那里也有 Color），
        // 而裸写 Android.Graphics.Color 会被解析成当前命名空间的相对路径。
        bool drawsBorder = HasBorder();
        global::Android.Graphics.Color androidColor = default;
        if (drawsBorder)
        {
            if (_borderBrush.TryGetSolid(out var borderColor))
                androidColor = new global::Android.Graphics.Color(
                    borderColor.R, borderColor.G, borderColor.B, borderColor.A);
            else
                drawsBorder = false;   // 边框画笔不是纯色 → 本平台不画边框（见 SetBorder 的支持列表）
        }

        if (!drawsBorder)
        {
            // 圆角非 0 且有填充时仍要套包装层：裸的 ColorDrawable / BrushDrawable
            // 都是矩形通道，按圆角画填充只有 BorderDrawable 会做（见 DrawRoundedFill）。
            // 零厚度 + 透明色让描边那半静默跳过，包装层只剩"圆角填充"一个职责。
            if (roundedFill)
            {
                view.Background = new BorderDrawable(
                    fill, Thickness.Zero, global::Android.Graphics.Color.Transparent, _cornerRadius);
                return;
            }

            view.Background = fill;
            return;
        }

        view.Background = new BorderDrawable(fill, _borderThickness, androidColor, _cornerRadius);
    }

    /// <summary>
    /// 是否真的需要画边框：画笔存在、至少一边有非零线宽。<br/>
    /// 画笔为 <c>null</c> 表示"撤下边框"，某一边为 0 只是"那边不画"。
    /// </summary>
    bool HasBorder()
        => _borderBrush is not null
        && (_borderThickness.Left > 0d || _borderThickness.Top > 0d
            || _borderThickness.Right > 0d || _borderThickness.Bottom > 0d);

    /// <summary>
    /// 由 Brush 造出填充 Drawable。<c>null</c> 与"认不出的形态"都返回 <c>null</c> ——
    /// 收敛到同一个动作：没有填充（见 <see cref="IBackgroundSetter"/> 的支持列表）。
    ///
    /// <para>
    /// <b>支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>ColorDrawable</c>（含全透明色）。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <see cref="BrushDrawable"/>（<c>LinearGradient</c> shader）。</item>
    /// <item><see cref="RadialGradientBrush"/> —— 同一个 <see cref="BrushDrawable"/>
    /// （<c>RadialGradient</c> shader + <c>LocalMatrix</c>）。焦点在本平台降级为"焦点 = 圆心"。</item>
    /// <item><see cref="ImageBrush"/> —— <see cref="ImageDrawable"/>，四档 <see cref="ImageStretch"/> 全支持。
    /// <b>解码失败降级为"没有填充"</b>，与"认不出的形态"同一出口，不抛。</item>
    /// <item>其余形态 / <c>null</c> —— 降级为不干预，撤下 Drawable。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么是实例方法</b>：贴图要解码，而解码必须缓存（<see cref="ImageDecoder"/>），
    /// 那份缓存活在本对象上。视图也一并传进来 —— 相对路径要经 <c>view.Context.Assets</c>
    /// 读 APK 的 assets，密度也从同一个视图取（<c>Dpi.Of</c> 的唯一出口）。
    /// </para>
    /// </summary>
    global::Android.Graphics.Drawables.Drawable? CreateFill(Brush? brush, AView view)
    {
        switch (brush)
        {
            case LinearGradientBrush gradient:
                return new BrushDrawable(gradient);

            case RadialGradientBrush radial:
                // 同一个 BrushDrawable 类，只是内部造 RadialGradient shader 而不是 LinearGradient。
                // 焦点（Origin）在本平台按"焦点 = 圆心"降级，原因见 BrushDrawable 的注释。
                return new BrushDrawable(radial);

            case SolidColorBrush solid:
                var androidColor = new global::Android.Graphics.Color(
                    solid.Color.R, solid.Color.G, solid.Color.B, solid.Color.A);
                return new global::Android.Graphics.Drawables.ColorDrawable(androidColor);

            case ImageBrush image:
                // 解码失败 → 与"认不出的形态"走同一个出口（没有填充），不抛。
                // 这不是异常路径：路径写错、文件还没生成、asset 名字打错，症状都该是"图不出现"，
                // 而不是把整棵视图树的属性映射打断。
                if (!_image.TryGetBitmap(image.Source, view.Context, out var bitmap) || bitmap is null)
                    return null;

                // 密度在构造期定死：它只与屏幕 dpi / 显示缩放有关，不随窗口尺寸或旋转变化；
                // 会变的 Bounds 由 Drawable 每次 OnBoundsChange 重读（见 ImageDrawable 的注释）。
                return new ImageDrawable(bitmap, image, Dpi.Of(view));

            default:
                return null;
        }
    }
}
