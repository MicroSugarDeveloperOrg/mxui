namespace MicroSugar.Mxui;

/// <summary>
/// 手势状态快照（PointerState 的子状态）。
/// </summary>
public sealed record GestureState
{
    public GestureType Type { get; init; }
    public GesturePhase Phase { get; init; }
    public double? Scale { get; init; }
    public double? Rotation { get; init; }
    public double? DeltaX { get; init; }
    public double? DeltaY { get; init; }
}
