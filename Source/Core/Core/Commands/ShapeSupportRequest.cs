namespace MicroSugar.Mxui;

/// <summary>
/// 给窗口形状能力查询用的请求对象。
/// 通过 IViewHandler.Invoke 通道把 WindowShapeKind 传入 Bridge 侧，
/// Bridge 侧将真实支持度写回 Result，未写入时调用方走兜底逻辑。
/// 与 BackdropSupportRequest / DisplayDensityRequest 是同一模式：
/// 均继承 RetrievePlatformValueRequest{T}。
/// </summary>
public sealed class ShapeSupportRequest : RetrievePlatformValueRequest<bool>
{
    public WindowShapeKind Kind { get; }

    public ShapeSupportRequest(WindowShapeKind kind)
    {
        Kind = kind;
    }
}
