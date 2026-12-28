namespace MicroSugar.Mxui.GTK;

using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.GTK.Hosting;

public class ViewHandlerProvider : ViewHandlerProviderBase, IViewHandlerProvider
{
    protected override IViewFocusAdapter? FocusAdapter => NativeViewFocusAdapter.Instance;

    protected override IViewHandler? OnCreateViewHandler(Type type)
    {
        // 跨进程窗口嵌挂：按显示服务器运行时分档——
        // Linux X11 会话走真实现（XReparentWindow）；Wayland / Windows-GTK / macOS-GTK 会话
        // 物理上没有可 reparent 的 X 窗口，降级 stub，IsSupported 如实可查为 false。
        if (typeof(IForeignWindowHost).IsAssignableFrom(type))
            return Gtk3X11Support.IsAvailable
                ? new ForeignWindowHostHandler()
                : new ForeignWindowHostStubHandler();
        else if (typeof(IWindow).IsAssignableFrom(type))
            return new WindowHandler();
        else if (typeof(IPopup).IsAssignableFrom(type))
            return new PopupHandler();
        else if (typeof(ITrayIcon).IsAssignableFrom(type))
            return new TrayIconHandler();
        else if (typeof(IFileDialog).IsAssignableFrom(type))
            // 直接登记主桥，不做子桥 —— 判据是"原生入口是否来自主场 TFM 之外的包"：
            // Gtk.FileChooserNative 就在主桥依赖的 Mxui.GTK.Native 里。
            return new FileDialogHandler();
        else if (typeof(IMessageBox).IsAssignableFrom(type))
            // 消息框同理：Gtk.MessageDialog 也在主桥依赖的 Mxui.GTK.Native 里，
            // 没有额外的包。
            return new MessageBoxHandler();
        else if (typeof(ICanvas).IsAssignableFrom(type))
            // Canvas 必须排在 IPanel 前面 —— Canvas : Panel，两个判断都会命中，
            // 先匹配到具体意图才能走到专用的 Gtk.Fixed 宿主。
            return new CanvasHandler();
        else if (typeof(IScrollViewer).IsAssignableFrom(type))
            // ScrollViewer 必须排在 IPanel 前面 —— 它 : Panel，两个判断都会命中。
            return new ScrollViewerHandler();
        else if (typeof(IPanel).IsAssignableFrom(type))
            return new PanelHandler();
        else if (typeof(ITextBlock).IsAssignableFrom(type))
            // TextBlock 是叶子（View 直继承，不实现 IPanel/IButton），与相邻分支无继承交集；
            // 排在 IButton 附近遵循"先匹配最具体的意图"的既有顺序惯例。
            return new TextBlockHandler();
        else if (typeof(ITextBox).IsAssignableFrom(type))
            // TextBox 同为叶子（: IView + IForeground，不实现 IPanel/IButton），
            // 与相邻分支无继承交集（WinForms 侧同一条注册注释）。
            return new TextBoxHandler();
        else if (typeof(MicroSugar.Mxui.Hosting.INativeViewHost).IsAssignableFrom(type))
            // NativeViewHost（① 同进程原生视图托管）：与相邻分支无继承交集。
            return new NativeViewHostHandler();
        else if (typeof(IImage).IsAssignableFrom(type))
            // Image 同为纯展示叶子（: IView），与相邻分支无继承交集。
            return new ImageHandler();
        else if (typeof(IButton).IsAssignableFrom(type))
            return new ButtonHandler();

        return default;
    }
}
