using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Shared;

namespace MicroSugar.Mxui.Css;

/// <summary>
/// 把 <see cref="ImageBrush"/> 翻译成 CSS 的<b>属性值</b>（不含选择器、不含花括号）。
///
/// <para>
/// <b>这是"共享源码"机制的第二个文件</b> —— 引入方式、为什么共享、
/// 以及"必须同时喂给 netstandard2.0 与 net10.0"的语言级约束，
/// 都写在 <see cref="CssGradientText"/> 的类注释里，此处不重复。
/// </para>
///
/// <para>
/// <b>为什么贴图也必须共享</b>：三个 CSS 平台（GTK3 / GTK4 / Wasm）都要回答
/// "四种 <see cref="ImageStretch"/> 各对应哪个 <c>background-size</c> 关键字"。
/// 这个映射一旦各写一份，同一个 Brush 就会在三个 Web 系后端上呈现三种缩放 ——
/// 而"八个平台画出同一个结果"是这套设计的第一优先。
/// </para>
///
/// <para>
/// <b>URL 是唯一的平台分歧</b>：
/// <list type="bullet">
/// <item><b>GTK 系</b>要 <c>file:///</c> 绝对 URI。裸路径<b>两侧都静默不画</b>
/// （已用 PyGObject 离屏渲染实测：解析通过、渲染零像素），所以必须转。</item>
/// <item><b>Wasm</b>直接用 <see cref="ImageSource.Path"/> 当 URL ——
/// 浏览器里 <c>file://</c> 被同源策略挡住，所以那个属性在 Wasm 上的语义
/// 是"站点相对 URL 或 http(s) URL"。它<b>不</b>走 <see cref="ToFileUrl"/>。</item>
/// </list>
/// 因此只有 GTK 侧用 <see cref="ToGtkBackground"/>，Wasm 侧只借用
/// <see cref="ToBackgroundSize"/> 这一个映射。
/// </para>
///
/// <para>
/// <b>内存态来源（Bytes / Stream）在 GTK 上走"落临时文件"，不是 <c>data:</c></b>（2026-09-16 阶段四定案）：
/// <list type="bullet">
/// <item><b>GTK3</b> —— 解析通过 <c>data:</c> URI 却<b>渲染零像素</b>（两轮独立实测结果一致），
/// 所以 <c>data:</c> 在 GTK3 上根本没有通路；而"落成临时文件"恰好退化成本文件既有的
/// <c>file:///</c> 通路（那条通路在阶段一做过 4/4 像素取证）。</item>
/// <item><b>GTK4</b> —— 它<b>能</b>吃 <c>data:</c>（本阶段实测 20000 像素、与理论逐色一致），
/// 但若 GTK4 用 <c>data:</c> 而 GTK3 用临时文件，同一个 Brush 在两个 GTK 版本上可绘制范围就不同了。
/// 本框架第一优先是"八个平台画出同一个结果"，所以<b>两个 GTK 版本都走临时文件</b>，
/// 于是本文件产出的声明串在两个版本上仍然<b>逐字一致</b>。</item>
/// </list>
/// 临时文件的寿命、缓存与降级规则写在 <see cref="ImageBytes"/> 里（含一条实测出来的硬约束）。
/// 拿不到任何可用 URL 时本文件仍返回 <c>null</c>，让调用方走"不画"的降级路径 ——
/// 与只实现纯色的平台靠 <see cref="BrushExtensions.TryGetSolid"/> 降级是同一种态度。
/// </para>
/// </summary>
internal static class CssImageText
{
    /// <summary>
    /// 把缩放语义翻译成 CSS <c>background-size</c> 的值。
    ///
    /// <para>
    /// 四个值与 <see cref="ImageStretch"/> 的四个成员是一一对应的，
    /// 而且都是 CSS 里语义最明确的写法：
    /// <c>auto</c>（原尺寸）、<c>100% 100%</c>（拉伸铺满、可变形）、
    /// <c>contain</c>（放得下）、<c>cover</c>（铺满并裁剪）。
    /// </para>
    ///
    /// <para>
    /// <b>刻意不用 <c>fill</c> 这个关键字</b>（它确实存在于早期 CSS 草案里）：
    /// 它在浏览器与 GTK 的实现里都不稳定，而 <c>100% 100%</c> 是等价且通用的写法。
    /// </para>
    /// </summary>
    public static string ToBackgroundSize(ImageStretch stretch)
    {
        switch (stretch)
        {
            case ImageStretch.None:
                return "auto";

            case ImageStretch.Fill:
                // 两个方向各自拉伸 —— 与 Fill 的"不保持宽高比"语义一致。
                return "100% 100%";

            case ImageStretch.Uniform:
                return "contain";

            case ImageStretch.UniformToFill:
            default:
                // default 不可达（ImageBrush 构造期已拒绝未定义值），兜底取 cover
                // 是为了"将来加了新模式却忘了更新本方法"时退化成最像背景意图的那一档，
                // 而不是静默变成 auto（那会让图以原始尺寸缩在左上角，很难看出是 bug）。
                return "cover";
        }
    }

