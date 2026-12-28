namespace MicroSugar.Mxui.Media;

/// <summary>
/// <see cref="ImageBrush"/> 在"某个自然尺寸的贴图"与"某个尺寸的盒子"之间的投影结果。
///
/// <para>
/// <b>为什么需要这一步</b>：与两个渐变投影同一个理由 ——
/// <see cref="ImageBrush"/> 用 <see cref="ImageStretch"/> 表达"怎么摆"（与尺寸无关），
/// 而渲染后端要的是"把源图的哪一块、画到盒子的哪个矩形"（与尺寸有关）。
/// 这份换算看起来只是"等比缩放 + 居中平移"，但它有若干容易写错的细节
/// （<c>cover</c> 与 <c>contain</c> 取 max 还是 min、四种模式是否都居中、
/// 退化时返回什么），散在各桥里必然漂移 —— 这正是
/// <see cref="LinearGradientProjection"/> / <see cref="RadialGradientProjection"/> 存在的理由。
/// </para>
///
/// <para>
/// <b>⚠️ 与两个渐变投影的关键差异：多一个入参</b>。
/// 渐变的 <c>Project(brush, box)</c> 是<b>纯算术</b> ——
/// 几何全在 Brush 里（相对坐标），盒子尺寸一到就能算。
/// 而贴图必须知道<b>图像的自然像素尺寸</b>，它<b>只有解码之后才有</b>：
/// <c>Project(brush, naturalSize, box)</c>。
/// 这条差异直接导致两个后果：
/// <list type="number">
/// <item>各桥要维护一份"解码后自然尺寸"的缓存（解码很贵）；</item>
/// <item>缓存的键是 <see cref="ImageSource"/>，所以
/// <see cref="ImageSource"/> 的值语义是<b>结构性前提</b>而不是性能优化 ——
/// 没有它，缓存永远命中不了。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>真正需要这份像素数学的消费者很窄</b>：
/// <list type="bullet">
/// <item><b>WinForms</b> —— <c>UniformToFill</c> 没有原生的 cover 语义
/// （<c>ImageLayout</c> 只有 <c>None/Tile/Center/Stretch/Zoom</c>），
/// 必须自己算矩形再走 GDI+ 自绘；</item>
/// <item><b>Android</b> —— 四档<b>全部</b>自绘：<c>BitmapDrawable</c> + <c>Gravity</c>
/// 只能表达 <c>Fill</c> / <c>None</c>（<c>Gravity</c> 里没有 contain / cover 的语义），
/// 而 <c>None</c> 那条原生的尺寸来自
/// <c>bitmap.Width × mTargetDensity ÷ bitmap.Density</c> —— 两个输入都不在我们手里，
/// 与"图像像素 = 逻辑单位"构成第二条密度权威。所以统一走
/// <c>Canvas.DrawBitmap(Bitmap, Rect src, RectF dst, Paint)</c>，
/// 入参形状与本结构的 <see cref="SourceRectPx"/> / <see cref="DestRectPx"/> 逐字对应，
/// 连 <c>BitmapShader</c> + <c>Matrix</c> 都不需要（那是本结构定型前的旧方案）。</item>
/// </list>
/// 其余平台收的是关键字（CSS 的 <c>contain</c> / <c>cover</c>、
/// WinUI 的 <c>Stretch</c>、iOS/macOS 的 <c>ContentsGravity</c> 字符串），
/// <b>零换算</b>，用不上本结构。放在 Core 是为了与两个渐变投影保持同一惯例
/// （它们各自也只服务 2–3 个消费者），并让"将来做无头/帧缓冲后端"时能直接复用。
/// </para>
///
/// <para>
/// <b>退化输入不抛异常</b>：与两个渐变投影一致，遵循
/// <see cref="IBackgroundSetter"/> 的"绝不抛"契约 ——
/// 设 <c>Background</c> 常发生在首次布局之前（盒子尺寸为 0），
/// 或发生在图像还没解码出来的时候。两者都是常态而非错误，
/// 此时返回 <see cref="IsDegenerate"/> 为 <c>true</c>，由渲染端跳过绘制。
/// </para>
/// </summary>
public readonly struct ImageProjection
{
    /// <summary>
    /// 要从源图里取的那一块（源图像素坐标，原点为源图左上角）。
    ///
    /// <para>
    /// 目前四种 <see cref="ImageStretch"/> 都取<b>整块图</b>，
    /// 这个字段是为将来的裁剪语义（九宫格、子区域显示）预留的位置 ——
    /// 现在把它做出来，是为了那时不必改动本结构的形状与所有消费者。
    /// </para>
    /// </summary>
    public Rect SourceRectPx { get; }

    /// <summary>
    /// 图像要画到盒子的哪个矩形（盒子左上角为原点，<b>单位逻辑像素</b>）。
    ///
    /// <para>
    /// <b>允许越界</b>，而且这不是异常情况：<see cref="ImageStretch.UniformToFill"/>
    /// 与"图比盒子大的 <see cref="ImageStretch.None"/>"都会溢出，
    /// 溢出部分由渲染端裁剪。所以判定"是否溢出"要看本矩形是否超出
    /// <c>(0, 0, Box.Width, Box.Height)</c>，不能假定它在盒内。
    /// </para>
    /// <para>
    /// 四种模式都<b>居中</b>（与 CSS <c>background-position: center</c>
    /// 及 WPF <c>ImageBrush</c> 默认的 <c>AlignmentX/Y = Center</c> 一致），
    /// 于是 <see cref="ImageStretch.Fill"/> 时本值恰好等于整个盒子。
    /// </para>
    /// </summary>
    public Rect DestRectPx { get; }

    /// <summary>
    /// 本次投影所用的贴图自然尺寸（像素）。
    /// 与源图<b>真实</b>像素尺寸不一致时，说明调用方传错了缓存值 ——
    /// 记在这里便于核对。
    /// </summary>
    public Size NaturalSize { get; }

    /// <summary>本次投影所针对的盒子尺寸（逻辑像素）。</summary>
    public Size Box { get; }

    /// <summary>
    /// 输入退化（自然尺寸或盒子尺寸为 0 / 负数 / 非有限值）时为 <c>true</c>，
    /// 此时两个矩形均为 <see cref="Rect.Zero"/>，<b>渲染端必须跳过绘制</b>。
    ///
    /// <para>
    /// 用布尔标志而不是抛异常，是为了让"还没布局"和"图还没解码好"这两条
    /// 完全正常的生命周期路径不必写 <c>try/catch</c>。
    /// 用"零尺寸矩形"本身当信号则不够 —— 一个合法的 0×0 盒子与"未布局"
    /// 无法区分，而调用方需要的是明确的"跳过"指令。
    /// </para>
    /// </summary>
    public bool IsDegenerate { get; }

    ImageProjection(Rect sourceRectPx, Rect destRectPx, Size naturalSize, Size box, bool isDegenerate)
    {
        SourceRectPx = sourceRectPx;
        DestRectPx = destRectPx;
        NaturalSize = naturalSize;
        Box = box;
        IsDegenerate = isDegenerate;
    }

    /// <summary>
    /// 把 <paramref name="brush"/> 投影到 <paramref name="box"/> 上。
    /// </summary>
    /// <param name="brush">贴图画笔，提供 <see cref="ImageStretch"/> 语义。</param>
    /// <param name="naturalSize">
    /// 贴图<b>解码后</b>的自然像素尺寸。这是本方法与两个渐变投影的唯一结构性差异 ——
    /// 见类型注释。
    /// </param>
    /// <param name="box">目标盒子尺寸（逻辑像素）。</param>
    /// <remarks>
    /// 退化输入不抛异常，返回 <see cref="IsDegenerate"/> 为 <c>true</c> 的结果。
    /// </remarks>
    public static ImageProjection Project(ImageBrush brush, Size naturalSize, Size box) => Project(brush, naturalSize, box, MicroSugar.Mxui.StretchDirection.Both);

    /// <summary>As <see cref="Project(ImageBrush, Size, Size)"/>, limiting the scale by <paramref name="direction"/> (standard
    /// StretchDirection: UpOnly never shrinks, DownOnly never enlarges).</summary>
    public static ImageProjection Project(ImageBrush brush, Size naturalSize, Size box, MicroSugar.Mxui.StretchDirection direction)
    {
        double iw = naturalSize.Width;
        double ih = naturalSize.Height;
        double bw = box.Width;
        double bh = box.Height;

        // 四个数里任何一个不可用都无法绘制：图像侧是"还没解码好/解码失败"，
        // 盒子侧是"还没布局"。两者都是常态，收敛成"跳过"而不是抛。
        if (!IsUsable(iw) || !IsUsable(ih) || !IsUsable(bw) || !IsUsable(bh))
        {
            return new ImageProjection(Rect.Zero, Rect.Zero, naturalSize, box, true);
        }

        double scaleX;
        double scaleY;

        switch (brush.Stretch)
        {
            case ImageStretch.None:
                // 原尺寸：两个方向都不缩放。
                scaleX = 1d;
                scaleY = 1d;
                break;

            case ImageStretch.Fill:
                // 各方向独立拉伸 —— 保持宽高比的模式在下面两个分支里。
                scaleX = bw / iw;
                scaleY = bh / ih;
                break;

            case ImageStretch.Uniform:
                // 取小的那个系数：两个方向都放得下（可能留白）。
                scaleX = scaleY = Math.Min(bw / iw, bh / ih);
                break;

            case ImageStretch.UniformToFill:
            default:
                // 取大的那个系数：两个方向都铺满（必然溢出）。
                // default 不可达 —— ImageBrush 的构造函数已拒绝未定义的枚举值；
                // 这里兜底只是为了避免"将来加了新模式却忘了更新本方法"变成静默不画。
                scaleX = scaleY = Math.Max(bw / iw, bh / ih);
                break;
        }
        if (direction == MicroSugar.Mxui.StretchDirection.UpOnly) { scaleX = Math.Max(1d, scaleX); scaleY = Math.Max(1d, scaleY); }
        else if (direction == MicroSugar.Mxui.StretchDirection.DownOnly) { scaleX = Math.Min(1d, scaleX); scaleY = Math.Min(1d, scaleY); }

        double destWidth = iw * scaleX;
        double destHeight = ih * scaleY;

        // 四种模式一律居中。None 也居中，与 CSS background-position: center
        // 和 WPF ImageBrush 的默认 AlignmentX/Y 一致。
        double destX = (bw - destWidth) / 2d;
        double destY = (bh - destHeight) / 2d;

        return new ImageProjection(
            sourceRectPx: new Rect(0d, 0d, iw, ih),
            destRectPx: new Rect(destX, destY, destWidth, destHeight),
            naturalSize: naturalSize,
            box: box,
            isDegenerate: false);
    }

    /// <summary>可用的长度：有限且严格大于 0。与两个渐变投影里的同名判断保持一致。</summary>
    static bool IsUsable(double value)
        => !double.IsNaN(value) && !double.IsInfinity(value) && value > 0d;
}
