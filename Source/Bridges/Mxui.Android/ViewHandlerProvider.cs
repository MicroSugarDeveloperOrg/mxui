namespace MicroSugar.Mxui.Android;

using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.Android.Hosting;

public class ViewHandlerProvider : ViewHandlerProviderBase, IViewHandlerProvider
{
    protected override IViewFocusAdapter? FocusAdapter => NativeViewFocusAdapter.Instance;

    protected override IViewHandler? OnCreateViewHandler(Type type)
    {
        // 跨进程窗口嵌挂：沙箱下"别的应用的窗口"
        // 这个操作客体不存在 —— 物理上不支持，降级 stub 让类型可构造、IsSupported 如实可查为 false。
        if (typeof(IForeignWindowHost).IsAssignableFrom(type))
            return new ForeignWindowHostStubHandler();
        else if (typeof(IWindow).IsAssignableFrom(type))
            return new WindowHandler();
        else if (typeof(IPopup).IsAssignableFrom(type))
            return new PopupHandler();
        else if (typeof(ITrayIcon).IsAssignableFrom(type))
            return new TrayIconHandler();
        else if (typeof(IFileDialog).IsAssignableFrom(type))
            // 与托盘同属"虚拟对象"档（有 Handler、有平台呈现，但不是 IView）。
            // 三个形态的选择器全在 Android.Content / Android.Provider 里（本工程 TFM 自带），
            // 所以是主桥直接登记，不做子桥。
            return new FileDialogHandler();
        else if (typeof(IMessageBox).IsAssignableFrom(type))
            // 与托盘 / 文件对话框同属"虚拟对象"档。承载对象 AlertDialog 在 Android.App 里
            // （本工程 TFM 自带），所以也是主桥直接登记，不做子桥。
            return new MessageBoxHandler();
        // IStackPanel 由 StackPanel 实现（class StackPanel : Panel, IStackPanel）：布局在 Core 算，平台侧
        // 不区分 IPanel 还是 IStackPanel 都用 PanelHandler。所以这里只走 IPanel 匹配。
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
