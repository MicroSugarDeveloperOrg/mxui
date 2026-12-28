using System;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 跨进程窗口嵌挂的全平台统一前端（<see cref="IForeignWindowHost"/> 的 Controls 落点）：
/// 把<b>别的进程</b>的顶层窗口嵌进本视图显示。类型全平台可用；
/// <b>平台给不给这个能力</b>由 <see cref="IsSupported"/> 如实回答（Windows 现已实现；
/// X11 走 XEmbed 待落地；Wayland / Apple / 移动 / Wasm 物理上不可行）。
///
/// <para>
/// 用法（属性通道，绑定友好）：
/// <code>
/// var host = new ForeignWindowHost();
/// host.GuestWindowHandle = notepadMainWindow;      // Zero = 解挂
/// </code>
/// 命令式重试用 <see cref="TryAttach"/> —— 依赖属性的相等短路会把"重设同一个句柄"吃掉，
/// 那是重试场景（如第一次设置时 guest 窗口尚未创建完）必须走命令式入口的原因。
/// </para>
///
/// <para>
/// <b>命名说明</b>：与 <c>System.Windows.Forms.NativeWindow</c> 无关，也刻意不用
/// NativeWindow 词根（与 ① <c>NativeViewHost</c> 撞、与 WinForms 撞）——
/// </para>
/// </summary>
public sealed class ForeignWindowHost : View, IForeignWindowHost
{
    /// <inheritdoc cref="IForeignWindowHost.GuestWindowHandle" />
    public static readonly BindableProperty<ForeignWindowHost, IntPtr> GuestWindowHandleProperty =
        BindableProperty<ForeignWindowHost, IntPtr>.Create(
            nameof(GuestWindowHandle),
            defaultValue: IntPtr.Zero);

    /// <inheritdoc cref="IForeignWindowHost.GuestWindowHandle" />
    public IntPtr GuestWindowHandle
    {
        get => GetValue(GuestWindowHandleProperty);
        set => SetValue(GuestWindowHandleProperty, value);
    }

    /// <inheritdoc cref="IForeignWindowHost.Chrome" />
    public static readonly BindableProperty<ForeignWindowHost, HostedWindowChrome> ChromeProperty =
        BindableProperty<ForeignWindowHost, HostedWindowChrome>.Create(
            nameof(Chrome),
            defaultValue: HostedWindowChrome.Borderless);

    /// <inheritdoc cref="IForeignWindowHost.Chrome" />
    public HostedWindowChrome Chrome
    {
        get => GetValue(ChromeProperty);
        set => SetValue(ChromeProperty, value);
    }

    /// <inheritdoc cref="IForeignWindowHost.IsSupported" />
    public bool IsSupported => Handler is IForeignWindowHostPresenter;

    /// <inheritdoc cref="IForeignWindowHost.Session" />
    public HostedWindowSession? Session => (Handler as IForeignWindowHostPresenter)?.Session;

    /// <inheritdoc cref="IForeignWindowHost.TryAttach" />
    public bool TryAttach(IntPtr guestWindowHandle)
    {
        if (!IsSupported) return false;   // R-1：不支持是中性事实，不是异常

        if (GuestWindowHandle == guestWindowHandle)
            (Handler as IForeignWindowHostPresenter)?.RetryAttach();   // 绕过依赖属性的相等短路
        else
            GuestWindowHandle = guestWindowHandle;

        return Session?.State == HostedWindowState.Attached;
    }

    /// <inheritdoc cref="IForeignWindowHost.SessionStateChanged" />
    public event EventHandler<HostedWindowStateChangedEventArgs>? SessionStateChanged;

    /// <inheritdoc cref="IForeignWindowHost.HostLost" />
    public event EventHandler<HostLostEventArgs>? HostLost;

    /// <inheritdoc cref="IForeignWindowHost.OnSessionStateChanged" />
    public void OnSessionStateChanged(HostedWindowStateChangedEventArgs e)
        => SessionStateChanged?.Invoke(this, e);

    /// <inheritdoc cref="IForeignWindowHost.OnHostLost" />
    public void OnHostLost(HostLostEventArgs e)
        => HostLost?.Invoke(this, e);

    protected override void OnDispose(bool disposing)
    {
        // 解挂在实现桥的 DisconnectHandler 里做（MxObject.Dispose 的固定路径必然经过它），
        // 这里没有第二件事要做 —— R-3 的收口点在 handler，因为 attach 的全部现场都在那边。
    }
}