    /// <summary>
    /// 把 <see cref="ImageSource.Path"/> 转成 GTK 能画的 <c>file:///</c> URI。
    ///
    /// <para>
    /// 返回 <c>null</c> = 没有 <see cref="ImageSource.Path"/>，调用方应降级不画。
    /// <b>内存态来源不走本方法</b> —— 走 <see cref="ToGtkImageUrl"/>（它会先把字节落成临时文件）。
    /// </para>
    ///
    /// <para>
    /// <b>不做百分号编码</b>：实测 GTK3 / GTK4 对含空格与中文的 <c>file:///</c>
    /// 路径都能正常渲染，两种写法都行，那就选更简单的一种。
    /// 代价是路径里若含 URL 保留字符（<c>#</c> / <c>?</c>）会被 URL 解析吃掉 ——
    /// 这类文件名需要调用方自己改名，属于已知边界，写在文档里而不是悄悄编码，
    /// 免得调试时分不清"是我编码错了"还是"GTK 不认"。
    /// </para>
    ///
    /// <para>
    /// <b>相对路径会得到错误结果</b>（<c>assets/a.png</c> → <c>file:///assets/a.png</c>，
    /// 指向根目录）。这里刻意<b>不</b>调 <c>Path.GetFullPath</c> 自动补全：
    /// 那会让同一份代码在不同工作目录下画出不同的图，症状是"别人的机器上好好的"。
    /// 保持"所见即所得"比"猜用户想要什么"更重要。
    /// </para>
    /// </summary>
    public static string? ToFileUrl(ImageSource? source)
    {
        if (source is null) return null;

        // 这里刻意用模式匹配而不是 string.IsNullOrEmpty —— 后者在 netstandard2.0 的 BCL 上
        // 没有 [NotNullWhen(false)] 注解（那是 .NET Core 3.0 才加进 string 的），
        // 于是 GTK3 编译时会因"path 可能为 null"报 CS8602，而 GTK4 / Wasm 不报。
        // 这是"只在某一个 TFM 上出现"的警告，用语言级写法一次消掉。
        if (source.Path is not { Length: > 0 } path) return null;

        return ToFileUrlCore(path);
    }

    /// <summary>
    /// 取该贴图来源在 GTK 上可用的 <c>file:///</c> URL：
    /// <see cref="ImageSource.Path"/> 直接换算；<see cref="ImageSource.Asset"/> 先按
    /// "资源根 = 可执行文件目录"换算成绝对路径；<b>内存态来源先落成临时文件</b>再走同一条换算。
    ///
    /// <para>
    /// 返回 <c>null</c> = 这个来源在本平台画不出来（既没有路径、字节也读不出来，
    /// 或者临时目录不可写）→ 调用方降级不画。
    /// </para>
    ///
    /// <para>
    /// <b>为什么内存态不用 <c>data:</c></b>：GTK3 上零像素（实测），而两版 GTK 都走临时文件
    /// 才能让声明串保持逐字一致 —— 详见类注释。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>调用方不要自己去删那个临时文件</b>：实测证明"首帧之前删掉 = 静默不画"。
    /// 寿命由 <see cref="ImageBytes"/> 负责（进程退出时才清理）。
    /// </para>
    /// </summary>
    public static string? ToGtkImageUrl(ImageSource? source)
    {
        if (source is null) return null;

        // 文件系统来源：它本来就是文件，不需要复制一份。
        if (source.Path is { Length: > 0 }) return ToFileUrl(source);

        // 资源名形态：GTK 的资源根是"可执行文件目录"（工程把 assets/ 复制到了 exe 旁边，
        // 见 ImageSource.Asset 的说明），所以先按那条约定换算成绝对路径，再走同一个换算。
        // ⚠️ 这里**必须**换算成绝对路径：本文件刻意不对相对路径做补全（理由见 ToFileUrl），
        // 而 ToLocalFilePath 的基准是应用目录、不是当前工作目录 —— 两者不是一回事，
        // 直接把资源名当相对路径喂下去会得到 file:///assets/… 这种指向盘根的 URL。
        if (source.Asset is { Length: > 0 } && source.ToLocalFilePath() is { Length: > 0 } assetFile)
            return ToFileUrlCore(assetFile);

        // 内存态来源：落临时文件，之后与 Path 形态完全同形。
        string? file = ImageBytes.ToTempFile(ImageBytes.Of(source));
        return file is null ? null : ToFileUrlCore(file);
    }

