using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// macOS 桥的系统主题服务：把 <c>NSApplication.EffectiveAppearance</c> 与
/// <c>NSAppearance.NameDarkAqua</c> 的匹配结果接给 Core 的 <see cref="SystemTheme"/> 值对象。
/// </summary>
///
/// <remarks>
/// <para>
/// 由应用启动时注册：<c>.UseSystemTheme&lt;SystemThemeProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.SystemTheme</c> 取用。
/// <b>漏写这一句的后果是 <see cref="ISystemThemeProvider.IsSupported"/> 为 <c>false</c>、
/// <see cref="ISystemThemeProvider.GetCurrentTheme"/> 恒为 <c>null</c></b>。
/// </para>
///
/// <para>
/// <b>为什么用 <c>EffectiveAppearance</c> 而不是 <c>Appearance</c></b>：
/// <c>NSApp.Appearance</c> 是应用自设项（与 GTK 的 <c>gtk-application-prefer-dark-theme</c>
/// 同类陷阱），<b>EffectiveAppearance</b> 才是"最终生效值"（融合了系统设置与应用覆盖）。
/// 与 WinUI 读 <c>ActualTheme</c> 而非 <c>RequestedTheme</c> 是同一条理由。
/// </para>
///
/// <para>
/// <b>语义缺口（如实记录）</b>：应用自己设过 <c>NSApp.Appearance</c> 后，
/// <c>EffectiveAppearance</c> 反映的是"应用自己的选择"而非系统偏好，
/// 与 WinUI 的 ActualTheme 缺口同族。本期不做区分。
/// </para>
/// </remarks>
public sealed class SystemThemeProvider : ISystemThemeProvider
{
    /// <summary>
    /// 本桥确实提供主题能力，恒为 <c>true</c>。
    /// 这个位由 Core 的兜底实现报 <c>false</c>，用来区分"没接上"与"平台还没就绪"
    ///（见 <see cref="ISystemThemeProvider.IsSupported"/>）。
    /// </summary>
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<ThemeChangedEventArgs>? Changed;

    /// <summary>
    /// macOS 系统主题切换的分布式通知名（进程间广播，所有应用都能收到）。
    /// 注意它是<b>字符串常量</b>而非 <c>NSString</c> 常量 —— Apple 没有在 AppKit 里
    /// 暴露强类型符号，文档里只有这个名字。
    /// </summary>
    const string AppleInterfaceThemeChangedNotification = "AppleInterfaceThemeChangedNotification";

    NSObject?[]? _observers;

    /// <summary>
    /// 每次现读 <c>EffectiveAppearance</c>，不缓存
    ///（见 <see cref="ISystemThemeProvider.GetCurrentTheme"/> 的"不缓存"约定）。
    ///
    /// <para>
    /// <b>用 <c>BestMatch</c> 而不是直接比较名字</b>：<c>EffectiveAppearance</c> 的
    /// <c>Name</c> 在某些系统版本/组合外观下可能不是精确的 <c>NSAppearance.NameDarkAqua</c>
    /// （例如带高对比度修饰的外观名），<c>BestMatch</c> 让 AppKit 自己判定"这套外观
    /// 在给定候选里最接近哪一个"，比字符串比较稳健。
    /// </para>
    /// </summary>
    public SystemTheme? GetCurrentTheme()
    {
        try
        {
            var appearance = NSApplication.SharedApplication?.EffectiveAppearance;
            if (appearance is null) return null;

            // NSAppearance.NameDarkAqua / NameAqua 是 NSString 属性，FindBestMatch 接收 string[] —— 显式转换。
            var matched = appearance.FindBestMatch(new[] { (string)NSAppearance.NameDarkAqua, (string)NSAppearance.NameAqua });
            return string.Equals(matched, NSAppearance.NameDarkAqua, StringComparison.Ordinal)
                ? SystemTheme.Dark
                : SystemTheme.Light;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 订阅两条通知：
    /// <list type="bullet">
    /// <item><c>AppleInterfaceThemeChangedNotification</c>（<b>分布式</b>通知中心）——
    /// 系统深浅色切换的主通道。</item>
    /// <item><c>NSApplication.DidBecomeActiveNotification</c>（本地通知中心）——
    /// 兜底：应用非活跃期间主题可能变了，激活时重读一次保证对齐。</item>
    /// </list>
    ///
    /// <para>
    /// <b>为什么主通知走分布式中心</b>：<c>AppleInterfaceThemeChangedNotification</c>
    /// 是系统级广播，由 <c>distributed</c> 通知中心派发；本地
    /// <c>NSNotificationCenter</c> 收不到。兜底的 <c>DidBecomeActive</c> 是应用内事件，
    /// 走本地中心 —— 两条订阅在不同的中心上，<see cref="StopWatching"/> 也要分别移除。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_observers is not null) return;

        var distributed = NSDistributedNotificationCenter.DefaultCenter;
        var local = NSNotificationCenter.DefaultCenter;
        // 通知名常量是 string，但 AddObserver(Action) 重载要求 NSString；
        // 显式转换避免 CS1503。NSApplication.DidBecomeActiveNotification 本身已是 NSString。
        _observers = new[]
        {
            distributed.AddObserver((NSString)AppleInterfaceThemeChangedNotification, OnAnyChange),
            local.AddObserver(NSApplication.DidBecomeActiveNotification, OnAnyChange),
        };
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var observers = _observers;
        _observers = null;
        if (observers is null) return;

        // 观察者 [0] 来自分布式中心，[1] 来自本地中心 —— 必须用对应的中心移除。
        if (observers[0] is { } o0)
            NSDistributedNotificationCenter.DefaultCenter.RemoveObserver(o0);
        if (observers[1] is { } o1)
            NSNotificationCenter.DefaultCenter.RemoveObserver(o1);
    }

    /// <summary>
    /// 两条通知都走同一个回调：回头现读 <see cref="GetCurrentTheme"/>，
    /// 读不出时不发（事件参数必须携带新值，编不出来宁可不发）。
    /// </summary>
    void OnAnyChange(NSNotification notification)
    {
        if (GetCurrentTheme() is not { } theme) return;
        Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }
}
