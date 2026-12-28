namespace MicroSugar.Mxui;

/// <summary>
/// 消息框上的按钮组合。四档，<b>与 <see cref="MessageBoxResult"/> 的取值对称</b>。
///
/// <para>
/// <b>为什么是"一个接口 + 一个枚举"，而不是 <c>OkMessageBox</c> / <c>YesNoMessageBox</c> …</b>
/// （与 <see cref="FileDialogMode"/> 同款结论）：八平台都是
/// <b>一次配置 + 一次呈现</b>，配置面（文案 / 图标 / 默认按钮）几乎完全重叠，
/// 差异只在"支持哪几种按钮组合"。拆成四个类型会让 8 桥 × 4 的矩阵里出现大片重复。
/// </para>
///
/// <para>
/// <b>★ 逐平台落地位</b>（<c>[实测]</c>）：
/// </para>
/// <list type="table">
/// <item><term><see cref="Ok"/></term><description><b>8/8</b>。</description></item>
/// <item><term><see cref="OkCancel"/></term><description><b>8/8</b>。</description></item>
/// <item><term><see cref="YesNo"/></term>
/// <description><b>7/8 + 1 近似</b> —— Wasm 上落到 <c>window.confirm</c>，
/// 它的两个键在语义上就是"是 / 否"（虽然原生文案是"确定 / 取消"）。</description></item>
/// <item><term><see cref="YesNoCancel"/></term>
/// <description><b>7/8 + 1 降级</b> —— 见下面的 ⚠️。</description></item>
/// </list>
///
/// <para>
/// <b>★ 为什么"按钮数上限"是这张表的真正约束</b>：三键组合需要三个按钮位，
/// 而 <b>WinUI 恰好只有三个</b>（<c>Primary</c> / <c>Secondary</c> / <c>Close</c>）、
/// <b>Android 也恰好只有三个</b>（<c>Positive</c> / <c>Negative</c> / <c>Neutral</c>）——
/// <b>刚好够，不是宽裕</b>。所以本枚举<b>不能</b>再加第四档（如 <c>RetryCancel</c> /
/// <c>AbortRetryIgnore</c>，那两个只有 WinForms 有）。
/// </para>
///
/// <para>
/// ⚠️ <b>Wasm 上 <see cref="YesNoCancel"/> 降级成 <see cref="YesNo"/></b>：
/// <c>window.confirm</c> 只有两个键，<b>取消键无法表达</b>，
/// 于是 <see cref="MessageBoxResult.Cancel"/> 在该平台<b>永远返回不了</b>。
/// 这与文件对话框 Wasm 桥"Save 降级成触发下载"是同一姿态 ——
/// <b>能力最少的平台如实少给能力</b>，而不是拒绝整个调用
/// （那会让 <c>IsSupported</c> 恒真的语义变脏）。
/// </para>
///
/// <para>
/// ⚠️ <b>GTK3 上没有现成的三键枚举值</b>：<c>Gtk.ButtonsType</c> 只有 6 个值、
/// <b>没有 <c>YesNoCancel</c></b>（<c>[实测]</c>，看枚举名会以为有），
/// 该桥<b>必须</b>用 <c>Dialog.AddButton(text, ResponseType)</c> 自组三键。
/// GTK4 同理。这是"看枚举名会写错"的一处，已写进代码注释。
/// </para>
///
/// <para>
/// </para>
/// </summary>
public enum MessageBoxButtons
{
    /// <summary>只有一个「确定」。<b>8/8 支持</b>。</summary>
    Ok = 0,

    /// <summary>「确定」+「取消」。<b>8/8 支持</b>。</summary>
    OkCancel = 1,

    /// <summary>
    /// 「是」+「否」。<b>7/8 + 1 近似</b>。
    ///
    /// <para>
    /// ⚠️ Wasm 上落到 <c>window.confirm</c>，原生文案是"确定 / 取消"而非"是 / 否" ——
    /// 这是浏览器自绘的固定文案，框架<b>改不了</b>，如实接受。
    /// </para>
    /// </summary>
    YesNo = 2,

    /// <summary>
    /// 「是」+「否」+「取消」。<b>7/8 + 1 降级</b>。
    ///
    /// <para>
    /// ⚠️ <b>Wasm 上降级成 <see cref="YesNo"/></b>：
    /// <c>window.confirm</c> 只有两个键，<see cref="MessageBoxResult.Cancel"/> 永不返回。
    /// </para>
    /// </summary>
    YesNoCancel = 3,
}
