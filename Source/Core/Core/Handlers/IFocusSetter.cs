namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的"可聚焦"能力接口：<see cref="IView.Focusable"/> 变化时由框架转交。
///
/// <para>
/// <b>与 IBackgroundSetter / ICursorSetter 同一姿态</b>：桥接层 handler 声明了本接口，
/// <see cref="ViewHandler.ViewMapper"/> 的 <c>MapFocusable</c> 才把值送下来；
/// 没声明就<b>静默跳过</b>（可降级能力，不抛不警告）。典型需要声明的桥：
/// 宿主控件原生没有"可聚焦"概念、或默认不可聚焦的容器（GTK 的容器 widget、
/// WinForms 的 Panel 默认 <c>Selectable=false</c>）—— 声明了才能让
/// Core 的 <see cref="IView.Focus()"/> / Tab 遍历真正落到原生焦点上。
/// </para>
///
/// <para>
/// <b>注意本接口只覆盖"可聚焦"这一半</b>：把原生焦点真的挪过去是另一个动作 ——
/// <see cref="IView.Focus"/>，走 <c>handler.Invoke(nameof(IView.Focus))</c> 动作通道
/// （与 <c>IWindow.Activate</c> 同款），在桥的视图 handler mapper 里注册
/// <c>nameof(IView.Focus)</c> 键实现。方向反过来（原生焦点变化 → Core）不走本接口：
/// 桥直接调 <see cref="IView.OnGotFocus"/>（只报"谁获得了焦点"，丢失由 Core 收敛，
/// 见该方法注释）。
/// </para>
/// </summary>
public interface IFocusSetter
{
    /// <summary>
    /// 把 <see cref="IView.Focusable"/> 的值落到平台。
    /// 对"原生控件自己就带可聚焦位"的桥，这就是设置那一位；
    /// 对没有该位的宿主（如 GTK 容器），实现为 <c>gtk_widget_set_can_focus(true/false)</c>
    /// 一类等价物。
    /// </summary>
    void SetFocusable(bool focusable);
}

