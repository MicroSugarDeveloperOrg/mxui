namespace MicroSugar.Mxui.WinForms;

using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.WinForms.Hosting;

public class ViewHandlerProvider : ViewHandlerProviderBase, IViewHandlerProvider
{
    protected override IViewFocusAdapter? FocusAdapter => NativeViewFocusAdapter.Instance;

    protected override IViewHandler? OnCreateViewHandler(Type type)
    {
        // 跨进程窗口嵌挂：契约与控件在 Core
        // （IForeignWindowHost / Controls 的 ForeignWindowHost），实现按本框架的
        // 分层只落桥级 —— 目前仅本桥实现了 presenter，其余桥未注册该类型。
        if (typeof(IForeignWindowHost).IsAssignableFrom(type))
            return new ForeignWindowHostHandler();
        else if (typeof(IWindow).IsAssignableFrom(type))
            return new WindowHandler();
        else if (typeof(IPopup).IsAssignableFrom(type))
            return typeof(IPopupDrawingSurface).IsAssignableFrom(type) ? new DrawingPopupHandler() : new PopupHandler();
        else if (typeof(ITrayIcon).IsAssignableFrom(type))
            return new TrayIconHandler();
        else if (typeof(IFileDialog).IsAssignableFrom(type))
            // 文件对话框与托盘一样是"虚拟对象"档（不是 IView），所以这里不会与下面的
            // 布局类判断抢 —— 它与 IPanel / IButton 那几支没有交集，位置无要求。
            return new FileDialogHandler();
        else if (typeof(IMessageBox).IsAssignableFrom(type))
            // 消息框也是"虚拟对象"档，位置同样无要求（理由同上）。
            // ⚠️ 本平台的平台元素是**持有物**而不是原生对话框对象 ——
            //    MessageBox.Show 是静态方法，没有实例可持有（见 MessageBoxPlatform）。
            return new MessageBoxHandler();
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
            // 与相邻分支无继承交集。
            return new TextBoxHandler();
        else if (typeof(IImage).IsAssignableFrom(type))
            // Image 同为纯展示叶子（: IView，不实现 IPanel/IButton），
            // 与相邻分支无继承交集。
            return new ImageHandler();
        else if (typeof(MicroSugar.Mxui.Hosting.INativeViewHost).IsAssignableFrom(type))
            // NativeViewHost（① 同进程原生视图托管）：与相邻分支无继承交集。
            return new NativeViewHostHandler();
        else if (typeof(IButton).IsAssignableFrom(type))
            return new ButtonHandler();

        return default;
    }
}
