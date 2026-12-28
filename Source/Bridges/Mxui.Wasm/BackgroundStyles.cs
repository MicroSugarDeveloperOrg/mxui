using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 把 <see cref="Brush"/> 解析成 CSS 内联样式的值。
///
/// <para>
/// <b>为什么单独抽出来</b>：容器的 div 与窗口的 body 是同一个 DOM 机制，
/// 容器的 <c>PanelHandler</c> 与窗口的 <c>WindowHandler</c> 都要做这件事。
/// 放在这里（而不是各自实现一遍）是因为它有一条很容易写错的不变式：
/// </para>
///
/// <para>
/// <b><c>background-*</c> 各条必须成组处理</b>：它们在 CSS 里是<b>互相独立</b>的属性。
/// 只改其中几条，上一次留下的其余几条会继续生效 ——
/// 典型表现是"切成纯色后渐变还在"、"渐变底下叠着一层旧底色"，
/// 或者"贴图换成纯色后 <c>background-size: cover</c> 还留着"（下次再设贴图时缩放突然不对）。
/// 所以这里总是给出<b>全部五条</b>的最终值（见 <see cref="BackgroundCss"/>），
/// 调用方也总是五条一起写。
/// </para>
///
/// <para>
/// <b>空字符串的含义</b>：<c>""</c> 表示"移除这条内联样式"，与 <c>"transparent"</c> 语义不同 ——
/// 后者是"我明确要透明"，前者是"我不管，让 CSS 规则（主题类）重新生效"。
/// </para>
/// </summary>
internal static class BackgroundStyles
{
    /// <summary>
    /// 解析填充，给出这一整次解析所需写的<b>全部</b> CSS 内联样式值。
    /// </summary>
    /// <param name="brush">框架下发的填充；<c>null</c> = 不干预。</param>
    /// <param name="box">盒子尺寸。渐变的角度依赖宽高比，必须是<b>此刻真实的</b>尺寸。</param>
    /// <remarks>
    /// <b>为什么返回结构而不是几个 <c>out</c> 参数</b>：贴图需要五条属性一起生效
    /// （见 <see cref="BackgroundCss"/> 的说明）。继续用 <c>out</c> 的话，
    /// "少写一条"就成了一种没人能一眼看出的错误。
    /// </remarks>
    public static BackgroundCss Resolve(Brush? brush, Size box)
    {
        switch (brush)
        {
            case SolidColorBrush solid:
                return new BackgroundCss(
                    image: string.Empty,
                    color: CssGradientText.ToCssColor(solid.Color),
                    size: string.Empty,
                    position: string.Empty,
                    repeat: string.Empty);

            case LinearGradientBrush gradient:
                // 渐变属于 background-image；底色同时清成 transparent，
                // 否则主题类给的底色会透过带 alpha 的色标显出来（表现为淡出部分发灰）。
                return new BackgroundCss(
                    image: CssGradientText.ToCssGradient(gradient, box),
                    color: "transparent",
                    size: string.Empty,
                    position: string.Empty,
                    repeat: string.Empty);

            case RadialGradientBrush radial:
                // 径向渐变同理走 background-image。注意它不需要 box ——
                // CSS 的 radial-gradient 收的就是相对坐标与相对半径，
                // 与 Mxui 的模型同构，这是唯一一条"零换算"的渐变路径。
                return new BackgroundCss(
                    image: CssGradientText.ToCssRadialGradient(radial, box),
                    color: "transparent",
                    size: string.Empty,
                    position: string.Empty,
                    repeat: string.Empty);

            // 贴图。URL 的两类取值都收在 CssImageText.ToWasmImageUrl 里：
            // Path 在 Wasm 上的语义是"站点相对 URL 或 http(s) URL"（浏览器里 file:// 被同源策略挡住），
            // 内存态来源（Bytes / Stream）只能内联成 data: URI —— 浏览器里没有文件系统，落不了临时文件。
            case ImageBrush image:
            {
                string? url = CssImageText.ToWasmImageUrl(image.Source);

                // 拼不出 URL（来源为空、字节读不出来）→ 五条全空 = 不干预，与下面 default 同义。
                if (url is null) return BackgroundCss.Empty;

                return new BackgroundCss(
                    image: $"url(\"{url}\")",
                    // 与渐变同理：不清底色的话主题类的底色会透过带 alpha 的贴图显出来。
                    color: "transparent",
                    // 三条附属属性缺一不可 ——
                    // repeat 必须显式 no-repeat（CSS 默认 repeat，小图会平铺成一片，
                    // 而平铺是本框架明确不做的语义）；position 必须显式 center
                    //（CSS 默认左上角，与 ImageProjection 的居中几何不一致）。
                    size: CssImageText.ToBackgroundSize(image.Stretch),
                    position: "center",
                    repeat: "no-repeat");
            }

            default:
                // <c>null</c>（不干预）、认不出的形态，以及贴图里连 URL 都拼不出来的来源
                //（空来源 / 字节读不出来）：五条全部置空，让 CSS 里可能存在的规则（主题类）重新生效。
                //
                // ⚠️ 这里必须返回 Empty 而不是 <c>default</c>：struct 的 default
                // 各字段是 <c>null</c> 而不是空字符串，会把 null 传给 DOM API。
                return BackgroundCss.Empty;
        }
    }

