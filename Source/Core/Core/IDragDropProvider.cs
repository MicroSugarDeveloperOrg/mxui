using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的 OS 级拖放服务（v1 = 接收侧）：把"别的应用往本应用窗口里拖东西"翻译给
/// <see cref="Input.IDropTarget"/> 那套事件。由桥接层实现本接口，应用在
/// <c>ApplicationBuilder</c> 上注册（<c>UseDragDrop&lt;T&gt;()</c>），<c>Build()</c> 时挂到
/// <see cref="IMxuiApplication.DragDrop"/> 上。
///
/// <para>
/// <b>这一位决定桥接层接不接原生拖放</b>：<c>IsSupported</c> 为 <c>true</c> 的桥会在
/// 窗口表面注册原生 drop 目标（WinForms OLE / GTK text target / HTML5 DataTransfer…），
/// 并把原生事件经 <c>DragDrop.RouteSurface*</c> 喂回 Core —— 目标解析与事件派发
/// <b>和应用内拖拽共用同一套控制器</b>，应用侧 <c>EnableDropTarget</c> 的消费代码
/// 对"应用内拖来"还是"别的应用拖来"完全无感。
/// </para>
///
/// <para>
/// <b>不注册的降级</b>：<see cref="IMxuiApplication.DragDrop"/> 永远非 <c>null</c>（Core 兜底），
/// <see cref="IsSupported"/> 为 <c>false</c>、桥不接原生拖放 —— 应用内拖拽（纯 Core 合成）
/// <b>照常工作</b>，两者互不依赖。
/// </para>
///
/// <para>
/// <b>v1 边界</b>：载荷只有文本（<see cref="Input.DragData.Text"/>）——
/// 文件/位图等跨进程格式等抽象轮；发起侧（拖出到别的应用）逐桥排期。
/// </para>
/// </summary>
public interface IDragDropProvider
{
    /// <summary>本桥是否真的接通了 OS 级拖放（接收侧）。与 <see cref="IDragDropProvider"/>
    /// 家族的其它能力位同一语义：让调用方能分清"忘了 UseDragDrop"与"本平台做不到"。</summary>
    bool IsSupported { get; }
}
