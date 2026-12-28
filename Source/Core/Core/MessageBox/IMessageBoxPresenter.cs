using System.Threading.Tasks;

namespace MicroSugar.Mxui;

/// <summary>
/// 「能把消息框呈现出来并等用户点按钮」的能力声明。
///
/// <para>
/// <b>为什么它不在 <see cref="IMessageBox"/> 上</b>：按本框架的异步划线规则 ——
/// 声明式目标（配置属性）<b>不能</b> async（setter 必须同步）；
/// 无返回值动作<b>不该</b> async；<b>本质异步、有返回值</b> 的才必须 async，
/// 而且<b>放能力接口、不进虚拟视图契约</b>。<see cref="ShowAsync"/> 三条全中：
/// 它要弹出一个模态对话框、要等人（可能是几秒，也可能挂在那儿很久）、并且要带回结果。
/// </para>
///
/// <para>
/// <b>判据走的是异步划线第三条</b>："<c>Task</c> 完成依据哪个事件？" ——
/// 消息框的 <c>Task</c> 完成依据<b>对话框关闭 + 用户点了哪个按钮</b>，这是个<b>事件</b>，
/// 所以是本质异步。
/// </para>
///
/// <para>
/// <b>★ 为什么不是同步的 <c>MessageBoxResult Show()</c></b>（这是本接口最容易被质疑的一处）：
/// </para>
/// <list type="table">
/// <item><term>WinUI / GTK4 / iOS / Android</term>
/// <description><b>实现不了</b> —— 原生只有回调或 <c>Task</c>
/// （<c>ContentDialog.ShowAsync</c> / <c>AlertDialog.ChooseAsync</c> / 动作回调）。
/// 硬做只能 sync-over-async 泵消息，正是本框架要避开的东西。</description></item>
/// <item><term>Wasm</term>
/// <description><c>confirm()</c> 能同步拿 <c>bool</c>，但<b>阻塞整个浏览器线程</b>，
/// 且只给得出"是 / 否"。</description></item>
/// <item><term>WinForms / GTK3</term>
/// <description>能实现（原生本就是阻塞的），但<b>只有这两家</b>。</description></item>
/// </list>
///
/// <para>
/// 反向看 <see cref="ShowAsync"/>：<b>没有一个平台实现不了</b>。
/// 原生异步的四家直接转发；原生阻塞的三家在 UI 线程上停在原生调用之后，
/// 返回一条<b>已完成</b>的 <c>Task</c>。
/// ⇒ <b>契约形态取"八平台都兑现得了"的那个，不是"哪边平台多"的那个。</b>
/// </para>
///
/// <para>
/// ⚠️ <b>"已完成 <c>Task</c>"不等于"假异步"</b>：假异步的定义是
/// "<c>Task</c> 里<b>不携带信息</b>"（发命令就返回）。本接口的 <c>Task</c> 携带
/// <see cref="MessageBoxResult"/>，不在其列。阻塞平台只是"<c>Task</c> 立刻就已完成"，
/// 不是"<c>Task</c> 没有意义"。
/// </para>
///
/// <para>
/// <b>为什么不提供同步重载</b>：两种形态并存会诱使调用方在 WinUI / iOS / Android / GTK4 上
/// 选错那个，而那四家上同步形态要么实现不了、要么死锁。<b>一个形态，一个选择。</b>
/// </para>
///
/// <para>
/// <b>为什么不加 <c>CancellationToken</c></b>：八平台<b>都取消不了</b> ——
/// 原生消息框一旦弹出，它的生命周期就归系统和用户，没有可编程的取消入口
/// （WinForms 的 <c>MessageBox.Show</c> 阻塞在当前线程；GTK3 的 <c>Run()</c> 同；
/// WinUI 的 <c>ContentDialog</c> 只有 <c>Hide()</c> 而没有"取消等待"；
/// Wasm 的 <c>confirm()</c> 同步到浏览器把它关掉为止）。
/// 加一个<b>谁也兑现不了</b>的参数，就是在契约上写一句假话 ——
/// 使用者会以为"取消"能生效，然后发现代码里那个 token 什么也没做。
/// <b>用户关掉对话框是返回值（<see cref="MessageBoxResult.None"/>），不是取消令牌。</b>
/// </para>
///
/// <para>
/// <b>实现要求</b>（与 <c>IFileDialogPresenter</c> 同一组硬约束）：
/// <list type="number">
/// <item><b>绝不抛</b> —— 参数非法、没有宿主、平台起不来，一律降级为返回 <c>null</c>。</item>
/// <item>返回的 <c>Task</c> <b>不得</b>以异常收场（faulted）。</item>
/// <item><b>阻塞平台不得让 <c>Task</c> 变成假异步</b>：用 <c>Task.FromResult</c> 直接返回
/// 那条已完成的 <c>Task</c>，<b>不要</b>套一层 <c>TaskCompletionSource</c>
/// （套了反而把"结果早就拿到"包装成一个假的等待）。</item>
/// <item>⚠️ <b>WinUI 有平台前置条件</b>：<c>ContentDialog</c> 需要 <c>XamlRoot</c>，
/// 取不到就<b>不打开</b>（返回 <c>null</c>）。这与 <c>Popup</c> 的 <c>0x8000FFFF</c>
/// 是同一族问题。</item>
/// </list>
/// </para>
///
/// <para>
/// </para>
/// </summary>
public interface IMessageBoxPresenter
{
    /// <summary>
    /// 把消息框呈现出来，等用户点按钮，返回结果。
    ///
    /// <para>
    /// <b>三条出路，各占一个位（这是本设计<b>唯一</b>必须定死的地方）</b>：
    /// </para>
    /// <list type="table">
    /// <item>
    ///   <term><c>null</c></term>
    ///   <description><b>没拿到结果</b> —— 平台不支持（handler 没实现本接口）、
    ///   或这次呈现起不来（没有可用的宿主、WinUI 取不到 <c>XamlRoot</c>、
    ///   同一实例上已有一次呈现在进行）。调用方要区分它与"用户关掉了"，读
    ///   <c>MessageBox.IsSupported</c>。</description>
    /// </item>
    /// <item>
    ///   <term><see cref="MessageBoxResult.None"/></term>
    ///   <description><b>对话框消失，但没有按钮语义与之对应</b>
    ///   （Esc / 返回键 / 点外部 / 关闭按钮）。这是一个明确、正常的答案，不是失败。</description>
    /// </item>
    /// <item>
    ///   <term>其余 <see cref="MessageBoxResult"/> 取值</term>
    ///   <description><b>用户点了某个按钮</b>。</description>
    /// </item>
    /// </list>
    ///
    /// <para>
    /// <b>为什么"没拿到结果"不用 <see cref="MessageBoxResult.None"/> 表达</b>：
    /// 那样"用户随手关了"和"这平台做不到"会混成同一个值，
    /// 而使用方对这两件事的处理完全不同 —— 前者应当安静收场，后者通常要给出替代路径
    /// （比如降级成写日志）。这与 <c>IFileDialogPresenter</c> 把
    /// "用户取消"与"没拿到结果"分开是同一条口径。
    /// </para>
    /// </summary>
    /// <param name="owner">
    /// <b>宿主（归属提示）</b>，可以为 <c>null</c>。
    ///
    /// <para>
    /// ⚠️ <b>它的类型是 <see cref="IVirtualView"/></b>（与
    /// <c>IFileDialogPresenter.ShowAsync</c> 同一决定）：这里收的是
    /// "<b>一个代表平台宿主的虚拟视图</b>"，而<b>不是</b>"某个具体的宿主对象"。
    /// 原因很直接 —— 各平台真正要的宿主根本不是同一种东西：
    /// WinUI 要 <c>XamlRoot</c>、Android 要 <b>Activity</b>、iOS 要 <b>ViewController</b>、
    /// macOS 要 <b>NSWindow</b>（sheet 依附）、WinForms 要 <c>IWin32Window</c>。
    /// 契约若写死成某一个，八个桥就会各自去猜"从它到我要的那个东西怎么转"，猜出八种语义。
    /// 用 <see cref="IVirtualView"/> 就把这件事<b>降级成一次普通的"平台对象之间的指代"</b>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么要显式传而不用全局"活动窗口"</b>：多窗口应用里
    /// "哪个窗口的消息框"是有意义的问题，而"活动窗口"的精度取决于平台事件质量
    /// （本框架对它的注释是"只当参考"）。<b>拿一个"只当参考"的值去决定模态归属，
    /// 在多窗口下猜错就是 bug。</b>
    /// </para>
    ///
    /// <para>
    /// <b>各桥怎么用它</b>：作为<b>归属提示</b>而非必需输入 —— 给不出宿主时应当退回
    /// "无宿主的模态呈现"，而<b>不是</b>直接返回 <c>null</c>。
    /// 两个例外：<b>Wasm</b> 整体忽略本参数（浏览器里没有"模态对话框依附某窗口"这回事）；
    /// <b>WinUI 则相反，它是硬要求</b> —— 没有宿主就拿不到 <c>XamlRoot</c>，
    /// <c>ContentDialog</c> 起不来，只能返回 <c>null</c>。
    /// </para>
    /// </param>
    Task<MessageBoxResult?> ShowAsync(IVirtualView? owner);
}
