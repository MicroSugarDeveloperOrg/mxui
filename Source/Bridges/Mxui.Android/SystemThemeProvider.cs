using Android.Content.Res;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的系统主题服务：把 <c>Configuration.UiMode</c> 里的夜间模式位接给
/// Core 的 <see cref="SystemTheme"/> 值对象。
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
/// 在 Application 注册配置变化回调，不要求宿主继承框架 Activity 或转发通知。
/// <c>configChanges="uiMode"</c> 仅决定 Activity 是否重建，不是本服务接收变化的前提。
/// 旧宿主的 <see cref="AndroidThemeNotifications.OnConfigurationChanged"/> 转发仍兼容，重复状态不再重复发布。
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

    bool _watching;
    global::Android.App.Application? _application;
    Components? _components;
    SystemTheme? _last;
    int _generation;

    /// <summary>
    /// 每次现读 <c>Configuration.UiMode</c>，不缓存
    ///（见 <see cref="ISystemThemeProvider.GetCurrentTheme"/> 的"不缓存"约定）。
    ///
    /// <para>
    /// 值的语义：<c>UiMode.NightMask</c> 位被置为 <c>UiMode.NightYes</c> 表示系统处于深色模式，
    /// <c>NightNo</c> 表示浅色，<c>NightUndefined</c> 表示未设置（按
    /// <see cref="SystemTheme"/> 值域约定收敛为 <see cref="SystemTheme.Light"/>）。
    /// </para>
    /// </summary>
    public SystemTheme? GetCurrentTheme()
    {
        try
        {
            var context = global::Android.App.Application.Context;
            var uiMode = context?.Resources?.Configuration?.UiMode;
            if (uiMode is null) return null;

            return (uiMode & UiMode.NightMask) == UiMode.NightYes
                ? SystemTheme.Dark
                : SystemTheme.Light;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 注册 Application 配置回调，并兼容旧宿主的静态转发事件。
    ///
    /// <para>
    /// <b>为什么是静态事件而不是直接拿 Activity 引用</b>：本 Provider 由
    /// <c>ApplicationBuilder</c> 在启动时创建并挂到 <c>IMxuiApplication</c> 上，
    /// 生命周期跨越多个 Activity 实例（系统重建后是新的 Activity 对象）。
    /// Application 回调不持有 Activity；静态转发只是可选兼容入口。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_watching) return;
        var application = AndroidContext.CurrentActivity?.Application ?? global::Android.App.Application.Context as global::Android.App.Application
            ?? throw new InvalidOperationException("Android Application has not been initialized.");
        var generation = ++_generation;
        var components = new Components(() => { if (_watching && generation == _generation) PublishCurrent(); });
        _watching = true; _last = GetCurrentTheme();
        AndroidThemeNotifications.ConfigurationChanged += OnConfigurationChanged;
        try
        {
            application.RegisterComponentCallbacks(components);
            if (!_watching || generation != _generation)
            { try { application.UnregisterComponentCallbacks(components); } finally { components.Dispose(); } return; }
            _application = application; _components = components;
        }
        catch
        {
            if (generation == _generation)
            { _watching = false; _last = null; _generation++; AndroidThemeNotifications.ConfigurationChanged -= OnConfigurationChanged; }
            components.Dispose(); throw;
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        if (!_watching) return;
        _watching = false; _generation++; _last = null;
        AndroidThemeNotifications.ConfigurationChanged -= OnConfigurationChanged;
        var application = _application; var components = _components; _application = null; _components = null;
        if (components is not null)
        { try { application?.UnregisterComponentCallbacks(components); } finally { components.Dispose(); } }
    }

    /// <summary>
    /// 宿主 Activity 转发 <c>OnConfigurationChanged</c> 时触发。
    /// 回调在主线程，但按契约仍走"回头现读 + 读不出不发"。
    /// </summary>
    void OnConfigurationChanged(object? sender, EventArgs e)
        => PublishCurrent();
    void PublishCurrent()
    {
        if (!_watching || GetCurrentTheme() is not { } theme || _last == theme) return;
        _last = theme;
        Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }
    sealed class Components(Action changed) : Java.Lang.Object, global::Android.Content.IComponentCallbacks2
    {
        public void OnConfigurationChanged(Configuration configuration) => changed();
        public void OnLowMemory() { }
        public void OnTrimMemory(global::Android.Content.TrimMemory level) { }
    }
}

/// <summary>
/// 供宿主 Activity 转发 <c>uiMode</c> 配置变化。
/// </summary>
///
/// <remarks>
/// <para>
/// 兼容旧宿主的可选转发入口。SystemThemeProvider 已自行注册 Application 回调；
/// 新应用无需为了主题变化覆写 Activity。是否保留 Activity 的 uiMode 配置由宿主决定。
/// </para>
///
/// <para>
/// 与 <c>AndroidTrayNotifications</c> 同一结构：静态转发点 + 静态事件总线，
/// 宿主 Activity 重写对应回调时调一次即可。
/// </para>
/// </remarks>
public static class AndroidThemeNotifications
{
    /// <summary>由 <see cref="SystemThemeProvider"/> 订阅，宿主触发。</summary>
    internal static event EventHandler? ConfigurationChanged;

    /// <summary>
    /// 在宿主重写 <c>OnConfigurationChanged(Android.Content.Res.Configuration)</c> 时调用。
    /// </summary>
    /// <param name="newConfig">
    /// 新的 Configuration（本方法不直接读取 —— <see cref="SystemThemeProvider.GetCurrentTheme"/>
    /// 会自己从 <c>Application.Context.Resources.Configuration</c> 重读，保证单一事实来源）。
    /// </param>
    public static void OnConfigurationChanged(Configuration? newConfig)
        => ConfigurationChanged?.Invoke(null, EventArgs.Empty);
}
