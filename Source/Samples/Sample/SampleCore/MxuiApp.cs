using MicroSugar.Mxui;

using MicroSugar.Mxui.Input;

namespace SampleCore;

/// <summary>
/// 示例入口可选的若干页面。
///
/// <para>
/// <b>为什么用枚举而不是若干个 bool</b>：这些页面是<b>互斥</b>的（各桥的示例工程只有一个入口），
/// 两个 bool 能表达出四种组合，其中一种是没有意义的 —— 枚举把"只能选一个"这件事
/// 交给类型系统，而不是留给读者去核对。
/// </para>
/// </summary>
internal enum SamplePage
{
    /// <summary>综合示例（3 列桌面版式，宽约 950）。</summary>
    Main,

    /// <summary>ScrollViewer 示例（360 宽单列移动端版式）。</summary>
    ScrollViewer,


    Popup,

    /// <summary>
    /// 系统信息探测示例：屏幕信息 / 鼠标位置与按键 / 系统主题。
    /// 三块都是操作系统级能力（<c>UseDisplays&lt;T&gt;()</c> / <c>UseSystemTheme&lt;T&gt;()</c> 注册），
    /// 不依赖任何"可选子桥"，八个平台都建得起来 —— 但兑现程度不同（见该页的降级说明）。
    /// </summary>
    SystemInfo,

    /// <summary>
    /// 文件对话框示例（仪表 + 遥控器版式），供实机人工验收。
    /// ⚠️ 需要本平台的<b>主桥已登记 <c>IFileDialog</c></b>，见 <see cref="MxuiApp.Page"/> 的说明。
    /// </summary>
    FileDialog,

    /// <summary>
    /// 系统消息框示例（同样是"仪表 + 遥控器"版式），供实机人工验收。
    /// ⚠️ 需要本平台的<b>主桥已登记 <c>IMessageBox</c></b>，见 <see cref="MxuiApp.Page"/> 的说明。
    ///
    /// <para>
    /// 本页要验的核心<b>不是"选到了什么"</b>（消息框没有选项），
    /// 而是<b>"用户是怎么把它关掉的"</b> —— 按取消按钮必须得到 <c>Cancel</c>，
    /// 按 Esc 必须得到 <c>None</c>，<b>两者必须不同</b>。
    /// 这条只能靠人点，所以它是一页示例而不是一个断言。
    /// </para>
    /// </summary>
    MessageBox,

    TextBlock,

    TextBox,

    ImageView,

    /// <summary>
    /// Button 固有尺寸示例（本轮补的 <c>IIntrinsicSizeReporter</c> 通道的实机验收）。
    ///
    /// <para>
    /// <b>不需要任何探测</b>：与 FileDialog / MessageBox 那三页不同，
    /// <c>Button</c> 每个平台的主桥都认识（八桥的 <c>ViewHandlerProvider</c> 都登记了 <c>IButton</c>），
    /// 所以这一页在八个平台上都建得起来、不必"先问一句再 new"。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 但"建得起来"不等于"固有尺寸可用"：<b>WinForms 桥刻意未接入</b>该通道
    ///（<c>PreferredSize</c> 会被当前 <c>Size</c> 污染、与落帧构成回路）。
    /// 页首会自报本平台是否接入，①a / ①b 那一格在未接入的平台上应当是空的。
    /// </para>
    /// </summary>
    Button,

    /// <summary>DragDrop 使用示例：应用内拖拽 + OS 级拖入共用目标。</summary>
    DragDrop,
}

