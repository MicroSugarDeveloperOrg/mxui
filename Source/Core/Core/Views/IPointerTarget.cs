using System;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 「我要收指针事件」的意图声明。
///
/// <para>
/// <b>为什么是独立的能力接口（不继承 <see cref="IView"/> / <see cref="IVirtualView"/>，也不把六个事件塞进 <see cref="IView"/>）</b>：
/// 与 <see cref="IButton"/> / <see cref="IBorder"/> / <see cref="ICanvas"/> 同立场 ——
/// <see cref="IView"/> 的所有实现者（Window/Panel/Button/ScrollViewer/Grid/StackPanel/
/// Canvas/Border/Popup）里，<b>不是每一个都需要收指针事件</b>。窗口级元素大多不挂订阅，
/// 把六个空事件 + 六个空 OnXxx 加到 <see cref="IView"/> 上会让每个实现者都背上噪音
/// （与 Background / ClipToBounds 不同，背景人人有，指针事件不是人人有）。
/// 本接口是<b>纯能力标记</b>，不继承任何视图接口：实现方自行决定如何获得
/// <see cref="IView"/> / <see cref="IVirtualView"/> 的能力（例如通过
/// <see cref="PointerView"/> 抽象基类一并获得），本接口只声明"我要收指针事件"。
/// </para>
///
/// <para>
/// <b>桥接路由</b>：各平台的 <c>ViewHandlerProvider</c> 在分发时用
/// <c>view is IPointerTarget</c> 判定，是则路由到带指针能力的 Handler 子类
/// （与 <c>IScrollViewer vs IPanel</c> 同模式）。没有 IPointerTarget 的视图
/// 平台不订阅原生指针事件，避免无谓的事件通道。
/// </para>
///
/// <para>
/// <b>上报模式</b>：与 <see cref="IButton.Click"/> / <see cref="IButton.OnClick"/>
/// 完全同形 —— <c>event</c> + <c>OnXxx(Args?)</c> 虚方法成对出现，平台桥对
/// <see cref="IVirtualView"/> 调 <c>OnPointerXxx</c>，由实现方（Panel / Button / Canvas
/// 或测试桩）自己决定"触发事件"的后续。<b>上报通道只负责转述，不负责补全</b>
/// （见 <see cref="PointerEventArgs"/>）。
/// </para>
///
/// <para>
/// <b>六个阶段的语义边界</b>：见 <see cref="PointerPhase"/> 的类型注释。
/// 平台不支持的阶段就<b>永不</b>上报 —— iOS 桥不报 <see cref="PointerEntered"/> /
/// <see cref="PointerExited"/>（无 hover 能力），与 <see cref="ClickEventArgs"/>
/// "iOS 不报坐标"是同一种诚实降级。<b>事件存在 ≠ 一定触发</b>。
/// </para>
///
/// <para>
/// <b>与 <see cref="IButton.Click"/> 的关系</b>：两条<b>并行</b>通道，互不取代。
/// <see cref="IButton.OnClick"/> 仍由平台原生"语义点击"事件触发
/// （iOS TouchUpInside / macOS Activated / WinForms Click）—— 平台已替你合成完毕。
/// 需要原始按下时序的视图实现 <see cref="IPointerTarget"/>，按钮仍走 <see cref="IButton.OnClick"/>。
/// Core 不在 Pointer Pressed/Released 上合成 Click —— 那需要"时间窗 + 位置抖动判定"= 输入系统，
/// 违反"转述不补全"（见 <see cref="ClickEventArgs"/> 注释里的承诺）。
/// </para>
/// </summary>
public interface IPointerTarget
{
    /// <summary>
    /// 指针按下。订阅方通常是用户代码。事件参数见 <see cref="PointerEventArgs"/>。
    /// </summary>
    public event EventHandler<PointerEventArgs>? PointerPressed;

    /// <summary>指针移动（含按住拖动期间）。</summary>
    public event EventHandler<PointerEventArgs>? PointerMoved;

    /// <summary>指针抬起。</summary>
    public event EventHandler<PointerEventArgs>? PointerReleased;

    /// <summary>
    /// 指针进入视图边界。hover 能力 —— 平台不支持就不触发
    /// （iOS 桥永不触发，见接口注释）。
    /// </summary>
    public event EventHandler<PointerEventArgs>? PointerEntered;

    /// <summary>
    /// 指针离开视图边界。hover 能力 —— 平台不支持就不触发。
    /// </summary>
    public event EventHandler<PointerEventArgs>? PointerExited;

    /// <summary>
    /// 滚轮滚动。移动端无此信号。
    /// </summary>
    public event EventHandler<PointerEventArgs>? PointerWheelChanged;

    /// <summary>
    /// 平台桥在原生按下事件里调用：把"指针按下"上报给虚拟视图。
    ///
    /// <para>
    /// <b>参数可空</b>：与 <see cref="IButton.OnClick"/> 同形 ——
    /// 早先的无参调用点（第三方桥 / 程序化触发）会写出 <c>OnPointerPressed()</c> 这种形式，
    /// 实现方必须对 <c>null</c> 容错（用 <see cref="EventArgs.Empty"/> 风格的默认构造）。
    /// 契约与仓库其余部分一致：<b>绝不抛、能降级就降级</b>。
    /// </para>
    /// </summary>
    public void OnPointerPressed(PointerEventArgs? e = null);

    /// <summary>平台桥在原生移动事件里调用。语义见 <see cref="OnPointerPressed"/>。</summary>
    public void OnPointerMoved(PointerEventArgs? e = null);

    /// <summary>平台桥在原生抬起事件里调用。语义见 <see cref="OnPointerPressed"/>。</summary>
    public void OnPointerReleased(PointerEventArgs? e = null);

    /// <summary>
    /// 平台桥在原生 enter 事件里调用。无 hover 能力的平台（iOS）永不调用，
    /// 与 <see cref="ClickEventArgs"/> "iOS 不报坐标"同立场。
    /// </summary>
    public void OnPointerEntered(PointerEventArgs? e = null);

    /// <summary>平台桥在原生 leave 事件里调用。无 hover 能力的平台永不调用。</summary>
    public void OnPointerExited(PointerEventArgs? e = null);

    /// <summary>平台桥在原生滚轮事件里调用。移动端无此信号。</summary>
    public void OnPointerWheelChanged(PointerEventArgs? e = null);

    /// <summary>
    /// 平台桥在原生取消事件里调用（iOS touchesCancelled、Android CANCEL 等）。
    /// 桌面端通常无此信号。
    /// </summary>
    public void OnPointerCancelled(PointerEventArgs? e = null);
}
