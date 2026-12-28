namespace MicroSugar.Mxui;

/// <summary>
/// 给浮层能力查询（<see cref="IPopup.IsPopupSupported"/>）用的请求对象。
///
/// <para>
/// 与 <see cref="TitleBarSupportRequest"/> 是同一模式：经
/// <c>Handler.Invoke</c> 通道问 Bridge 侧的真实支持度，Bridge 把结果写回
/// <see cref="RetrievePlatformValueRequest{T}.Result"/>；命令<b>没有注册</b>时
/// <c>Invoke</c> 返回 <c>false</c>，调用方据此判为"不支持" ——
/// 这正是本框架"缺键不映射"的落地方式，不抛异常。
/// </para>
///
/// <para>
/// 为什么需要它：八个平台里浮层原语的可用性差异很大 ——
/// 绝大多数有原生 popover，但承载能力与观感各不相同（详见
/// <see cref="IPopup"/> 的类型注释）。让应用能先问一句，
/// 比"设了没反应"要好排查得多。
/// </para>
/// </summary>
public sealed class PopupSupportRequest : RetrievePlatformValueRequest<bool>
{
}
