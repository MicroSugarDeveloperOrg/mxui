using Microsoft.UI.Xaml.Controls;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 桥的平台元素：<b>持有一个 <c>ContentDialog</c>，并在每次呈现前重置"关掉的方式"</b>。
///
/// <para>
/// <b>为什么需要一个持有物，而不是直接把 <c>ContentDialog</c> 当平台元素</b>：
/// 需要记住两件<b>不属于原生对象</b>的状态 ——
/// ① 创建失败的记忆位（见 <see cref="Native"/>）；
/// ② <b>"这次是用户按了 Close 按钮，还是按 Esc / 点外部关掉的"</b>（见 <see cref="CloseButtonPressed"/>）。
/// 后者是本桥最要紧的一处，理由见下。
/// </para>
///
/// <para>
/// <b>★ 为什么必须有 <see cref="CloseButtonPressed"/> 这个位</b>：
/// <c>ContentDialog.ShowAsync()</c> 的返回值是 <c>ContentDialogResult</c>，它<b>只有三个值</b>
/// （<c>None</c> / <c>Primary</c> / <c>Secondary</c>，<c>[实测]</c> 见包自带 XML），
/// 而包自带 XML 对 <c>None</c> 的原文是
/// <c>"No button was tapped."</c> ——
/// <b>它把"用户按了 Close 按钮"和"用户按了 Esc / 点了对话框外部"合并成了同一个值</b>。
/// </para>
///
/// <para>
/// 但本框架的契约把这两件事分得很开：
/// 按了取消按钮 = <see cref="MessageBoxResult.Cancel"/>（用户<b>明确拒绝</b>），
/// 按 Esc / 点外部 = <see cref="MessageBoxResult.None"/>（用户<b>没有做出选择</b>）。
/// 把它们混起来，调用方就没法区分"用户不要"和"用户还没想好" ——
/// 而这两者在业务上常常要分开处理。
/// </para>
///
/// <para>
/// <b>分开的手段</b>：订阅 <c>ContentDialog.CloseButtonClick</c>
/// （包自带 XML 原文 <c>"Occurs after the close button has been tapped."</c>，<c>[实测]</c> 存在）。
/// 于是规则变成确定的、可测的一条：
/// </para>
/// <list type="table">
/// <item><term><c>ContentDialogResult.Primary</c></term><description>主按钮 → <c>Ok</c> 或 <c>Yes</c>（按 <c>Buttons</c> 反推）。</description></item>
/// <item><term><c>ContentDialogResult.Secondary</c></term><description>次按钮 → <c>No</c>。</description></item>
/// <item><term><c>ContentDialogResult.None</c> 且 <see cref="CloseButtonPressed"/></term><description>→ <c>Cancel</c>（真的按了取消按钮）。</description></item>
/// <item><term><c>ContentDialogResult.None</c> 且<b>没</b>按 Close</term><description>→ <c>None</c>（Esc / 点外部 / 关闭）。</description></item>
/// </list>
///
/// <para>
/// ⚠️ <b>不要使用简化规则</b>（"只要本次设了 Close 按钮文案就报 <c>Cancel</c>"），
/// 那会把 Esc 也报成 <c>Cancel</c>、<b>违反取消语义</b>。
/// 实现按上面这张精确表走。
/// </para>
///
/// <para>
/// ⚠️ <b><see cref="Dispose"/> 只是断开引用，不是释放原生资源</b>：
/// WinRT 的投影对象<b>没有实现 <c>IDisposable</c></b>（CsWinRT 用终结器回收 COM 引用），
/// 所以这里没有"必须显式释放的非托管缓冲"这回事。写成 <c>IDisposable</c>
/// 是为了与其余桥的持有物<b>形态一致</b>（<c>PlatformView</c> 的释放动作签名要求一个 <c>Action</c>）——
/// 与 <see cref="FileDialogPlatform"/> 同一姿态。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    private ContentDialog? _native;
    private bool _disposed;

    /// <summary>
    /// 创建失败的记忆位。
    ///
    /// <para>
    /// <b>为什么要记</b>：<see cref="Native"/> 是懒创建，而懒创建的触发点是
    /// <b>构造期的第一条属性映射</b>（<c>new MessageBox { Message = "…" }</c> 就会走到）——
    /// 失败后若不记，下一个映射又会在 <c>??=</c> 上重试一次，把同一颗雷反复引爆。
    /// 记下之后后续映射全部看到 <c>null</c>、如实落空，
    /// 呈现侧的出口是"native 为 null → <c>ShowAsync</c> 返回 null（这次起不来）"——
    /// 正是契约设计好的那条路，而不是让"平台起不来对话框"把<b>整个调用序列</b>炸掉。
    /// </para>
    /// </summary>
    private bool _creationFailed;

    /// <summary>
    /// <b>本次呈现</b>里用户是否按了 Close 按钮。
    ///
    /// <para>
    /// 由 <c>ContentDialog.CloseButtonClick</c> 置位，每次呈现前由
    /// <see cref="ResetForShow"/> 清零。语义与它为什么必须存在，见类型注释。
    /// </para>
    /// </summary>
    public bool CloseButtonPressed { get; private set; }

    /// <summary>
    /// 底层对话框。<b>首次访问时创建</b>。
    ///
    /// <para>
    /// <b>为什么是懒创建</b>：创建要跑在 UI 线程上，而 <c>CreatePlatformElement()</c>
    /// 的调用时机由框架决定、桥无法保证线程 —— 懒创建把"建对象"推迟到
    /// <b>第一次属性映射</b>（那时已经在配置阶段、线程由调用方保证），
    /// 与 <see cref="FileDialogPlatform.Native"/> 同一处置。
    /// </para>
    ///
    /// <para>
    /// <b>创建抛异常时返回 <c>null</c> 而不是让异常冒出去</b>：
    /// 本属性的读点在属性映射里，而映射的触发点是<b>构造期</b>的配置赋值 ——
    /// 让异常从这里冒出去，一个"平台起不来对话框"就会把<b>整个对象的构造</b>
    /// 连同应用启动序列一起炸掉。契约里"起不来"有自己的出路（呈现返回 null）。
    /// </para>
    ///
    /// <para>已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 null 是正常的，不是故障。</para>
    /// </summary>
    public ContentDialog? Native
    {
        get
        {
            if (_disposed || _creationFailed) return null;

            if (_native is null)
            {
                try
                {
                    var dialog = new ContentDialog();

                    // ★ 这个订阅必须在建对象时挂上，而且只挂一次：
                    //   它是区分"按了取消按钮"与"按 Esc / 点外部"的**唯一**手段（见类型注释）。
                    //   挂一次就够 —— 标志位每次呈现前由 ResetForShow 清零。
                    dialog.CloseButtonClick += OnCloseButtonClick;

                    _native = dialog;
                }
                catch (Exception)
                {
                    // 无交互式桌面、XAML 框架未就绪等平台事实。
                    _creationFailed = true;
                }
            }

            return _native;
        }
    }

    /// <summary>
    /// 一次呈现开始前调用：清掉上一次的"关掉方式"记忆。
    ///
    /// <para>
    /// <b>为什么必须清</b>：同一个消息框对象（Controls 侧的 <c>MessageBox</c>）可以被呈现多次
    /// （对象式用法允许），而 <see cref="CloseButtonPressed"/> 是<b>本次</b>的事实。
    /// 不清的话，第二次呈现按 Esc 会被误报成 <c>Cancel</c> ——
    /// 一个只在"第二次呈现"时复现的错误。
    /// </para>
    /// </summary>
    public void ResetForShow() => CloseButtonPressed = false;

    /// <summary>
    /// 断开对话框的引用（幂等）。由 <c>PlatformView&lt;MessageBoxPlatform&gt;</c> 的
    /// 释放动作在 <c>DisconnectHandler</c> 时调用。
    ///
    /// <para>⚠️ 这里<b>没有</b>"释放非托管缓冲"这回事 —— 理由见类型注释。</para>
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_native is not null)
        {
            // 解订阅是卫生，不是必需：对象一起被回收，但这个委托握着本对象。
            _native.CloseButtonClick -= OnCloseButtonClick;
        }

        _native = null;
    }

    private void OnCloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        => CloseButtonPressed = true;
}