    /// <summary>
    /// 取该贴图来源在 Wasm 上可用的 URL —— 这个方法的取值随来源形态<b>分两类</b>，
    /// 正是"Wasm 是唯一没有文件系统的平台"的直接体现：
    /// <list type="bullet">
    /// <item><see cref="ImageSource.Path"/>（该属性在 Wasm 上的语义是
    /// "站点相对 URL 或 http(s) URL"，不是文件路径）与 <see cref="ImageSource.Asset"/>
    /// → <b>原样当 URL 用</b>。两者在这里合一，是因为 Wasm 恰好是
    /// "资源名"与"路径"含义相同的那一档平台；</item>
    /// <item><b>内存态来源</b> → <c>data:image/png;base64,…</c>（浏览器里没有临时文件可落）。</item>
    /// </list>
    ///
    /// <para>
    /// 返回 <c>null</c> = 这个来源在本平台画不出来 → 调用方降级不画。
    /// </para>
    ///
    /// <para>
    /// <b>base64 不需要再做 URL 转义</b>：字母表是 <c>A-Za-z0-9+/=</c>，
    /// 没有 CSS <c>url("…")</c> 里的保留字符 —— 这也是选 base64 而不是百分号编码的原因。
    /// </para>
    /// </summary>
    public static string? ToWasmImageUrl(ImageSource? source)
    {
        if (source is null) return null;

        if (source.Path is { Length: > 0 } url) return url;

        // 资源名形态：直接当站点相对 URL（与 Path 形态同一条解释 —— 浏览器里这个字符串
        // 本来就是 URL）。⚠️ 这里**刻意不**做 ToLocalFilePath 的换算：浏览器没有文件系统，
        // 而且资源在打包时就复制到了 wwwroot/assets/ 下，名字原样就是正确的 URL。
        if (source.Asset is { Length: > 0 } asset) return asset;

        byte[]? bytes = ImageBytes.Of(source);
        if (bytes is null || bytes.Length == 0) return null;

        return "data:" + ImageBytes.MimeTypeOf(bytes) + ";base64," + System.Convert.ToBase64String(bytes);
    }

    /// <summary>把一个文件系统路径换算成 GTK 能画的 <c>file:///</c> URL（Path 与临时文件共用这一处）。</summary>
    static string ToFileUrlCore(string path)
    {
        // 反斜杠统一成正斜杠：URL 里只有 '/' 是分隔符。
        // Windows 的 "C:\assets\a.png" → "C:/assets/a.png"。
        string normalized = path.Replace('\\', '/');

        // 已经是 POSIX 绝对路径（/home/u/a.png）→ 补成 file:///home/u/a.png；
        // 盘符路径（C:/assets/a.png）→ 补成 file:///C:/assets/a.png。
        // 两者的区别只是"前缀要吃掉一个还是三个斜杠"，合并写成下面这样。
        return normalized.StartsWith("/", System.StringComparison.Ordinal)
            ? "file://" + normalized
            : "file:///" + normalized;
    }

    /// <summary>
    /// 生成 GTK 宿主控件的整段背景声明
    /// （<c>background-color</c> / <c>-image</c> / <c>-size</c> / <c>-position</c> / <c>-repeat</c>）。
    ///
    /// <para>
    /// <b>返回 <c>null</c> 表示"本平台画不了这个贴图"</b>，调用方必须<b>完全不写</b>
    /// 背景相关的属性 —— 与本框架 <c>null</c> 背景的"不干预"语义一致：
    /// 让主题的 CSS 规则继续生效，而不是留一个半写的样式把主题覆盖掉。
    /// </para>
    ///
    /// <para>
    /// <b>三条附属属性缺一不可</b>：
    /// <c>background-repeat: no-repeat</c> 是必须的（CSS 默认 <c>repeat</c>，
    /// 小图会平铺成一整片 —— 而平铺是本框架明确不做的语义）；
    /// <c>background-position: center</c> 也是必须的（CSS 默认左上角，
    /// 而"居中"才与 <see cref="ImageProjection"/> 的几何一致）；
    /// <c>background-size</c> 则由 <see cref="ToBackgroundSize"/> 给出。
    /// </para>
    ///
    /// <para>
    /// <c>background-color: transparent</c> 与渐变那条路同一个理由：
    /// 不清底色的话，主题给控件的底色会透过带 alpha 的贴图显出来。
    /// </para>
    ///
    /// <para>
    /// <b>整段文本由这里给出、GTK3 与 GTK4 共用</b>，是为了满足两个桥
    /// "样式文本逐字一致"的约定 —— 各自拼接哪怕只差一个空格，
    /// 也会让"渲染结果一致"这条第一优先失去可验证性。
    /// </para>
    /// </summary>
    public static string? ToGtkBackground(ImageBrush brush)
    {
        // 三种来源形态都在这里收敛成一条 file:/// URL（内存态会先落临时文件）。
        string? url = ToGtkImageUrl(brush.Source);
        if (url is null) return null;

        return FormattableString.Invariant(
            $"background-color: transparent; background-image: url(\"{url}\"); background-size: {ToBackgroundSize(brush.Stretch)}; background-position: center; background-repeat: no-repeat;");
    }
}
