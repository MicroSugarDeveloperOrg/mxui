namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 的<b>实现侧能力接口</b>（与 <c>IFileDialogPresenter</c>
/// 同一范式）：呈现这件事归桥，"支持不支持"由<b>桥有没有声明本能力</b>决定 ——
/// 应用经 <see cref="IForeignWindowHost.IsSupported"/> 查询，而不是靠构造抛不抛异常来猜。
/// </summary>
public interface IForeignWindowHostPresenter
{
    /// <summary>当前会话；<c>null</c> = 尚未嵌挂（或已解挂收走）。与 <see cref="IForeignWindowHost.Session"/> 同源。</summary>
    HostedWindowSession? Session { get; }

    /// <summary>
    /// 用<b>当前</b> <see cref="IForeignWindowHost.GuestWindowHandle"/> 重跑一次嵌挂判定。
    /// 供 <see cref="IForeignWindowHost.TryAttach"/> 绕过依赖属性的相等短路 ——
    /// 重试同一个句柄（如第一次判定时 guest 窗口尚未建好）必须走这条显式通道。
    /// </summary>
    void RetryAttach();
}
