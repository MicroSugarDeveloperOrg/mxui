namespace MicroSugar.Mxui;

/// <summary>
/// 给窗口材质能力查询用的请求对象。
/// 通过 IViewHandler.Invoke 通道把 WindowBackdropKind 传入 Bridge 侧，
/// Bridge 侧将真实支持度写回 Result，未写入时调用方走兜底逻辑。
/// 与 DisplayDensityRequest 是同一模式：均继承 RetrievePlatformValueRequest{T}。
/// </summary>
public sealed class BackdropSupportRequest : RetrievePlatformValueRequest<bool>
{
    public WindowBackdropKind Kind { get; }

    public BackdropSupportRequest(WindowBackdropKind kind)
    {
        Kind = kind;
    }
}