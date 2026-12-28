namespace MicroSugar.Mxui;

/// <summary>
/// 一次消息框交互的结果 —— <b>用户按了哪个按钮</b>。
///
/// <para>
/// <b>★ 它与"用户取消了"不是同一件事</b>，也与"平台做不到"不是同一件事。
/// 三条出路的完整分工写在 <see cref="IMessageBoxPresenter.ShowAsync"/> 上，
/// 这里只说本枚举内部的一条：<see cref="None"/> 为什么必须存在。
/// </para>
///
/// <para>
/// <b>为什么要有 <see cref="None"/></b>：八平台里<b>有一批"不是按钮"的关闭方式</b> ——
/// Esc 键、Android 的返回键、点对话框外部、Windows 上点标题栏的关闭。
/// 这些关闭<b>不对应任何一个按钮</b>，用户没有表达"是"也没有表达"否"。
/// 如果硬把它们塞进某个按钮值（比如一律当 <see cref="Cancel"/>），
/// 调用方就会把"用户明确选择了取消"和"用户随手按了 Esc"当成同一件事处理 ——
/// 而这两者在业务上常常要分开（前者是拒绝，后者是"还没想好"）。
/// </para>
///
/// <para>
/// <b>取值与 <see cref="MessageBoxButtons"/> 的对称关系</b>：
/// <c>Ok</c> ↔ <see cref="Ok"/>、<c>OkCancel</c> ↔ <see cref="Ok"/> / <see cref="Cancel"/>、
/// <c>YesNo</c> ↔ <see cref="Yes"/> / <see cref="No"/>、
/// <c>YesNoCancel</c> ↔ <see cref="Yes"/> / <see cref="No"/> / <see cref="Cancel"/>。
/// 调用方因此可以按"我设了哪一组按钮"来穷举可能的结果。
/// </para>
///
/// <para>
/// ⚠️ <b>Wasm 上 <see cref="Cancel"/> 永远返回不了</b>：<c>window.confirm</c> 只有两个键，
/// <see cref="MessageBoxButtons.YesNoCancel"/> 在该平台降级成 <c>YesNo</c>。
/// </para>
///
/// <para>
/// </para>
/// </summary>
public enum MessageBoxResult
{
    /// <summary>
    /// 对话框消失了，但<b>没有任何按钮的语义与之对应</b>
    /// （Esc / 返回键 / 点外部 / 关闭按钮）。
    ///
    /// <para>
    /// ⚠️ 这<b>不是</b>"失败"，也<b>不是</b>"用户取消了"——
    /// 它是一个正常答案，只是内容是"用户没有做出选择"。
    /// 平台起不来是另一条路（<see cref="IMessageBoxPresenter.ShowAsync"/> 返回 <c>null</c>），
    /// 两者不要混。
    /// </para>
    /// </summary>
    None = 0,

    /// <summary>用户按了「确定」。</summary>
    Ok = 1,

    /// <summary>
    /// 用户按了「取消」。
    ///
    /// <para>
    /// ⚠️ <b>它只对应"真的有一个取消按钮被按下"</b>。
    /// 没有按钮语义的关闭走 <see cref="None"/>。
    /// </para>
    /// </summary>
    Cancel = 2,

    /// <summary>用户按了「是」。</summary>
    Yes = 3,

    /// <summary>用户按了「否」。</summary>
    No = 4,
}
