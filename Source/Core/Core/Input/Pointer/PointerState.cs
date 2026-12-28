using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 指针状态快照——统一捕获鼠标/触摸/笔/手势的当前状态。
/// </summary>
public sealed record PointerState
{
    /// <summary>当前位置 X。<see cref="Source"/> 为 <see cref="PointerSource.Poll"/> 时是屏幕坐标，为 <see cref="PointerSource.Event"/> 时是视图本地坐标。</summary>
    public double? X { get; init; }

    /// <summary>当前位置 Y。<see cref="Source"/> 为 <see cref="PointerSource.Poll"/> 时是屏幕坐标，为 <see cref="PointerSource.Event"/> 时是视图本地坐标。</summary>
    public double? Y { get; init; }

    /// <summary>当前按钮状态（鼠标按钮或触摸接触）。</summary>
    public MouseButton Buttons { get; init; }

    /// <summary>当前修饰键状态。</summary>
    public ModifierKeys Modifiers { get; init; }

    /// <summary>设备类型——区分鼠标/触摸/笔/触控板。</summary>
    public PointerDeviceType? DeviceType { get; init; }

    /// <summary>多指针 ID——触摸场景区分哪根手指。</summary>
    public int? PointerId { get; init; }

    /// <summary>
    /// 这份快照来自哪条通道——决定 <see cref="X"/> / <see cref="Y"/> 的坐标空间。
    ///
    /// <para>
    /// 默认 <see cref="PointerSource.Event"/>：绝大多数快照是"平台派发指针事件时顺手转发"的产物，
    /// 由事件通道的坐标系（视图本地）解释才安全。全局监控通道的快照由
    /// <see cref="PointerStateService"/> 在入口处盖戳，桥接层不必自己填。
    /// </para>
    ///
    /// <para>
    /// <b>别把它当"新鲜度"用</b>：<see cref="PointerSource.Poll"/> 只是"来自全局通道"，
    /// 那份缓存同样可能是几秒前的（指针移出窗口后不再更新）。
    /// <see cref="PointerStateService.Current"/> 已经按时间戳替消费方挑了更新的一份。
    /// </para>
    /// </summary>
    public PointerSource Source { get; init; }

    /// <summary>活跃手势状态。null 表示无手势进行中。</summary>
    public GestureState? Gesture { get; init; }
}
