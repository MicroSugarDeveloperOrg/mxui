using System;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 一次指针上报所携带的信息。
///
/// <para>
/// <b>本类型刻意遵循"上报通道只负责转述，不负责补全"</b>（与 ClickEventArgs
/// 同立场）：平台给得出多少信息就报多少，Core 不会为了凑齐参数去搭一层输入系统。
/// 各字段在能力不足时一律为 <c>null</c> 或 ModifierKeys.None，
/// <b>不用 0 或默认值冒充</b> —— 0 是一个合法的相对坐标，用它冒充"不知道"会让
/// 调用方无法区分。
/// </para>
///
/// <para>
/// <b>字段取舍</b>：
/// <list type="bullet">
/// <item>X / Y 可空而非 (0,0) —— iOS 触摸给坐标，
/// 但 macOS PointerPhase.Entered 在某些 NSTrackingArea 配置下拿不到坐标就报 null
/// （同 ClickEventArgs "撒谎 vs 像坏的"立场）。</item>
/// <item>PointerId 仅多指针平台填（多点触摸/多笔），单指针 macOS 鼠标为 null。</item>
/// <item>Modifiers 填不上时为 ModifierKeys.None（这是"无修饰键"的合法值，
/// 与"不知道"语义上无法区分 —— 平台分不出就报 None，不另设 Unknown）。</item>
/// <item>DeltaX / DeltaY 在 PointerPhase.WheelChanged 时
/// 是滚轮增量；在 PointerPhase.Moved 时是位置增量（平台能给就填，给不出为 null）。</item>
/// <item>Pressure 仅笔/触摸平台填，鼠标为 null（鼠标无压感，
/// 用 1.0 冒充会撒谎）。</item>
/// <item>ContactWidth / ContactHeight 仅触摸平台填（手指接触面椭圆的轴长，DIP），
/// 鼠标为 null（鼠标是点，没有接触面）。</item>
/// <item>TiltX / TiltY 仅笔平台填（度，-90 ~ 90），触摸/鼠标为 null。</item>
/// <item>Twist 仅笔平台填（度，0 ~ 359，绕主轴旋转），触摸/鼠标为 null。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本类型是可增长的</b>：将来某平台补齐了更低层的事件（如 Wasm 补上
/// tiltX/tiltY、WinUI 补上 twistRotation），就往这里加属性、由该平台
/// 自行填充，能力不足的平台留默认值 —— 不改 IPointerTarget.OnPointerPressed
/// 等方法的签名，没填的平台也不必动。属性类型从一开始就定成类而不是散参数，
/// 正是为了这一点（同 ClickEventArgs 的演进策略）。
/// </para>
/// </summary>
public sealed class PointerEventArgs : EventArgs
{
    /// <summary>Set when input was consumed. Native adapters must allow unhandled wheel input to bubble.</summary>
    public bool Handled { get; set; }
    // The drawing element that already offered this input to its interactions (once per element).
    internal object? InputPreprocessedBy;

    // Logical bounds alone cannot tell a control whether an ancestor clips the release.
    internal bool IsOutsidePointerTarget { get; set; }
    internal bool IsSecondaryMouseButton => Device == PointerDeviceType.Mouse && Button is not (MouseButton.None or MouseButton.Left);
    internal bool IsPrimaryPress => Button == MouseButton.Left || (Device != PointerDeviceType.Mouse && Button == MouseButton.None);

    /// <summary>Native adapter cancellation hook for transferring a press to a system
    /// interaction such as window movement. Valid only during this input callback.</summary>
    public Action? ReleaseNativeCapture { get; init; }

    /// <summary>
    /// 本次上报所处的阶段。见 PointerPhase 的类型注释。
    /// </summary>
    public PointerPhase Phase { get; }

    /// <summary>
    /// 触发本次上报的设备类型。平台分不出时为 PointerDeviceType.Unknown。
    /// </summary>
    public PointerDeviceType Device { get; }

    /// <summary>
    /// 触发本次上报的鼠标按键。PointerPhase.Moved / PointerPhase.Entered
    /// / PointerPhase.Exited / PointerPhase.WheelChanged 时为
    /// MouseButton.None（不冒充"哪个键按下了"）。
    ///
    /// <para>
    /// 触摸与笔的按键映射见 MouseButton 的类型注释。
    /// </para>
    /// </summary>
    public MouseButton Button { get; init; }

    /// <summary>
    /// 触发时的修饰键状态。平台拿不到时为 ModifierKeys.None（不猜）。
    /// </summary>
    public ModifierKeys Modifiers { get; init; }

