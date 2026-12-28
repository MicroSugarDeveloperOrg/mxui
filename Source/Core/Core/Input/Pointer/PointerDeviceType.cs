namespace MicroSugar.Mxui.Input;

/// <summary>
/// 指针的设备类型。
///
/// <para>
/// <b>为什么不放 <see cref="Unknown"/> 进默认值</b>：与 <see cref="MouseButton"/> 同立场 ——
/// 平台分不出设备类型时一律报 <see cref="Unknown"/>，由上层自己决定要不要降级处理。
/// 不替平台猜"那大概是鼠标吧"。
/// </para>
///
/// <para>
/// <b>触摸归一到 <see cref="Touch"/></b>：iOS 的 <c>UITouch</c>、Android 的 <c>MotionEvent</c>
/// 都能填 <see cref="PointerEventArgs"/> 的 X/Y/PointerId，与鼠标走同一事件通道
/// （<see cref="PointerDeviceType"/> 字段区分），不另起 <c>TouchEventArgs</c>。
/// 这是"Pointer 抽象"在跨设备上的价值。
/// </para>
///
/// <para>
/// <b>笔与橡皮擦分列</b>：带压感笔（<see cref="Pen"/>）与橡皮擦（<see cref="Eraser"/>）
/// 在 Wacom / Apple Pencil / Surface Pen 上是两条不同的设备路径，
/// 平台原生 API 都把它们分开上报（macOS <c>NSEvent.subtype</c>、WinUI <c>PointerDeviceType</c>）。
/// </para>
/// </summary>
public enum PointerDeviceType
{
    /// <summary>平台分不出设备类型。上层应自行决定降级策略，框架不替它猜。</summary>
    Unknown,

    /// <summary>鼠标。</summary>
    Mouse,

    /// <summary>触摸。iOS UITouch / Android MotionEvent 走此通道。</summary>
    Touch,

    /// <summary>带压感笔（Apple Pencil / Surface Pen / Wacom）。</summary>
    Pen,

    /// <summary>橡皮擦（笔的翻转态，多数平台单独上报）。</summary>
    Eraser,
}
