namespace MicroSugar.Mxui.Rendering;

public sealed class RenderFrame
{
    public long Number { get; }
    public TimeSpan Timestamp { get; }
    public TimeSpan Delta { get; }
    public RenderSurfaceFrameEventArgs? DisplayTiming { get; }
    /// <summary>
    /// 本帧要重绘的场景空间脏区（null = 全帧重绘）。由 <see cref="RenderSurfaceController"/>
    /// 从损伤跟踪的并集捕获而来，供支持部分重绘的后端裁剪与场景剔除使用 ——
    /// 不消费它的后端行为不变。注意只在"损伤已知"的帧上有值：
    /// 全失效（初次挂载、尺寸变化、显式 Retry）与 Continuous 模式为 null。
    /// </summary>
    public Rect? Damage { get; }
    /// <summary>Exact acquired paint rectangles when the native host supplies them.</summary>
    public IReadOnlyList<Rect>? DamageRegions { get; internal init; }
    internal bool AllowsSkippingPaint { get; init; }
    public RenderFrame(long number, TimeSpan timestamp, TimeSpan delta, Rect? damage = null)
        : this(number, timestamp, delta, damage, null) { }
    public RenderFrame(long number, TimeSpan timestamp, TimeSpan delta, Rect? damage, RenderSurfaceFrameEventArgs? displayTiming)
    { Number = number; Timestamp = timestamp; Delta = delta; Damage = damage; DisplayTiming = displayTiming; }
}