    /// <summary>
    /// 把 <see cref="Brush"/> 解析成 CSS 的 <c>border</c> 一组子属性值。
    ///
    /// <para>
    /// <b>为什么单独一个方法而不是塞进 <see cref="Resolve"/></b>：
    /// 边框与填充在 CSS 里是完全不同的属性组（<c>border-*</c> vs <c>background-*</c>），
    /// 缓存键、清除时机都不同。合成一个会逼着调用方"想改边框却要重算背景"。
    /// </para>
    ///
    /// <para>
    /// <b>为什么输出的是子属性（width / style / color）而不是 <c>border</c> 简写</b>：
    /// CSS 的 <c>border</c> 简写只收<b>一个</b>宽度
    /// （<c>&lt;line-width&gt; || &lt;line-style&gt; || &lt;color&gt;</c>），
    /// 而 <see cref="Thickness"/> 是四边独立的 —— 四值串（如
    /// <c>1px 1px 1px 1px solid …</c>）对简写是<b>非法值</b>，浏览器会
    /// <b>静默丢弃整条赋值</b>（2026-09-18 实测：DOM 里 radius 与背景都在、唯独 border 消失）。
    /// 所以与 <see cref="Resolve"/> 的 background-* 五条同理：
    /// 成组写子属性 —— <c>border-width</c> 收四值、<c>border-style</c> / <c>border-color</c>
    /// 各收一个，恰好与 <see cref="Thickness"/>（四边）+ <see cref="CornerRadius"/> 的模型同构。
    /// </para>
    ///
    /// <para>
    /// <b>返回空字符串表示"不画边框"</b>（<c>brush</c> 为 <c>null</c>、
    /// 厚度全零、或形态认不出）—— 与 <see cref="Resolve"/> 里空字符串的含义一致：
    /// 让内联样式被清掉，交还给 CSS 规则。
    /// </para>
    ///
    /// <para>
    /// <b>渐变边框在 Wasm 上不支持</b>：CSS 的 <c>border-color</c> 只收颜色，
    /// 渐变要用 <c>border-image</c> —— 而它<b>会覆盖 <c>border-radius</c></b>，
    /// 于是"渐变边框 + 圆角"在 Web 上无法同时成立。
    /// 本框架选择<b>保住圆角、放弃渐变描边</b>（圆角更常用且无法替代），
    /// 所以这里只支持纯色。GTK3/GTK4 那边确实实现了 <c>border-image</c> 版本，
    /// 但由于三个 CSS 平台共用 <see cref="CssGradientText"/> 的血脉，
    /// 这里的选择差异是<b>有意的</b>：GTK 侧能画是因为 GTK 的 CSS 实现允许
    /// 逐属性合并，而浏览器里 <c>border-image</c> 的覆盖行为是硬规定。
    /// 统一行为优先于单平台能力 —— 与"八个平台画出同一个结果"的第一优先级一致。
    /// </para>
    /// </summary>
    /// <param name="brush">描边画笔；<c>null</c> = 不画。</param>
    /// <param name="thickness">边框厚度。全零 = 不画。</param>
    /// <param name="cornerRadius">圆角，写到 <c>border-radius</c>（CSS 四值顺序与 CornerRadius 一致）。</param>
    /// <param name="width">要写进 <c>border-width</c> 的四值串；空字符串 = 清掉。</param>
    /// <param name="style">要写进 <c>border-style</c> 的值（<c>solid</c>）；空字符串 = 清掉。</param>
    /// <param name="color">要写进 <c>border-color</c> 的值；空字符串 = 清掉。</param>
    /// <param name="radius">要写进 <c>border-radius</c> 的值；空字符串 = 清掉。</param>
    public static void ResolveBorder(
        Brush? brush, Thickness thickness, CornerRadius cornerRadius,
        out string width, out string style, out string color, out string radius)
    {
        width = string.Empty;
        style = string.Empty;
        color = string.Empty;
        radius = string.Empty;

        // 圆角独立于边框：只有背景时圆角也要生效（背景要圆角）。
        // 所以方角不写内联样式（让 CSS 规则接管），非方角才明确写。
        if (!cornerRadius.IsZero)
        {
            // 必须写成单个插值串 —— FormattableString 要求整体是一个字面量，不能拆成 $"" + $""。
            radius = FormattableString.Invariant(
                $"{cornerRadius.TopLeft:0.###}px {cornerRadius.TopRight:0.###}px {cornerRadius.BottomRight:0.###}px {cornerRadius.BottomLeft:0.###}px");
        }

        // 四边都非正 → 不画（零宽/负宽的线在 CSS 里无意义，负值还会整条丢弃）。
        if (thickness.Left <= 0d && thickness.Top <= 0d
            && thickness.Right <= 0d && thickness.Bottom <= 0d)
        {
            return;
        }

        // 只支持纯色（渐变的原因见方法注释）。
        if (!brush.TryGetSolid(out var solid)) return;

        // border-width 收四值，CSS 顺序是 上 右 下 左，与 Thickness 的字段顺序不同 —— 按位置摆对。
        // style 与 color 是单值，随 width 成组给出；任一条缺失都会让描边整体不可见
        //（border-style 的 CSS 初始值是 none）。
        width = FormattableString.Invariant(
            $"{thickness.Top:0.###}px {thickness.Right:0.###}px {thickness.Bottom:0.###}px {thickness.Left:0.###}px");
        style = "solid";
        color = CssGradientText.ToCssColor(solid);
    }
}

