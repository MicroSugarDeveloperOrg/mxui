namespace MicroSugar.Mxui.WinUI;

/// <summary>WinUI 原生多格式拖入与复制拖出；UseDragDrop 决定是否装配。源绑定只拥有事件和会话资源，不拥有 UIElement。</summary>
public sealed class DragDropProvider : IDragDropProvider, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => true;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => view.View is Microsoft.UI.Xaml.UIElement element ? new WinUiDragSource(element, source) : null;
    /// <inheritdoc />
    public bool IsSupported => true;
}
