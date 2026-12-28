using System.Threading.Tasks;

namespace MicroSugar.Mxui;

/// <summary>
/// 「能把文件对话框呈现出来并等用户操作」的能力声明。
///
/// <para>
/// <b>为什么它不在 <see cref="IFileDialog"/> 上</b>：按本框架的异步划线规则 ——
/// 声明式目标（配置属性）<b>不能</b> async（setter 必须同步）；
/// 无返回值动作<b>不该</b> async；<b>本质异步、有返回值</b> 的才必须 async，
/// 而且<b>放能力接口、不进虚拟视图契约</b>。<see cref="ShowAsync"/> 三条全中：
/// 它要弹出一个模态对话框、要等人（可能是几秒或几分钟）、并且要带回结果。
/// </para>
///
/// <para>
/// 这与 <c>IBackgroundSetter</c> 的"<b>能力查询而非类型枚举</b>"是同一个思路：
/// 框架侧 <c>if (handler is IFileDialogPresenter p)</c> 一判即可，
/// 不支持的 handler 静默返回中性值。
/// </para>
///
/// <para>
/// <b>为什么<b>不</b>加 <c>CancellationToken</c></b>：八平台<b>都取消不了</b> ——
/// 原生对话框一旦弹出，它的生命周期就归系统和用户，没有可编程的取消入口
/// （WinForms 的 <c>ShowDialog</c> 阻塞在当前线程；
/// macOS 的 <c>Begin</c> 只有回调；iOS 的 document picker 只有
/// <c>WasCancelled</c>；Android 的 <c>Intent</c> 是另一个进程的界面）。
/// 加一个<b>谁也兑现不了</b>的参数，就是在契约上写一句假话 ——
/// 使用者会以为"取消"能生效，然后发现代码里那个 token 什么也没做。
/// <b>用户取消是返回值，不是异常，也不是取消令牌</b>（见 <see cref="ShowAsync"/>）。
/// </para>
///
/// <para>
/// <b>实现要求</b>（同 <c>IBackgroundSetter</c> 的硬约束）：
/// <list type="number">
/// <item><b>绝不抛</b> —— 参数非法、没有宿主、平台起不来，一律降级为返回 <c>null</c>。</item>
/// <item>返回的 <c>Task</c> <b>不得</b>以异常收场（faulted）。</item>
/// <item>不得阻塞调用线程等待用户 —— 必须真的异步
/// （WinForms 桥在 <c>ShowDialog</c> 返回后由 <c>TaskCompletionSource</c> 收官，
/// 而不是让调用方同步等）。</item>
/// </list>
/// </para>
/// </summary>
public interface IFileDialogPresenter
{
    /// <summary>
    /// 把对话框呈现出来，等用户选完，返回结果。
    ///
    /// <para>
    /// <b>三条出路，各占一个位（这是本设计<b>唯一</b>必须定死的地方）</b>：
    /// </para>
    /// <list type="table">
    /// <item>
    ///   <term><c>null</c></term>
    ///   <description><b>没拿到结果</b> —— 平台不支持（handler 没实现本接口）、
    ///   或这次呈现起不来（没有可用的宿主等）。调用方要区分它与"用户取消"，
    ///   读 <c>IsSupported</c>。</description>
    /// </item>
    /// <item>
    ///   <term><see cref="FileDialogResult"/>，<c>Files</c> 为空</term>
    ///   <description><b>用户取消 / 关闭了对话框</b>。这是一个明确、正常的答案，
    ///   不是失败。</description>
    /// </item>
    /// <item>
    ///   <term><see cref="FileDialogResult"/>，<c>Files</c> 非空</term>
    ///   <description><b>用户选了东西</b>。<see cref="FileDialogMode.Save"/> 下
    ///   也会有一项 —— 保存的目标文件（哪怕它还不存在）。</description>
    /// </item>
    /// </list>
    ///
    /// <para>
    /// <b>为什么"没拿到结果"不用空列表表达</b>：那样"用户不想选"和"这平台做不到"
    /// 会混成同一个值，而使用方对这两件事的处理完全不同 ——
    /// 前者应当安静收场，后者通常要给出替代路径。
    /// </para>
    /// </summary>
    /// <param name="owner">
    /// <b>宿主（归属提示）</b>，可以为 <c>null</c>。
    ///
    /// <para>
    /// ⚠️ <b>它的类型是 <see cref="IVirtualView"/></b>（此前草案写的是
    /// <c>IWindow</c>）：这里收的是"<b>一个代表平台宿主的虚拟视图</b>"，
    /// 而<b>不是</b>"某个具体的宿主对象"。原因很直接 ——
    /// 四个平台真正要的宿主根本不是同一种东西：
    /// Android 要的是 <b>Activity</b>、iOS 要的是 <b>ViewController</b>、
    /// macOS 的 sheet 依附的是 <b>NSWindow</b>、Windows 要的是 <b>hwnd</b>。
    /// 契约若写死成某一个（<c>IWindow</c> 会让人以为"宿主就是那个 Window 对象"），
    /// 八个桥就会各自去猜"从 Window 到我要的那个东西怎么转"，猜出八种语义。
    /// 用 <see cref="IVirtualView"/> 就把这件事<b>降级成一次普通的"平台对象之间的指代"</b>，
    /// 由各桥<b>自己</b>解析成它需要的宿主对象，语义只在桥内成立。
    /// </para>
    ///
    /// <para>
    /// <b>为什么要显式传而不用全局"活动窗口"</b>：多窗口应用里
    /// "哪个窗口的文件对话框"是有意义的问题，而"活动窗口"的精度取决于平台事件质量
    /// （本框架对它的注释是"只当参考"）。<b>拿一个"只当参考"的值去决定模态归属，
    /// 在多窗口下猜错就是 bug。</b>所以它必须是显式参数。
    /// </para>
    ///
    /// <para>
    /// <b>各桥怎么用它</b>：作为<b>归属提示</b>而非必需输入 ——
    /// 给不出宿主时应当退回"无宿主的模态呈现"，而<b>不是</b>直接返回 <c>null</c>。
    /// 唯一例外是 Wasm：浏览器里没有"模态对话框依附某窗口"这回事，
    /// 该桥<b>整体忽略</b>本参数（<c>&lt;input type="file"&gt;</c> 是 DOM 元素，
    /// 没有宿主窗口的概念）。
    /// </para>
    /// </param>
    Task<FileDialogResult?> ShowAsync(IVirtualView? owner);
}
