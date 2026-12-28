namespace MicroSugar.Mxui;

/// <summary>
/// 挂在 <see cref="IMxuiApplication.Keyboard"/> 上的那个键盘查询服务：
/// 一个 <see cref="IKeyboardProvider"/>，内部 optionally 包着桥接层实现。
///
/// <para>
/// 按键查询没接上时 <see cref="IsSupported"/> 为 <c>false</c>、
/// <see cref="IsKeyDown"/> 恒 <c>false</c>。硬件键盘存在性是独立的可选能力，
/// 无可靠原生探测时返回 <see cref="HardwareKeyboardPresence.Unknown"/>；
/// 原生设备监听器由提供者的应用初始化和清理管理，服务只转发其通知。
/// </para>
///
/// <para>
/// <b>不是公共 API</b>：外部只通过 <see cref="IMxuiApplication.Keyboard"/> 拿到它，
/// 可按 <see cref="IKeyboardProvider"/> 或 <see cref="IHardwareKeyboardSource"/> 使用。构造与 <see cref="Attach"/>
/// 都只在 <c>ApplicationBuilder.Build()</c> 里发生。
/// </para>
/// </summary>
internal sealed class KeyboardService : IKeyboardProvider, IHardwareKeyboardSource
{
    // 跨线程可见状态只有 _provider 一个字段（锁规矩与 DisplayService 相同）。
    readonly object _gate = new();

    IKeyboardProvider? _provider;
    private IDisposable? _hardwareSubscription;
    public HardwareKeyboardPresence HardwareKeyboard
    {
        get
        {
            IKeyboardProvider? provider; lock (_gate) provider = _provider;
            try
            {
                var value = (provider as IHardwareKeyboardSource)?.HardwareKeyboard ?? HardwareKeyboardPresence.Unknown;
                return value is >= HardwareKeyboardPresence.Unknown and <= HardwareKeyboardPresence.Present ? value : HardwareKeyboardPresence.Unknown;
            }
            catch { return HardwareKeyboardPresence.Unknown; }
        }
    }
    public event EventHandler? HardwareKeyboardChanged;

    /// <inheritdoc />
    public bool IsSupported
    {
        get { lock (_gate) return _provider is not null; }
    }

    /// <inheritdoc />
    public bool IsKeyDown(Input.Key key)
    {
        IKeyboardProvider? provider;
        lock (_gate) provider = _provider;

        return provider?.IsKeyDown(key) ?? false;
    }

    /// <summary>
    /// 由 <c>ApplicationBuilder.Build()</c> 挂上桥接层的实现。
    /// 传 <c>null</c> 表示"本平台没有按键查询能力"（回到
    /// <see cref="IsSupported"/> 为 <c>false</c>）。
    /// </summary>
    internal void Attach(IKeyboardProvider? provider)
    {
        var previous = _hardwareSubscription; _hardwareSubscription = null; previous?.Dispose();
        lock (_gate) _provider = provider;
        if (provider is IHardwareKeyboardSource source)
            _hardwareSubscription = new Data.WeakEventSubscription<IHardwareKeyboardSource, KeyboardService>(source, this,
                static (value, handler) => value.HardwareKeyboardChanged += handler,
                static (value, handler) => value.HardwareKeyboardChanged -= handler,
                static (owner, _, _) => owner.HardwareKeyboardChanged?.Invoke(owner, EventArgs.Empty));
    }
}

