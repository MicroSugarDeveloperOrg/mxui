using System;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 一次手势上报所携带的信息。
///
/// <para>
/// 与 <see cref="PointerEventArgs"/> 同立场：<b>上报通道只负责转述，不负责补全</b>。
/// 平台给得出多少就报多少，能力不足的字段为 <c>null</c>。
/// </para>
///
/// <para>
/// <b>字段取舍</b>：
/// <list type="bullet">
/// <item>Scale 仅 Pinch 填，其余手势为 null。</item>
/// <item>Rotation 仅 Rotate 填，其余手势为 null。</item>
/// <item>DeltaX / DeltaY 仅 Pan 填，其余手势为 null。</item>
/// <item>X / Y 手势的参考位置（平台能给就填）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本类型是可增长的</b>：将来平台补齐更多手势信息（如速度、中间状态），
/// 就往这里加属性 —— 同 <see cref="PointerEventArgs"/> 的演进策略。
/// </para>
/// </summary>
public sealed class GestureEventArgs : EventArgs
{
    /// <summary>
    /// 缩放因子（&gt;1 放大，&lt;1 缩小，1.0 无变化）。仅 Pinch 填。
    /// </summary>
    public double? Scale { get; init; }

    /// <summary>
    /// 旋转角度（度）。仅 Rotate 填。
    /// </summary>
    public double? Rotation { get; init; }

    /// <summary>
    /// 平移增量 X（DIP）。仅 Pan 填。
    /// </summary>
    public double? DeltaX { get; init; }

    /// <summary>
    /// 平移增量 Y（DIP）。仅 Pan 填。
    /// </summary>
    public double? DeltaY { get; init; }

    /// <summary>
    /// 手势参考位置 X（DIP，视图本地坐标）。平台能给就填。
    /// </summary>
    public double? X { get; init; }

    /// <summary>
    /// 手势参考位置 Y（DIP）。语义见 <see cref="X"/>。
    /// </summary>
    public double? Y { get; init; }

    /// <summary>
    /// 触发时刻的时间戳（毫秒），平台相关起点。只可用于比较。拿不到为 null。
    /// </summary>
    public double? Timestamp { get; init; }

    /// <summary>
    /// 平台原始事件数据（逃生舱，同 <see cref="PointerEventArgs.NativeEvent"/>）。可能为 null。
    /// </summary>
    public object? NativeEvent { get; init; }
}
