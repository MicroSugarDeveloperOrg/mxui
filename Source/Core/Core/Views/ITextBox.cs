using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>
/// 「单行文本输入」的意图声明 —— native 映射路线的编辑控件。
///
/// <para>
/// <b>它解决什么</b>：文本输入是 README 立项时"为什么主要控件走原生映射"的
/// 最硬核理由 —— <b>IME（输入法）与无障碍是自绘路线最难啃的两块</b>，而八个平台的
/// 原生输入框（WinForms <c>TextBox</c>、GTK <c>Gtk.Entry</c>、WinUI <c>TextBox</c>、
/// Android <c>EditText</c>、iOS <c>UITextField</c>、macOS <c>NSTextField</c>……）
/// 全部自带这两样。自绘路线已有 <c>DrawingTextBox</c>（画在自绘表面里），
/// 两条路线并存不互通，但一份排版/文本语义在两边一致
///（对齐复用 <see cref="TextLayoutAlignment"/>，字体复用
/// <see cref="Typography.FontDescriptor"/>，测量复用 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>）。
/// </para>
///
/// <para>
/// <b>Text 是双向属性，防回环是本接口的核心契约</b>：用户程序化赋值 →
/// 下发平台；用户在平台侧输入 → 平台调 <see cref="OnTextChanged"/> 回灌。
/// 两条路必须不会互相触发成死循环 —— 实现方（<c>TextBox</c>）内部有闸门，
/// 桥可以放心"每收到一次原生事件就报一次、每次程序化赋值就写一次"
/// （与 <see cref="IScrollViewer"/> 的偏移通道同一条约定）。
/// 桥侧<b>推荐</b>再做一层值比较（程序化写入触发的平台事件不上报，
/// 免得订阅方白响一次），Core 侧闸门是第二道兜底 —— 双层保险。
/// </para>
///
/// <para>
/// <b>平台支持差异走能力矩阵</b>：WinForms 没有原生占位符（v1 降级），
/// </para>
/// </summary>
public interface ITextBox : IView, IVirtualView, IForeground
{
    /// <summary>输入框的文本。默认 <c>null</c>（空）。
    /// 双向属性：程序化赋值下发平台；平台输入经 <see cref="OnTextChanged"/> 回灌。</summary>
    string? Text { get; set; }

    /// <summary>内容为空时显示的占位提示。默认 <c>null</c>（无）。
    /// 不影响 <see cref="Text"/> 的值 —— 平台只负责显示。</summary>
    string? Placeholder { get; set; }

    /// <summary>
    /// <b>用户意图</b>的只读态。默认 <c>false</c>。
    /// 只读 ≠ 禁用（<see cref="IView.Focusable"/> 仍为 true、文本仍可选中复制）——
    /// 与各平台 "readonly" 的原生语义一致。
    /// </summary>
    bool IsReadOnly { get; set; }

    /// <summary>密码模式：显示回显符而不是原文。默认 <c>false</c>。
    /// 只影响<b>显示</b>，<see cref="Text"/> 里始终是原文（八个平台的密码框同义）。</summary>
    bool IsPassword { get; set; }

    /// <summary>可输入的最大字符数，<b>0 = 不限</b>（WinForms/GTK/WinUI/Android 同语义）。
    /// 过滤发生在平台输入管道里（超长输入被平台拒绝），Core 不做二次校验。</summary>
    int MaxLength { get; set; }

    /// <summary>约束宽度内的水平对齐。默认 <see cref="TextLayoutAlignment.Start"/>。</summary>
    TextLayoutAlignment TextAlignment { get; set; }

    /// <summary>
    /// 输入文字的排版样式（族、号、粗斜体）。默认 <c>new FontDescriptor()</c> =
    /// 应用默认字族；未配置 Fonts.DefaultFamily 时保留平台主题字体。
    /// </summary>
    FontDescriptor TextStyle { get; set; }

    /// <summary>
    /// 文本内容变化（用户在平台侧输入导致）时由实现方触发。订阅方通常是用户代码。
    ///
    /// <para>
    /// <b>只在内容真的变了时触发</b>：程序化赋值（值与平台一致）不算变化 ——
    /// 桥侧值比较负责不上报，Core 侧闸门负责不回写。
    /// </para>
    /// </summary>
    /// <summary>The selection or caret changed. Raised by the text box; handlers report platform changes
    /// through <see cref="OnSelectionChanged"/>.</summary>
    event EventHandler? SelectionChanged;

    /// <summary>Platform report: the selection or caret changed.</summary>
    void OnSelectionChanged();

    event EventHandler<TextChangedEventArgs>? TextChanged;

    /// <summary>
    /// 平台桥在原生文本变化事件里调用：把"平台落下来的最终文本"上报给虚拟视图。
    ///
    /// <para>
    /// <b>实现方义务（闸门）</b>：接受 <paramref name="e"/> 的 <c>Text</c> 为新值
    /// （原样接受，不二次加工），但这次赋值<b>不得再下发回平台</b> ——
    /// 否则 Core → 平台 → Core 成死循环。订阅方拿到的 <see cref="TextChanged"/>
    /// 在赋值之后触发（订阅方在回调里改 <see cref="Text"/> 会正常下发）。
    /// </para>
    /// </summary>
    void OnTextChanged(TextChangedEventArgs? e);
}
