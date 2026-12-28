namespace MicroSugar.Mxui;

/// <summary>
/// 系统级指针锁定能力（可选）。
///
/// <para>
/// <b>能力</b>：锁定后隐藏光标，鼠标移动转为纯增量（DeltaX/DeltaY），
/// 阻止指针离开窗口边界。典型用途：FPS 视角控制、绘图笔刷追踪、全屏交互。
/// </para>
///
/// <para>
/// <b>平台支持</b>：
/// <list type="bullet">
/// <item><b>macOS</b>：<c>CGAssociateMouseAndMouseCursorPosition(false)</c> +
/// <c>CGDisplayHideCursor</c> + <c>CGWarpMouseCursorPosition</c> 回中</item>
/// <item><b>Windows/WinUI</b>：<c>ClipCursor</c> 限制到窗口矩形 + <c>ShowCursor(FALSE)</c></item>
/// <item><b>Wasm</b>：<c>Element.requestPointerLock()</c> + <c>pointerlockchange</c> 事件</item>
/// <item><b>GTK3/X11</b>：<c>Gdk.Seat.grab</c> + 隐藏光标</item>
/// <item><b>Android</b>：<c>View.requestPointerCapture()</c>（API 26+）</item>
/// <item><b>iOS / GTK4-Wayland</b>：不实现——前者无鼠标光标，后者移除了 grab API</item>
/// </list>
/// </para>
///
/// <para>
/// <b>与 <see cref="PointerCaptureService"/> 的关系</b>：互补不重叠——
/// <see cref="PointerCaptureService"/> 是<b>应用级路由捕获</b>（"移动事件路由给我"），
/// <see cref="IPointerLocker"/> 是<b>物理设备级锁定</b>（"光标不能离开 + 隐藏 + 纯增量"）。
/// 一个视图可同时被 Capture（路由）和 Lock（物理锁定），如绘图应用：
/// Lock 保证光标不离开画布，Capture 保证移动事件路由给画布。
/// </para>
///
/// <para>
/// <b>与 <see cref="ICursorSetter"/> 同模式</b>：能力接口，桥按需实现。
/// 应用层用 <c>if (handler is IPointerLocker locker)</c> 查询能力，
/// 不支持的平台静默跳过，应用自行降级。
/// </para>
/// </summary>
public interface IPointerLocker
{
    /// <summary>
    /// 锁定指针：隐藏光标，鼠标移动转为纯增量，阻止指针离开窗口。
    /// 重复调用应当是无操作（幂等）。
    /// </summary>
    void LockPointer();

    /// <summary>
    /// 释放指针锁定。光标恢复显示，鼠标恢复自由移动。
    /// 未锁定时调用应当是无操作。
    /// </summary>
    void UnlockPointer();

    /// <summary>指针是否处于锁定状态。</summary>
    bool IsPointerLocked { get; }

    /// <summary>
    /// 锁定状态变化时触发。用户可能通过系统快捷键（如 Esc）强制退出锁定，
    /// 应用应监听此事件以适配 UI 状态。
    /// </summary>
    event EventHandler? PointerLockChanged;
}
