namespace MicroSugar.Mxui;

/// <summary>
/// 滚动条的显示策略。取值与命名对齐 WinUI（<c>Auto</c> / <c>Disabled</c> / <c>Hidden</c> / <c>Visible</c>），
/// 不自创命名 —— 这套取值是八个平台里表达力最全的一组，其余平台都能映射到它（见下表）。
///
/// <para>
/// <b>四个取值的区别只有两问：「显不显示」与「让不让滚」</b>：
/// <list type="table">
/// <item><term><see cref="Auto"/></term><description>内容超出才显示；让滚。（各平台的原生默认）</description></item>
/// <item><term><see cref="Disabled"/></term><description>不显示；<b>不让滚</b>（用户与程序化滚动都不行）。</description></item>
/// <item><term><see cref="Hidden"/></term><description>不显示；<b>仍可滚</b>（程序化滚动 / 键盘 / 触摸都生效）。</description></item>
/// <item><term><see cref="Visible"/></term><description>始终显示；让滚。</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>八平台落点（2026-09-16 逐个读绑定 / 探针取证）</b>：
/// <list type="bullet">
/// <item>WinUI —— <c>ScrollBarVisibility</c>，<b>四值原生一致</b>。</item>
/// <item>GTK3 / GTK4 —— <c>hscrollbar-policy</c> / <c>vscrollbar-policy</c>（<c>Gtk.PolicyType</c>：
/// <c>ALWAYS</c> / <c>AUTOMATIC</c> / <c>NEVER</c> / <c>EXTERNAL</c>，<b>已实测</b>）。
/// <c>EXTERNAL</c> 意为"滚动条不在本控件内"，本框架不用。</item>
/// <item>Wasm —— <c>overflow</c> 样式：<c>auto</c> / <c>hidden</c> / <c>scroll</c>。</item>
/// <item>WinForms —— <c>AutoScroll</c>（把"启用"与"滚动条"混在一个布尔里）。</item>
/// <item>Android —— <c>HorizontalScrollBarEnabled</c> / <c>VerticalScrollBarEnabled</c>（布尔）。</item>
/// <item>iOS —— <c>ShowsHorizontalScrollIndicator</c> / <c>ShowsVerticalScrollIndicator</c>（布尔）。</item>
/// <item>macOS —— <c>HasHorizontalScroller</c> / <c>HasVerticalScroller</c>（布尔）+ <c>AutohidesScrollers</c>。</item>
/// </list>
/// 布尔平台把 <c>true</c> 映射到 <see cref="Auto"/>、<c>false</c> 到 <see cref="Disabled"/>。
/// </para>
///
/// <para>
/// ⚠️ <b><see cref="Disabled"/> 与 <see cref="Hidden"/> 的区别在 Wasm 上表达不了</b>（2026-09-16 实测）：
/// <c>overflow:hidden</c> 的容器<b>仍然可以</b>被程序化滚动（<c>el.scrollTop = 400</c> 实测生效，值就是 400）——
/// 它只挡用户手势，不挡脚本赋值。所以 <see cref="Disabled"/> 的"连程序化滚动也不行"这一半，
/// 必须由 Core 在 <c>ScrollTo</c> 里拦住，不能指望平台。
/// </para>
/// </summary>
public enum ScrollBarVisibility
{
    /// <summary>内容超出视口时才显示滚动条；允许滚动。<b>默认值</b>（与八个平台的原生默认一致）。</summary>
    Auto,

    /// <summary>不显示滚动条，且<b>不允许滚动</b> —— 用户手势与程序化滚动都不生效。</summary>
    Disabled,

    /// <summary>不显示滚动条，但<b>仍然允许滚动</b> —— 程序化滚动、键盘、触摸手势都生效。</summary>
    Hidden,

    /// <summary>始终显示滚动条（内容没超出时也占位）；允许滚动。</summary>
    Visible,
}
