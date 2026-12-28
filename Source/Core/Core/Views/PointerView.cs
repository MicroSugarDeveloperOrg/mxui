using System;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// <see cref="View"/> 的子类，<b>声明本视图要收指针事件</b>。
///
/// <para>
/// <b>为什么需要它</b>：<see cref="IPointerTarget"/> 是"意图声明"接口
/// （见该接口注释），不是所有视图都要收指针事件 —— Window / Popup
/// 通常不需要细粒度的按下/移动/抬起。<b>如果把六个事件直接加到 <see cref="View"/></b>，
/// 每个视图实现者都会背上六个空事件 + 六个 OnXxx，且 <c>ViewHandlerProvider</c> 的
/// <c>view is IPointerTarget</c> 路由判定会永远为 true，失去"意图声明"的意义。
/// </para>
///
/// <para>
/// 所以另起一个抽象基类：需要收指针事件的控件继承本类，自动获得六个事件的默认实现；
/// 不需要的（Window / Popup）继续直接继承 <see cref="View"/>。
/// Button / Panel 直接继承本类；  
/// Border / Canvas / Grid / StackPanel /
/// ScrollViewer 通过 Panel 间接获得。
/// </para>
///
/// <para>
/// <b>默认实现是"什么都不做"的转述</b>：每个 OnXxx 方法只把事件转发给订阅方
/// （<c>PointerXxx?.Invoke(this, e ?? new PointerEventArgs(...))</c>），
/// 与 Button.OnClick 同形 —— 不在 Core 层做任何"合成"或"补全"
/// （见 <see cref="IPointerTarget"/> 注释里"与 Click 的关系"那一段）。
/// </para>
///
/// <para>
/// <b>参数可空容错</b>：与 <see cref="IButton.OnClick"/> 同形 —— 早先的无参调用点
/// （第三方桥 / 程序化触发）会写出 <c>OnPointerPressed()</c> 这种形式，
/// 本类对 <c>null</c> 容错，补一个 <see cref="PointerDeviceType.Unknown"/> 的默认事件。
/// 契约与仓库其余部分一致：<b>绝不抛、能降级就降级</b>。
/// </para>
/// </summary>
public abstract class PointerView : View, IPointerTarget
{
    /// <summary>
    /// 指针按下事件。订阅方通常是用户代码。
    /// </summary>
    public event EventHandler<PointerEventArgs>? PointerPressed;

    /// <summary>指针移动事件（含按住拖动期间）。</summary>
    public event EventHandler<PointerEventArgs>? PointerMoved;

    /// <summary>指针抬起事件。</summary>
    public event EventHandler<PointerEventArgs>? PointerReleased;

    /// <summary>
    /// 指针进入视图边界事件。hover 能力 —— 平台不支持就不触发
    /// （iOS 桥永不触发，见 <see cref="IPointerTarget"/> 注释）。
    /// </summary>
    public event EventHandler<PointerEventArgs>? PointerEntered;

    /// <summary>指针离开视图边界事件。hover 能力 —— 平台不支持就不触发。</summary>
    public event EventHandler<PointerEventArgs>? PointerExited;

    /// <summary>滚轮滚动事件。移动端无此信号。</summary>
    public event EventHandler<PointerEventArgs>? PointerWheelChanged;

    /// <summary>
    /// 平台桥在原生按下事件里调用：把"指针按下"上报给虚拟视图。
    /// 参数为 <c>null</c> 时补一个 <see cref="PointerPhase.Pressed"/> +
    /// <see cref="PointerDeviceType.Unknown"/> 的默认事件（见类注释的"参数可空容错"）。
    /// </summary>
    public void OnPointerPressed(PointerEventArgs? e = null)
    {
        PointerPressed?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Unknown));
    }

    /// <summary>平台桥在原生移动事件里调用。语义见 <see cref="OnPointerPressed"/>。</summary>
    public void OnPointerMoved(PointerEventArgs? e = null)
    {
        PointerMoved?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Unknown));
    }

    /// <summary>平台桥在原生抬起事件里调用。语义见 <see cref="OnPointerPressed"/>。</summary>
    public void OnPointerReleased(PointerEventArgs? e = null)
    {
        PointerReleased?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Unknown));
    }

    /// <summary>
    /// 平台桥在原生 enter 事件里调用。无 hover 能力的平台（iOS）永不调用，
    /// 与 <see cref="ClickEventArgs"/> "iOS 不报坐标"同立场。
    /// </summary>
    public void OnPointerEntered(PointerEventArgs? e = null)
    {
        PointerEntered?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.Entered, PointerDeviceType.Unknown));
    }

    /// <summary>平台桥在原生 leave 事件里调用。无 hover 能力的平台永不调用。</summary>
    public void OnPointerExited(PointerEventArgs? e = null)
    {
        PointerExited?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.Exited, PointerDeviceType.Unknown));
    }

    /// <summary>平台桥在原生滚轮事件里调用。移动端无此信号。</summary>
    public void OnPointerWheelChanged(PointerEventArgs? e = null)
    {
        PointerWheelChanged?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Unknown));
    }

    /// <inheritdoc cref="IPointerTarget.OnPointerCancelled"/>
    public event EventHandler<PointerEventArgs>? PointerCancelled;

    public void OnPointerCancelled(PointerEventArgs? e = null)
    {
        PointerCancelled?.Invoke(this, e ?? new PointerEventArgs(PointerPhase.Cancelled, PointerDeviceType.Unknown));
    }
}
