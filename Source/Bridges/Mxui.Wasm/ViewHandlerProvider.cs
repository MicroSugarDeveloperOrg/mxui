namespace MicroSugar.Mxui.Wasm;

using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.Wasm.Hosting;

public class ViewHandlerProvider : ViewHandlerProviderBase, IViewHandlerProvider
{
    protected override IViewFocusAdapter? FocusAdapter => NativeViewFocusAdapter.Instance;

    protected override IViewHandler? OnCreateViewHandler(Type type)
    {
        // 跨进程窗口嵌挂：浏览器没有 OS 窗口概念，
        // 操作客体不存在 —— 物理上不支持，降级 stub 让类型可构造、IsSupported 如实可查为 false。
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
            // 承载它的是 DOM 自带的 <input type="file">，入口就在本工程自己的
            // mxui.js / DomApiInterop 里，所以是主桥直接登记，不做子桥。
            return new FileDialogHandler();
        else if (typeof(IMessageBox).IsAssignableFrom(type))
            // 消息框同理：承载它的 window.alert / window.confirm 也是 DOM 自带的东西，
            // 入口同样在本工程自己的 mxui.js / DomApiInterop 里，没有额外的包 ——
            // 所以同样是主桥直接登记，不做子桥。
            //
            // 位置无所谓：本类型是 IVirtualView 而不是 IView，
            // 不会被下面那几个 IView 分支截走（与文件对话框同款理由）。
            return new MessageBoxHandler();
        // IScrollViewer 继承 IPanel：更具体的意图必须先匹配，否则会被 IPanel 分支截走
        // （八个桥的 provider 同构，改动时记得一起改）。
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