public partial class MxuiApp : MxuiApplication
{
    private IWindow? _mainWindow;
    /// <summary>
    /// 示例入口开关：决定本次启动打开哪一个示例窗。
    ///
    /// <para>
    /// <b>这些窗口都完整保留、互不影响</b>，切回只需改这一个字面量。
    /// 之所以做成开关而不是替换：它们的版式假设正好互斥
    ///（综合示例是 3 列桌面版式，整页宽 ~950；ScrollViewer 示例是 360 宽的单列移动端版式；
    /// 文件对话框 / 消息框示例都是"一屏仪表 + 遥控器"），
    /// 放在同一个窗口里会互相污染，而各桥的示例工程又只有一个入口。
    /// </para>
    ///
    /// <para>
    /// <b>当前值 = <see cref="SamplePage.Button"/></b>（2026-09-29 起）：
    /// <c>Button.GetNaturalSize</c> 刚接上 <c>IIntrinsicSizeReporter</c>（先 GTK3 真机验证、
    /// 再推其余六桥），需要实机人工验收 —— 那一页要验的核心是
    /// 「不设宽高时按钮应当按内容撑开（未接入的桥应当为空）」，且各桥的兑现程度不同。
    /// 验完改回 <see cref="SamplePage.Main"/>（或其它）即可 —— 这就是它被做成字面量的原因。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 注意 <see cref="MainWindow"/> 的构造函数里还会 <c>Show()</c> 两个桌面挂件
    ///（点击穿透示例）；开关不是 <see cref="SamplePage.Main"/> 时它们不会被创建。
    /// </para>
    /// <list type="table">
    /// <item><term><see cref="SamplePage.FileDialog"/></term>
    /// <description>同一情况，只是原因反过来：文件对话框<b>不需要子桥</b>
    ///（三个原生入口全在 <c>System.Windows.Forms</c> 内，由主桥直接登记），
    /// 但目前只有 <c>Mxui.WinForms</c> 一个桥实现了 <see cref="IFileDialog"/> ——
    /// 其余七个平台的示例宿主共用这一份 <see cref="MxuiApp"/>，同样要探测后再建，
    /// 否则那七个平台会连示例都起不来。</description></item>
    /// <item><term><see cref="SamplePage.MessageBox"/></term>
    /// <description>与 <see cref="SamplePage.FileDialog"/> 完全同构：<b>不需要子桥</b>
    ///（<c>ContentDialog</c> 就在 <c>Microsoft.UI.Xaml.Controls</c> 内，由主桥直接登记），
    /// 但目前只有 <c>Mxui.WinUI</c> 一个桥实现了 <see cref="IMessageBox"/>。
    /// 同样探测后再建 —— 且这里还有一层：<c>ContentDialog</c> 也是<b>懒创建</b>的，
    /// 探测只证明「解析得到 handler」，不证明「本平台弹得出来」。</description></item>
    /// </list>
    ///
    /// <para>
    /// <b>探测为什么是安全的</b>：<c>CreateViewHandler</c> 只走到各桥的类型分发
    ///（<c>new FileDialogHandler()</c> / <c>new MessageBoxHandler()</c>），此时<b>不会</b>创建原生对象 ——
    /// 那个多出来的 handler 实例直接交给 GC。
    /// ⚠️ 但"探测安全"只挡住了探测这一步，<b>不挡页面构造</b>：文件对话框的原生选择器是懒创建，
    /// 触发点是页面构造期第一条触碰它的属性映射（文件对话框页在构造函数里配过滤器、消息框页配标题 / 正文 / 按钮组合，都会走到）。
    /// 平台起不来时（WinUI unpackaged 直跑没有 package identity，
    /// <c>new FileOpenPicker()</c> 抛 <c>COMException</c>）异常若从构造里冒出去，
    /// 会把 <see cref="OnCreating"/> 连同整个启动序列炸掉 —— 实机表现为"进程挂着、无界面"。
    /// 各桥对这一层已经各自守住（创建失败记下来、映射如实落空、呈现返回 null），
    /// 但写新页时仍要记得：探测通过 ≠ 本页在本平台必然起得来。
    /// </para>
    /// </summary>
    static readonly SamplePage Page = SamplePage.Main;

