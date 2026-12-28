namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 系统拖入文本、HTML 与显式 MIME Intent 载荷，由窗口内容根监听。
/// URI 文件授权／内容提供者不在此通道中隐式申请。应用内拖拽继续复用 Core。
/// </summary>
public class DragDropProvider : IDragDropProvider, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => OperatingSystem.IsAndroidVersionAtLeast(24);
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => IsDragSourceSupported && view.View is global::Android.Views.View native ? new AndroidDragSource(native, source) : null;
    /// <inheritdoc />
    public bool IsSupported => true;
}
