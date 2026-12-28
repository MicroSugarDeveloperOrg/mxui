namespace MicroSugar.Mxui;

/// <summary>
/// 给自定义标题栏能力查询用的请求对象。
/// 通过 IViewHandler.Invoke 通道询问 Bridge 侧真实支持度，
/// Bridge 侧将结果写回 Result。与 <see cref="BackdropSupportRequest"/> 是同一模式，
/// 区别仅在于本查询不带参数 —— 能力是"有或没有"，没有档位。
/// </summary>
public sealed class TitleBarSupportRequest : RetrievePlatformValueRequest<bool>
{
}