/// <summary>
/// 一次填充解析得到的<b>全部</b> CSS 内联样式值。
///
/// <para>
/// <b>为什么收成一个结构而不是几个 <c>out</c> 参数</b>：贴图需要五条属性一起生效 ——
/// <c>background-image</c> / <c>-color</c> / <c>-size</c> / <c>-position</c> / <c>-repeat</c>。
/// 若继续用 <c>out</c>，签名会膨胀到五出参，那时"少写一条"就成了没人能一眼看出的错误：
/// 忘了 <c>background-repeat: no-repeat</c> 的后果是小图平铺成一片，
/// 忘了 <c>background-position: center</c> 的后果是贴图缩在左上角 ——
/// 两者都不是崩溃，而是"看起来像样式没生效"，最难查。
/// </para>
///
/// <para>
/// <b>空字符串的含义</b>与 <see cref="BackgroundStyles"/> 的既有约定一致：
/// 表示"移除这条内联样式"，让 CSS 规则（主题类）重新生效，
/// 与 <c>"transparent"</c>（"我明确要透明"）是两回事。
/// </para>
///
/// <para>
/// <b>非贴图形态只给 <see cref="Image"/> / <see cref="Color"/>，另三条留空</b> ——
/// 这是刻意的：纯色与渐变根本不需要 size/position/repeat，
/// 给它们写值反而会把之前贴图留下的那三条继续留着生效
/// （CSS 里 <c>background-*</c> 各条是<b>互相独立</b>的属性）。
/// 留空即"清掉"，正好是我们要的。
/// </para>
/// </summary>
internal readonly struct BackgroundCss
{
    /// <summary>要写进 <c>background-image</c> 的值；空字符串 = 清掉。</summary>
    public string Image { get; }

    /// <summary>要写进 <c>background-color</c> 的值；空字符串 = 清掉。</summary>
    public string Color { get; }

    /// <summary>要写进 <c>background-size</c> 的值；空字符串 = 清掉。只有贴图才给。</summary>
    public string Size { get; }

    /// <summary>要写进 <c>background-position</c> 的值；空字符串 = 清掉。只有贴图才给。</summary>
    public string Position { get; }

    /// <summary>要写进 <c>background-repeat</c> 的值；空字符串 = 清掉。只有贴图才给。</summary>
    public string Repeat { get; }

    public BackgroundCss(string image, string color, string size, string position, string repeat)
    {
        Image = image;
        Color = color;
        Size = size;
        Position = position;
        Repeat = repeat;
    }

    /// <summary>
    /// 五条全空的"什么都不写"。用于"不干预"与认不出的形态。
    ///
    /// <para>
    /// <b>为什么要有一个显式常量而不是写 <c>default</c></b>：struct 的 <c>default</c>
    /// 各字符串字段是 <c>null</c> 而不是 <see cref="string.Empty"/>，
    /// 一旦漏判就会把 <c>null</c> 传给 DOM API（表现为抛异常或写入字面量 "null"）。
    /// </para>
    /// </summary>
    public static BackgroundCss Empty { get; } =
        new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>
    /// 用于"内容与上次相同时整段跳过"的短路比较键。
    ///
    /// <para>
    /// <b>五条都要进键</b>：只要有一条没进，改那一条就永远不会生效 ——
    /// 症状是"改代码了但画面不变"，而缓存明明在正常工作，最难往缓存上想。
    /// </para>
    /// </summary>
    public string CacheKey => Image + "|" + Color + "|" + Size + "|" + Position + "|" + Repeat;

    /// <summary>
    /// 换一个 <c>background-color</c>，其余四条不变。
    ///
    /// <para>
    /// <b>窗口那条路要用它</b>：<c>Backdrop = Transparent</c> 会覆盖底色，
    /// 但<b>不能</b>连带把 <c>background-image</c> 一起丢掉 ——
    /// 那正是"先设了渐变、随后设透明把渐变抹掉"这个历史 bug 的形态。
    /// 所以只换颜色这一条，其余原样带过去。
    /// </para>
    /// </summary>
    public BackgroundCss WithColor(string color) => new(Image, color, Size, Position, Repeat);
}
