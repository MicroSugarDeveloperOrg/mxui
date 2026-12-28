namespace MicroSugar.Mxui;

/// <summary>
/// 键盘按下 / 抬起事件的参数。按键事件有<b>拦截</b>语义：任何一层把
/// <see cref="Handled"/> 置 <c>true</c>，Core 路由立即停止，且平台侧会据此
/// 吃掉这个原生事件（例如 Wasm 的 <c>preventDefault()</c>，拦 Ctrl+S 防浏览器存网页）。
///
/// <para>
/// <b>事件与上报成对</b>（与 <see cref="MicroSugar.Mxui.Input.ModifierKeys"/> 所在的
/// 指针通道同一姿态）：<c>KeyDown</c> / <see cref="IView.OnKeyDown"/> 是"平台 → 虚拟视图"
/// 的既定上报模式 —— 平台原生键盘事件到达时，桥对窗口调 <see cref="IView.OnKeyDown"/>，
/// Core 路由把它派给焦点视图、沿可视树向上冒泡，最后落到窗口级 <c>KeyDown</c> 事件。
/// </para>
///
/// <para>
/// <b>路由顺序</b>（见 <see cref="IView.KeyDown"/>）：
/// 焦点视图 → 沿可视树向上 → 窗口级。任一层 <see cref="Handled"/> 即停。
/// </para>
///
/// <para>
/// <b>文本录入不在本通道</b>：中文 IME 组合过程只会以
/// <see cref="MicroSugar.Mxui.Input.Key.ImeProcessed"/> 或不触发出现。
/// 文字由独立的 <see cref="Input.TextInputEventArgs"/> 通道提交，不能从按键码猜测。
/// </para>
/// </summary>
public class KeyEventArgs : EventArgs
{
    /// <summary>
    /// 构造事件参数。
    /// </summary>
    /// <param name="key">哪个键。平台译不出时为 <see cref="Input.Key.None"/>，不猜。</param>
    /// <param name="modifiers">事件发生时按着的修饰键（平台分不出就报
    /// <see cref="Input.ModifierKeys.None"/>，与指针通道同一立场）。</param>
    /// <param name="isRepeat">是否为按住不放产生的自动重复（平台给不出就报 <c>false</c>）。</param>
    public KeyEventArgs(Input.Key key, Input.ModifierKeys modifiers = Input.ModifierKeys.None, bool isRepeat = false)
    {
        Key = key;
        Modifiers = modifiers;
        IsRepeat = isRepeat;
    }

    /// <summary>哪个键。平台译不出时为 <see cref="Input.Key.None"/>，不猜。</summary>
    public Input.Key Key { get; }

    /// <summary>Optional layout-aware key symbol supplied by a platform adapter. This identifies a
    /// shortcut, not committed/IME text. When absent, mnemonic handling only maps A-Z and 0-9.</summary>
    public string? KeySymbol { get; set; }

    /// <summary>Native IME/marked-text processing is active. Commands and framework Tab navigation
    /// must leave this event to the platform; this does not itself mean Handled.</summary>
    public bool IsComposing { get; set; }

    /// <summary>The focused editor reserves this key for native default editing. Local/window
    /// InputBindings must not consume it, even if native processing has not run yet.</summary>
    public bool IsTextInputReserved { get; set; }

    /// <summary>A native control implemented a command for this key by its platform's own processing: routing
    /// stops (no other binding, handler or window behaviour runs) but the key is not marked handled, so the native control
    /// receives it.</summary>
    public bool IsLeftToPlatform { get; private set; }
    /// <summary>See <see cref="IsLeftToPlatform"/>. Called from a native control's command implementation.</summary>
    public void LeaveToPlatform() => IsLeftToPlatform = true;

    /// <summary>
    /// 事件发生时按着的修饰键。<b>平台分不出就报
    /// <see cref="Input.ModifierKeys.None"/>，不猜</b> —— 宁可漏报也不误报，
    /// 否则基于修饰键的快捷键分支会在错误的前提下执行。
    /// </summary>
    public Input.ModifierKeys Modifiers { get; }

    /// <summary>
    /// 是否为按住不放产生的自动重复。<b>平台给不出就报 <c>false</c></b>。
    /// </summary>
    public bool IsRepeat { get; }

    /// <summary>
    /// 是否已被处理。默认 <c>false</c>；任何一层（视图、窗口）把它置 <c>true</c> 后：
    /// <list type="bullet">
    /// <item>Core 路由<b>立即停止</b>，后续层不再收到本事件；</item>
    /// <item>平台侧<b>吃掉原生事件</b>（Wasm <c>preventDefault()</c>；
    /// 桌面端不再继续原生默认处理）。</item>
    /// </list>
    /// <b>路由结束后平台会回读本属性</b>，所以在事件处理器之外改它没有意义。
    /// </summary>
    public bool Handled { get; set; }
    // The drawing element that already offered this key to its bindings and interactions (once per element).
    internal object? InputPreprocessedBy;
    // The element whose default-key yield was decided for this key, and the decision (asked once per element).
    internal object? YieldDecidedBy;
    internal bool YieldDecision;

    /// <inheritdoc />
    public override string ToString()
        => $"{Key} [{Modifiers}]{(IsRepeat ? " (repeat)" : "")}{(Handled ? " handled" : "")}";
}
