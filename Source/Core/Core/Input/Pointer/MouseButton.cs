namespace MicroSugar.Mxui.Input;

/// <summary>
/// 触发本次上报的鼠标按键。
///
/// <para>
/// <b><see cref="None"/> 的语义</b>：本次上报与按键<b>无关</b> ——
/// 典型场景是 <see cref="PointerPhase.Moved"/> / <see cref="PointerPhase.Entered"/> /
/// <see cref="PointerPhase.Exited"/> / <see cref="PointerPhase.WheelChanged"/>。
/// 平台在移动事件里给出的"按键状态"是"哪些键按下了"，不是"本次事件由哪个键触发"，
/// 把那个状态塞到这里会撒谎，所以本字段在这些阶段上为 <see cref="None"/>。
/// </para>
///
/// <para>
/// <b>触摸与笔的按键映射</b>：触摸事件（<see cref="PointerDeviceType.Touch"/>）的
/// Pressed/Moved/Released 一律填 <see cref="Left"/>（"主指/笔尖"在语义上等价于鼠标左键）；
/// 笔的翻转态（<see cref="PointerDeviceType.Eraser"/>）填 <see cref="Right"/>。
/// 这是 W3C Pointer Events 与 WinUI PointerPoint.Properties.IsLeftButton 的同一立场。
/// </para>
///
/// <para>
/// <b>X1 / X2</b>：扩展键，对应 Win32 的 XBUTTON1/XBUTTON2、
/// macOS NSEvent.buttonNumber 3/4、GTK Gdk.BUTTON_PRESS 8/9。
/// 八平台中桌面四平台支持，移动端无此概念。
/// </para>
/// </summary>
public enum MouseButton
{
    /// <summary>本次上报与按键无关（Moved/Entered/Exited/WheelChanged 等）。</summary>
    None,

    /// <summary>左键。触摸/笔尖在语义上等价此键。</summary>
    Left,

    /// <summary>右键。笔翻转态（橡皮擦）等价此键。</summary>
    Right,

    /// <summary>中键（滚轮按下）。</summary>
    Middle,

    /// <summary>扩展键 1（XBUTTON1 / buttonNumber 3）。</summary>
    X1,

    /// <summary>扩展键 2（XBUTTON2 / buttonNumber 4）。</summary>
    X2,
}
