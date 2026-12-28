using AContext = Android.Content.Context;
using AView = Android.Views.View;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥里<b>唯一的密度换算出口</b>：取 density、dp↔px 换算、矩形批量换算都收在这里。
///
/// <para>
/// <b>为什么需要它</b>：Core 的坐标与尺寸统一是<b>逻辑像素（dp）</b>，
/// 而 Android 的 <c>LayoutParameters</c> / <c>LayoutChange</c> / <c>WindowInsets</c>
/// 一律是<b>物理像素（px）</b>。两者之间的换算在这个桥里出现在 5 个文件、十几处，
/// 每处都重写一遍
/// <c>ctx?.Resources?.DisplayMetrics?.Density ?? 1f</c> 加 <c>(int)Math.Round(v * density)</c>。
/// 散着写有两个真实代价：
/// </para>
/// <list type="bullet">
/// <item><b>单位不一致会静默出错</b>：同一个值两处写入用了不同单位时，后写的会以错误比例
/// 覆盖先写的。ButtonHandler 的 <c>MapWidth/MapHeight</c> 注释里记着这个坑 ——
/// 它必须和 SetFrame 用同样的换算，否则 Canvas 容器里子视图尺寸/位置错乱。</item>
/// <item><b>取不到 Context 时的兜底要一致</b>：现在统一是 <c>1f</c>（见下）而不是各处自行决定。</item>
/// </list>
///
/// <para>
/// <b>取不到密度时退回 <c>1f</c>，不抛</b>：<c>Context</c> 为 null 只在"视图还没挂到窗口上"
/// 这类过渡态出现，这时按 1:1 处理与"当作没有缩放"同义，是各平台一致的降级姿态
/// （参见 <c>IBackgroundSetter</c> 的"绝不抛"契约）。真抛异常会把本该能跑的场景弄崩，
/// 而且这里的信息量也不足以让调用方做更有意义的事。
/// </para>
///
/// <para>
/// <b>只做"换算"，不做"缓存"</b>：密度会随"用户改系统字号/显示大小、投屏到外接屏"变化，
/// 缓存了就得处理失效。每次取一次 <c>DisplayMetrics.Density</c> 是一次字段读取，成本可忽略。
/// </para>
///
/// <para>
/// 与 <c>IWindow.GetDisplayDensity()</c> 的关系：那是<b>Core 公开面</b>上给用户问
/// "本机密度是多少"的入口（返回值语义由各平台自行定义）；本类是<b>Android 平台</b>的换算工具，
/// 不做跨平台承诺。两者互不替代 —— 前者回答"是多少"，后者负责"怎么换"。
/// </para>
/// <para>Of 对平台扩展工程公开，以便 Android.Render 复用同一个密度来源；数值换算仍由桥内布局入口负责。</para>
/// </summary>
public static class Dpi
{
    /// <summary>本机密度（1dp = 多少个物理像素）。取不到时返回 <c>1f</c>。</summary>
    public static float Of(AContext? context)
        => context?.Resources?.DisplayMetrics?.Density ?? 1f;

    /// <summary>视图所属上下文的密度。取不到时返回 <c>1f</c>。</summary>
    public static float Of(AView? view)
        => Of(view?.Context);

    /// <summary>
    /// dp（逻辑像素）→ px（物理像素），四舍五入。
    ///
    /// <para>
    /// 用 <c>Math.Round</c> 而不是直接截断：截断在 2.625 这种非整数密度下会系统性偏小
    /// （例如 100dp → 262.5px，截断得 262，累积到布局边上就是 1px 的缝）。
    /// </para>
    /// </summary>
    internal static int ToPx(double dp, float density)
        => (int)Math.Round(dp * density);

    /// <summary>dp → px，密度从视图取。取不到密度时按 1:1。</summary>
    internal static int ToPx(double dp, AView? view)
        => ToPx(dp, Of(view));

    /// <summary>
    /// px（物理像素）→ dp（逻辑像素）。
    ///
    /// <para>
    /// <b>这是换算，不是截断</b>：返回值保持 <c>double</c>，调用方要整数再自己取整。
    /// 用整型会在"173px ÷ 2.625 = 65.9dp"这类地方丢掉精度，
    /// 而 dp 值往往还要参与后续算术（如 <c>ClientHeight - padding</c>），误差会累积。
    /// </para>
    /// </summary>
    internal static double ToDp(int px, float density)
        => px / density;

    /// <summary>px → dp，密度从视图取。取不到密度时按 1:1。</summary>
    internal static double ToDp(int px, AView? view)
        => ToDp(px, Of(view));

    /// <summary>
    /// 把 Core 给的逻辑像素矩形整体换算成 Android 的物理像素坐标。
    ///
    /// <para>
    /// 顺带承担"定类型"的职责：返回值就是 <c>FrameLayout.LayoutParams</c> 需要的四个 int，
    /// 调用方不用再逐个 <c>Math.Round</c>。这与 <c>MxuiPlatformCommands.MapSetFrame</c> 的
    /// 落点直接对齐 —— 那个方法本来就是在做这件事。
    /// </para>
    ///
    /// <para>
    /// <b>不做任何 clamp</b>：负的 <c>X/Y</c> 是合法输入（Core 允许元素被布局到容器外，
    /// 例如 Canvas 里的负坐标），裁掉反而会改变语义。尺寸的兜底由调用方按各自场景处理
    /// （FrameLayout 收负尺寸会抛，故 <c>MapSetFrame</c> 自己夹了一次）。
    /// </para>
    /// </summary>
    internal static (int Left, int Top, int Width, int Height) ToPx(Rect rect, float density)
        => (ToPx(rect.X, density), ToPx(rect.Y, density),
            ToPx(rect.Width, density), ToPx(rect.Height, density));

    /// <summary>把逻辑像素矩形整体换算成物理像素，密度从视图取。</summary>
    internal static (int Left, int Top, int Width, int Height) ToPx(Rect rect, AView? view)
        => ToPx(rect, Of(view));
}
