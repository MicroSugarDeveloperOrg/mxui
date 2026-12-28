namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// WASM 桥的系统主题服务：把浏览器的 <c>prefers-color-scheme</c> 偏好接给 Core 的
/// <see cref="SystemTheme"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>.UseSystemTheme&lt;SystemThemeProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.SystemTheme</c> 取用。
/// <b>漏写这一句的后果是 <see cref="ISystemThemeProvider.IsSupported"/> 为 <c>false</c>、
/// <see cref="ISystemThemeProvider.GetCurrentTheme"/> 恒为 <c>null</c></b>。
/// </para>
///
/// <para>
/// <b>读的是媒体查询，不是 <c>localStorage</c> / 站点设置</b>：这条通道问的是
/// "浏览器告诉页面的系统偏好"（操作系统 + 浏览器主题设置合成后的结果），
/// 正是 <see cref="SystemTheme"/> 要表达的那个事实。
/// </para>
/// </summary>
public sealed class SystemThemeProvider : ISystemThemeProvider
{
    /// <summary>
    /// 本桥确实提供主题能力，恒为 <c>true</c>。
    /// 这个位由 Core 的兜底实现报 <c>false</c>，用来区分"没接上"与"读不出来"
    /// （见 <see cref="ISystemThemeProvider.IsSupported"/>）。
    /// </summary>
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<ThemeChangedEventArgs>? Changed;

    /// <summary>
    /// 每次现问浏览器，不缓存（见 <see cref="ISystemThemeProvider.GetCurrentTheme"/>）。
    ///
    /// <para>
    /// JS 侧返回 <c>"dark"</c> / <c>"light"</c> / <c>""</c>，空串是<b>读不出来</b>
    ///（运行时没有 <c>matchMedia</c>），映射成 <c>null</c> ——
    /// 浏览器对 <c>no-preference</c>（用户没表态）的实际渲染就是浅色，
    /// 那条分支在 JS 侧已经收敛成 <c>"light"</c>，不落到这里。
    /// </para>
    /// </summary>
    public SystemTheme? GetCurrentTheme() => DomApiInterop.GetSystemTheme() switch
    {
        "dark" => SystemTheme.Dark,
        "light" => SystemTheme.Light,
        _ => null,
    };

    bool _watching;

    readonly Action _onChanged;

    public SystemThemeProvider()
    {
        _onChanged = OnChanged;
    }

    /// <summary>
    /// 订阅 <c>prefers-color-scheme</c> 的 <c>change</c>。
    ///
    /// <para>
    /// <b>与 <see cref="DisplayProvider"/> 的形状差异</b>：那边的
    /// <c>resolution</c> 查询在每次触发后都要换新 MQL 重挂，这里<b>只挂一次</b> ——
    /// <c>prefers-color-scheme</c> 的查询不随主题值变化而失效。
    /// </para>
    ///
    /// <para>
    /// 浏览器没有 <c>matchMedia</c> 时静默降级为"不通知"（三个查询照常工作），
    /// 与 <see cref="ISystemThemeProvider.StartWatching"/> 里"没有变化通知能力就实现成空方法"
    /// 是同一个姿态 —— 与同目录 <see cref="DisplayProvider"/> 的处理逐字相同。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_watching) return;
        _watching = true;

        try
        {
            DomApiInterop.WatchThemeChanges(_onChanged);
        }
        catch
        {
            _watching = false;
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        if (!_watching) return;
        _watching = false;

        try
        {
            DomApiInterop.StopThemeChanges();
        }
        catch
        {
            // 停止失败没有补救措施（也没有后果：JS 侧不持有托管回调之外的资源）。
        }
    }

    /// <summary>
    /// 回调不带值，所以这里<b>回头现读</b>一次 —— 单一事实来源，
    /// 也避免 JS 报的值与读出来的值两份数据打架。
    /// 读不出来（<c>null</c>）时不报：事件参数必须携带新值，编不出来就宁可不发。
    /// </summary>
    void OnChanged()
    {
        if (GetCurrentTheme() is not { } theme) return;
        Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }
}
