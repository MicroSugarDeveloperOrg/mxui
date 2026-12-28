namespace MicroSugar.Mxui;

/// <summary>
/// 浮层对象发给平台 Handler 的命令。键是字符串、走
/// <c>Handler.Invoke(name)</c> 这条既有通道（与 <see cref="IWindow.Show"/>、
/// <see cref="TrayCommands.RefreshMenu"/> 同一套机制）。
///
/// <para>
/// 只有两条，因为<b>位置不由 Core 算</b>（见 <see cref="PopupPlacement"/> 的说明）：
/// Core 把"锚点是谁、期望哪个方向、偏移多少、要不要箭头"都放进
/// <see cref="IPopup"/> 的属性里，桥接层在收到 <see cref="Open"/> 时自己读。
/// 这样就不必再开一条"取视图屏幕矩形"的桥接通道。
/// </para>
/// </summary>
public static class PopupCommands
{
    /// <summary>
    /// 打开浮层。Handler 收到后应：取 <see cref="IPopup.PlacementTarget"/> 的原生控件
    /// （经 <c>PlacementTarget.Handler.PlatformView</c>）作为锚点，按
    /// <see cref="IPopup.Placement"/> 与偏移摆放，把 <see cref="IPopup.Child"/>
    /// 的原生宿主挂进去，并在真正显示后回调 <see cref="IPopup.OnOpened"/>。
    /// </summary>
    public const string Open = "Open";

    /// <summary>
    /// 关闭浮层。Handler 收到后应关闭原生浮层，并回调 <see cref="IPopup.OnClosed"/>。
    /// 平台<b>主动</b>关闭（轻量关闭 / Esc / 宿主失焦）时不必等这条命令 ——
    /// 直接回调 <see cref="IPopup.OnClosed"/> 即可，由浮层自己把状态同步回 <c>false</c>。
    /// </summary>
    public const string Close = "Close";
}
