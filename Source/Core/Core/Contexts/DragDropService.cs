namespace MicroSugar.Mxui;

/// <summary>
/// 挂在 <see cref="IMxuiApplication.DragDrop"/> 上的服务：职责与 <see cref="DisplayService"/> /
/// <see cref="ClipboardService"/> 逐条相同 —— 桥接层负责"怎么接原生拖放"，这里负责兜底与装配。
///
/// <para>
/// v1 只有一个能力位（<see cref="IsSupported"/>）：桥接层在窗口表面接原生拖放之前读它，
/// 决定接或不接。不注册 Provider ⇒ 恒 <c>false</c>、桥不接 —— 应用内拖拽不受影响。
/// </para>
///
/// <para><b>不是公共 API</b>：外部只通过 <see cref="IMxuiApplication.DragDrop"/> 拿到它。</para>
/// </summary>
internal sealed class DragDropService : IDragDropProvider, IDragDropDataFormats, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported { get { lock (_gate) return _provider?.CanStartSystemDrag() == true; } }
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source)
    {
        IDragDropProvider? provider; lock (_gate) provider = _provider;
        return provider?.BindDragSource(view, source);
    }
    public IReadOnlyList<string> DataFormats { get { lock (_gate) return _provider?.GetDataFormats() ?? DataTransferFormats.Default; } }
    readonly object _gate = new();
    IDragDropProvider? _provider;

    /// <inheritdoc />
    public bool IsSupported
    {
        get { lock (_gate) return _provider?.IsSupported ?? false; }
    }

    /// <summary>由 <c>ApplicationBuilder.Build()</c> 挂上 / 摘下桥接层的实现。传 <c>null</c> = 未注册。</summary>
    internal void Attach(IDragDropProvider? provider)
    {
        lock (_gate) _provider = provider;
    }
}
