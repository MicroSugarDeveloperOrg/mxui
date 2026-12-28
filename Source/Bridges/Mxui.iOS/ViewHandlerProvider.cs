namespace MicroSugar.Mxui.iOS;

using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.iOS.Hosting;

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
        // 文件对话框：能力接口（IFileDialogPresenter）的实现在同一个类上 ——
        // 判定必须走 IFileDialog，因为契约接口才是虚拟视图的真正类型。
        else if (typeof(IFileDialog).IsAssignableFrom(type))
            return new FileDialogHandler();
        // 消息框同理：承载它的 UIAlertController 也在 UIKit 里，随本工程的目标框架
        // （net10.0-ios）一起到手，没有额外的包 —— 所以同样是主桥直接登记，不做子桥。
        else if (typeof(IMessageBox).IsAssignableFrom(type))
            return new MessageBoxHandler();
        // IScrollViewer 继承自 IPanel，分支必须在 IPanel 之前 —— 否则会被容器 handler 截走。
        else if (typeof(IScrollViewer).IsAssignableFrom(type))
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
