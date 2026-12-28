using System;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 指针事件触发时按下的修饰键。可按位组合（<see cref="System.FlagsAttribute"/>）。
///
/// <para>
/// <b>平台拿不到时为 <see cref="None"/></b>：与 <see cref="ClickEventArgs.IsKeyboardOriginated"/>
/// 同立场 —— 平台分不出就报 <see cref="None"/>，<b>不猜</b>。宁可漏报也不误报，
/// 否则基于修饰键的快捷键分支会在错误的前提下执行。
/// </para>
///
/// <para>
/// <b><see cref="Cmd"/> vs <see cref="Ctrl"/></b>：macOS 上 Cmd 是主修饰键
/// （复制是 Cmd+C），Ctrl 在 macOS 上是次要键；其它桌面平台上 Ctrl 是主修饰键。
/// 两者<b>不合并</b> —— 让上层自己根据平台决定映射，
/// 框架不替它做"在 macOS 上把 Cmd 翻译成 Ctrl"这种隐式归一化。
/// </para>
///
/// <para>
/// <b>移动端</b>：iOS / Android 无修饰键概念，触摸事件一律报 <see cref="None"/>。
/// </para>
/// </summary>
[Flags]
public enum ModifierKeys
{
    /// <summary>无修饰键，或平台分不出修饰键状态。</summary>
    None = 0,

    /// <summary>Ctrl（macOS 上是次要修饰键，其它桌面平台是主修饰键）。</summary>
    Ctrl = 1,

    /// <summary>Shift。</summary>
    Shift = 2,

    /// <summary>Alt（macOS Option）。</summary>
    Alt = 4,

    /// <summary>Cmd（macOS 主修饰键；其它平台无对应物理键，不会上报）。</summary>
    Cmd = 8,
}