    /// <summary>
    /// 指针位置 X（相对视图，逻辑像素 DIP）。坐标系是<b>视图本地</b>，
    /// 左上为原点，与 Rect / Size 同系。
    ///
    /// <para>
    /// 可空：平台在某些阶段拿不到坐标（如 macOS 部分配置下的 Entered）就报 null。
    /// </para>
    /// </summary>
    public double? X { get; init; }

    /// <summary>
    /// 指针位置 Y（相对视图，逻辑像素 DIP）。语义见 X。
    /// </summary>
    public double? Y { get; init; }

    /// <summary>
    /// 位置增量 X。在 PointerPhase.Moved 时是位置增量（平台能给就填）；
    /// 在 PointerPhase.WheelChanged 时是滚轮横向增量：每格 120，向左为正（与 WPF 相同）；
    /// <see cref="IsPreciseWheel"/> 为 true 时是要滚动的距离（DIP）。其余阶段为 null。
    /// </summary>
    public double? DeltaX { get; init; }

    /// <summary>
    /// 位置增量 Y。滚轮每格 120，向上为正；其余语义见 DeltaX。
    /// </summary>
    public double? DeltaY { get; init; }

    /// <summary>True for a touchpad or another device that reports distances: <see cref="DeltaX"/> and
    /// <see cref="DeltaY"/> are then device-independent pixels. False for a wheel, where one notch is 120.
    /// A browser does not tell the two apart and reports distances for both.</summary>
    public bool IsPreciseWheel { get; init; }

    /// <summary>
    /// 指针 id（多点触摸/多笔）。单指针平台（如 macOS 鼠标）为 null。
    /// 多指针平台（iOS/Android/WinUI 触摸、笔）填平台原生 id。
    /// </summary>
    public int? PointerId { get; init; }

    /// <summary>
    /// 触发时刻的时间戳（毫秒），相对某个平台相关的起点。
    ///
    /// <para>
    /// <b>只可用于比较，不可用于换算绝对时间</b>（同 ClickEventArgs.Timestamp）。
    /// 拿不到的平台为 null。
    /// </para>
    /// </summary>
    public double? Timestamp { get; init; }

    /// <summary>
    /// 压感（0.0 ~ 1.0）。仅笔/触摸平台填；鼠标无压感为 null（不用 1.0 冒充）。
    /// </summary>
    public double? Pressure { get; init; }

    /// <summary>
    /// 接触面宽度（DIP）。仅触摸平台填（手指接触面椭圆的水平轴长）；
    /// 鼠标为 null（鼠标是点，无接触面）；笔通常为 null。
    /// </summary>
    public double? ContactWidth { get; init; }

    /// <summary>
    /// 接触面高度（DIP）。仅触摸平台填（手指接触面椭圆的垂直轴长）；
    /// 鼠标为 null；笔通常为 null。
    /// </summary>
    public double? ContactHeight { get; init; }

    /// <summary>
    /// X 轴倾斜角（度，-90 ~ 90）。仅笔平台填；
    /// 触摸/鼠标为 null。
    /// </summary>
    public double? TiltX { get; init; }

    /// <summary>
    /// Y 轴倾斜角（度，-90 ~ 90）。仅笔平台填；
    /// 触摸/鼠标为 null。
    /// </summary>
    public double? TiltY { get; init; }

    /// <summary>
    /// 绕主轴的旋转角（度，0 ~ 359）。仅笔平台填；
    /// 触摸/鼠标为 null。
    /// </summary>
    public double? Twist { get; init; }

    /// <summary>
    /// 平台原始事件数据，按平台不同而异（同 ClickEventArgs.NativeEvent）。
    ///
    /// <para>
    /// <b>逃生舱</b>：明确知道自己在哪个平台时，自行向下转型取平台特有信息，
    /// 代价是承担平台耦合。跨平台代码不应读它。可能为 null。
    /// </para>
    /// </summary>
    public object? NativeEvent { get; init; }

    /// <summary>
    /// 构造一次指针上报的数据。phase 与 device
    /// 是必填（无默认值的两个），其余字段全部可选 —— 平台能提供多少就传多少，
    /// 不提供的走默认值（null / MouseButton.None / ModifierKeys.None）。
    /// </summary>
    /// <param name="phase">见 Phase。</param>
    /// <param name="device">见 Device。</param>
    public PointerEventArgs(PointerPhase phase, PointerDeviceType device)
    {
        Phase = phase;
        Device = device;
    }
}
