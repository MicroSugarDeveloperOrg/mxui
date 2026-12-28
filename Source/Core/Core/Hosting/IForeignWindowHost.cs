using System;

namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 跨进程窗口嵌挂的虚拟视图契约。
/// 把<b>别的进程</b>的顶层窗口以"子窗口"形态嵌进本视图 —— Windows（SetParent）与
/// X11（XEmbed）两档落点，其余平台物理上不可行。
///
/// <para>
/// <b>与 <c>IFileDialog</c> 的分档不同</b>：本契约继承 <see cref="IView"/> ——
/// 嵌挂区是视图树里<b>真实占位、参与布局</b>的一块几何，Width/Height/Margin 全都有意义
/// （布局槽驱动 guest 摆位）。这正是它与"虚拟对象"档的本质区别。
/// </para>
///
/// <para>
/// <b>本接口只放"桥需要读的"</b>（与 IFileDialog 的分法一致）：
/// <see cref="GuestWindowHandle"/> / <see cref="Chrome"/> 会被映射到原生窗口操作上；
/// <b>嵌挂动作本身不进本接口</b> —— 它是"实现侧会失败的物理操作"，按能力划线走
/// <see cref="IForeignWindowHostPresenter"/>，支持与否经 <see cref="IsSupported"/> 查询。
/// 桥 → 视图的通知走 <see cref="OnSessionStateChanged"/> / <see cref="OnHostLost"/>
/// （与 <c>IButton.OnClick</c> 同一上报模式）。
/// </para>
///
/// <para>
/// ⚠️ <b>airspace 三禁止（平台物理边界）</b>：嵌挂区是真实原生窗口 ——
/// 自绘内容画不到它上面；不能对它 clip / 变换；它在 ScrollViewer 里滚出视口时<b>不会</b>
/// 被裁掉。要参与布局合成请用 capture 通道（<c>CaptureWindowHost</c>，尚未实现）。
/// </para>
/// </summary>
public interface IForeignWindowHost : IView, IVirtualView
{
    /// <summary>
    /// 要嵌挂的<b>顶层</b>窗口句柄。默认 <see cref="IntPtr.Zero"/>（未嵌挂）。
    ///
    /// <para>
    /// 契约：attach 之后置回 Zero 表示解挂（尽力还原，R-4）；换成另一个非零句柄表示
    /// 先解旧的再挂新的。校验失败不抛（R-1），经 <see cref="HostLost"/> 与
    /// <see cref="SessionStateChanged"/> 上报 —— 失败档位见 <see cref="HostLostReason"/>。
    /// </para>
    /// </summary>
    IntPtr GuestWindowHandle { get; set; }

    /// <summary>嵌挂时对 guest 外框（非客户区）的处理。默认 <see cref="HostedWindowChrome.Borderless"/>。</summary>
    HostedWindowChrome Chrome { get; set; }

    /// <summary>
    /// 本平台能否真的嵌挂（即 Handler 是否实现了 <see cref="IForeignWindowHostPresenter"/>）。
    ///
    /// <para>
    /// <b>为什么这个位必须存在</b>（与 <c>OpenFileDialog.IsSupported</c> 同一判断）：
    /// 嵌挂是"平台物理给不给"的能力 —— Wayland / Apple / 移动 / Wasm 永远给不出。
    /// 一个恒 false 的能力位没有害处，而让"这里不支持"成为有据可查的结论，
    /// 不是一个构造时的异常黑洞。
    /// </para>
    /// </summary>
    bool IsSupported { get; }

    /// <summary>
    /// 当前会话；<c>null</c> = 尚未嵌挂（或已解挂收走）。会话与宿主视图同生死（R-3）。
    /// 进入 <see cref="HostedWindowState.Lost"/> 的会话仍可读到（查
    /// <see cref="HostedWindowSession.GuestProcessId"/> 等），但不可复用。
    /// </summary>
    HostedWindowSession? Session { get; }

    /// <summary>
    /// 命令式嵌挂入口，与写 <see cref="GuestWindowHandle"/> 同义，但<b>绕过依赖属性的相等短路</b>
    /// —— 重试同一个句柄必须走这条（改属性收不到通知）。返回是否已进入
    /// <see cref="HostedWindowState.Attached"/>；失败经状态机上报，绝不抛（R-1）。
    /// 平台不支持（<see cref="IsSupported"/> 为 false）时返回 false。
    /// </summary>
    bool TryAttach(IntPtr guestWindowHandle);

    /// <summary>会话状态机每一次迁移（参数携带前后状态）。失联同时在 <see cref="HostLost"/> 里给原因。</summary>
    event EventHandler<HostedWindowStateChangedEventArgs>? SessionStateChanged;

    /// <summary>会话失联。原因与对策见 <see cref="HostLostReason"/> 逐条文档。</summary>
    event EventHandler<HostLostEventArgs>? HostLost;

    /// <summary>桥 → 视图的状态上报通道（与 <c>IButton.OnClick</c> 同一模式；应用不要直接调）。</summary>
    void OnSessionStateChanged(HostedWindowStateChangedEventArgs e);

    /// <summary>桥 → 视图的失联上报通道。约束同上。</summary>
    void OnHostLost(HostLostEventArgs e);
}