    protected override Task<IVirtualView?> OnCreating()
    {
        IVirtualView? view = Page switch
        {
            SamplePage.ScrollViewer => new ScrollViewerMainWindow(),
            SamplePage.FileDialog when IsFileDialogAvailable() => new FileDialogWindow(),
            SamplePage.MessageBox when IsMessageBoxAvailable() => new MessageBoxWindow(),
            SamplePage.Popup => new PopupWindow(),
            SamplePage.SystemInfo => new SystemInfoWindow(),
            SamplePage.TextBlock => new TextBlockWindow(),
            SamplePage.TextBox => new TextBoxWindow(),
            SamplePage.ImageView => new ImageWindow(),
            SamplePage.Button => new ButtonWindow(),
            SamplePage.DragDrop => new DragDropWindow(),
            // FileDialog 页选不到时**不抛**：退回综合示例，让"这个平台还没写那条桥"
            // 表现为"看到一个能跑的示例"，而不是"示例起不来"。
            _ => new MainWindow(),
        };

        _mainWindow = view as IWindow;
        if (OperatingSystem.IsLinux() && _mainWindow is { } linuxWindow)
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "share", "icons", "hicolor", "256x256", "apps", "mxui-app.png");
            if (File.Exists(icon)) linuxWindow.Icon = ImageSource.FromFile(icon);
        }
        else if (OperatingSystem.IsWindows() && _mainWindow is { } windowsWindow)
            windowsWindow.Icon = SampleAssets.Image("mxui-app.ico");
        // NativeMenu acceptance: opt-in so the default sample layout is unchanged.
        if (view is Window menuWindow && Environment.GetEnvironmentVariable("MXUI_SAMPLE_NATIVE_MENU") == "1")
            menuWindow.NativeMenu = CreateNativeMenu();

        // ⚠️ 类型实参必须显式写成 <IVirtualView?>：三个分支全是非 null 的具体类型，
        //    编译器会据此把 T 推成 IVirtualView（"实参的空状态参与推断"），
        //    于是得到 Task<IVirtualView>，与返回类型 Task<IVirtualView?> 不匹配 → CS8619。
        return Task.FromResult<IVirtualView?>(view);
    }

    /// <summary>Window.NativeMenu 的手工验收入口（每个平台的原生菜单）。</summary>
    private NativeMenu CreateNativeMenu()
    {
        var menu = new NativeMenu();
        var file = new TrayMenuItem("文件");
        var opened = 0;
        var open = new TrayMenuItem("打开（0）");
        open.Command = new Command(() => open.Text = $"打开（{++opened}）");
        file.Items.Add(open);
        var recent = new TrayMenuItem("最近");
        recent.Items.Add(new TrayMenuItem("a.txt"));
        recent.Items.Add(new TrayMenuItem("b.txt"));
        file.Items.Add(recent);
        file.Items.Add(new TrayMenuSeparator());
        file.Items.Add(new TrayMenuItem("关闭窗口", new Command(() => _mainWindow?.Close())));
        var view = new TrayMenuItem("视图");
        var check = new TrayMenuItem("勾选项");
        check.Command = new Command(() => check.IsChecked = !check.IsChecked);
        view.Items.Add(check);
        view.Items.Add(new TrayMenuItem("禁用项") { IsEnabled = false });
        var addMenu = new TrayMenuItem("添加「帮助」菜单");
        addMenu.Command = new Command(() => { if (menu.Items.Count == 2) menu.Items.Add(new TrayMenuItem("帮助") { Items = { new TrayMenuItem("关于") } }); });
        view.Items.Add(addMenu);
        view.Items.Add(new TrayMenuItem("移除菜单栏", new Command(() => { if (_mainWindow is Window w) w.NativeMenu = null; })));
        menu.Items.Add(file);
        menu.Items.Add(view);
        return menu;
    }

    /// <summary>应用级托盘与系统通知的手工验收入口。</summary>
    protected override ITrayIcon? OnCreatingTray()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() &&
            !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS() && !OperatingSystem.IsBrowser()) return null;
        if (SharedApplication?.ViewHandlerProvider?.CreateViewHandler(typeof(TrayIcon)) is null) return null;

        var tray = new TrayIcon
        {
            Icon = OperatingSystem.IsBrowser()
                ? ImageSource.FromFile("assets/mxui-tray.png")
                : SampleAssets.ImageBytes("mxui-tray.png"),
            ToolTip = "Mxui 托盘示例",
            IsVisible = true,
        };

        var mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        var toggleWindow = new TrayMenuItem(mobile ? "打开主窗口" : "隐藏主窗口");
        void ActivateWindow()
        {
            if (!mobile)
            {
                ToggleMainWindow(toggleWindow);
                return;
            }
            if (_mainWindow is not { } window) return;
            if (!window.IsVisible) window.Show();
            window.Activate();
        }
        toggleWindow.Command = new Command(ActivateWindow);

        var changes = 0;
        var dynamicItem = new TrayMenuItem("动态状态：0");
        dynamicItem.Command = new Command(() =>
        {
            changes++;
            dynamicItem.IsChecked = !dynamicItem.IsChecked;
            dynamicItem.Text = $"动态状态：{changes}";
        });

        tray.Menu.Items.Add(toggleWindow);
        tray.Menu.Items.Add(dynamicItem);
        // iOS owns app termination. Closing its main window leaves the app on a black screen.
        if (!OperatingSystem.IsIOS())
        {
            tray.Menu.Items.Add(new TrayMenuSeparator());
            tray.Menu.Items.Add(new TrayMenuItem("退出", new Command(() => Shutdown())));
        }
        tray.Activated += (_, _) => ActivateWindow();
        return tray;
    }

    private void ToggleMainWindow(TrayMenuItem toggleWindow)
    {
        var window = _mainWindow;
        if (window is null) return;

        if (window.IsVisible)
        {
            window.Hide();
            toggleWindow.Text = "显示主窗口";
        }
        else
        {
            window.Show();
            window.Activate();
            toggleWindow.Text = "隐藏主窗口";
        }
    }

    /// <summary>
    /// 本平台有没有 <see cref="IFileDialog"/> 的 handler。
    ///
    /// <para>
    /// 只是失败的原因不同：文件对话框<b>不需要子桥</b>（主桥直接登记），
    /// 探测在这里挡的是"这个桥还没实现 <see cref="IFileDialog"/>"。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 刻意<b>不用</b> <c>OpenFileDialog.IsSupported</c> 当判据：那个位要<b>先有对象</b>
    /// 才能问，而这里要决定的恰恰是"能不能 <c>new</c> 这个对象"（构造期拿不到 handler 会抛）。
    /// 顺序反了就用不上。
    /// </para>
    /// </summary>
    static bool IsFileDialogAvailable()
        => SharedApplication?.ViewHandlerProvider?.CreateViewHandler(typeof(OpenFileDialog)) is not null;

    /// <summary>
    /// 本平台有没有 <see cref="IMessageBox"/> 的 handler。
    ///
    /// <para>
    /// 与 <see cref="IsFileDialogAvailable"/> 同一个判据、同一个理由（见 <see cref="Page"/>）——
    /// 同样是「这个桥还没实现 <see cref="IMessageBox"/>」，而不是「缺子桥」。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 同样<b>不用</b> <c>MessageBox.IsSupported</c> 当判据：那个位要<b>先有对象</b>
    /// 才能问，而这里要决定的恰恰是「能不能 <c>new</c> 这个对象」（构造期拿不到 handler 会抛）。
    /// </para>
    /// </summary>
    static bool IsMessageBoxAvailable()
        => SharedApplication?.ViewHandlerProvider?.CreateViewHandler(typeof(MessageBox)) is not null;

    protected override Task<bool> OnStarting() => Task.FromResult(true);

    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<bool> OnStopping() => Task.FromResult(true);
}
