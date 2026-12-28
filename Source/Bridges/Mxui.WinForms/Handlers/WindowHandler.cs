using PointerPhase = MicroSugar.Mxui.Input.PointerPhase;
using System.Drawing;
// 只引入 GraphicsPath：Drawing2D 里还有 LinearGradientBrush / Color 等类型，
// 整个命名空间拉进来会与 MicroSugar.Mxui.Media / System.Drawing 打架（CS0104），
// 与文件顶部那批别名是同一个道理。
using GraphicsPath = System.Drawing.Drawing2D.GraphicsPath;
using System.Windows.Forms;
using MxuiWindow = MicroSugar.Mxui.IWindow;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Form>>;

using MicroSugar.Mxui.Media;
using WinFormsColor = System.Drawing.Color;
// Core 现在也有 MicroSugar.Mxui.Size（原 MxuiSize），在外层命名空间里会抢先匹配到，
// 所以平台侧的 System.Drawing.Size 必须起别名 —— 与上面的 WinFormsColor 同理。
using WinFormsSize = System.Drawing.Size;
// 与 WinFormsSize 同理：Core 的 MicroSugar.Mxui.Point 在外层命名空间里会抢先匹配到，
// 平台侧的 System.Drawing.Point 必须起别名。
using WinFormsPoint = System.Drawing.Point;
namespace MicroSugar.Mxui.WinForms;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<Form>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter, IMessageFilter, IScreenCoordinateMapper, INativeWindowOwner, INativeWindowOverlayHost
{
    // Form.Icon 在未显式设置时返回 WinForms 共享的默认图标，不能通过 getter 推断所有权。
    // 只释放本 handler 从 ImageSource 创建的图标。
    private Icon? _mappedIcon;

    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }

    // ————————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————————

    /// <summary>提取拖拽数据里的文本。空串与 null 等价（都视为未提供）。</summary>
    static DataTransferPackage ReadDragPackage(DragEventArgs e)
    {
        if (e.Data is null) return DataTransferPackage.Empty;
        try
        {
            var formats = e.Data.GetFormats(false).Select(name => name == DataFormats.Html ? DataTransferPackage.Html : name == DataFormats.Rtf ? DataTransferPackage.Rtf : name == DataFormats.UnicodeText ? DataTransferPackage.Text : name)
                .Where(name => name.Contains('/')).Take(DataTransferPackage.MaximumFormats).ToArray();
            return ClipboardPlatform.ReadDataObject(e.Data, formats);
        }
        catch { return DataTransferPackage.Empty; }
    }
    static string? ExtractDragText(DragEventArgs e)
    {
        var data = e.Data;
        if (data is null) return null;
        if (data.GetDataPresent(DataFormats.UnicodeText))
            return data.GetData(DataFormats.UnicodeText, false) as string;
        if (data.GetDataPresent(DataFormats.Text))
            return data.GetData(DataFormats.Text, false) as string;
        return null;
    }

    /// <summary>提取拖拽数据里的文件（v1.1，`CF_HDROP` / `FileDrop`）。
    /// 没带文件时返回空数组（调用方约定：非 null 即"本次事件取过文件"）。</summary>
    static IReadOnlyList<MicroSugar.Mxui.Input.DragFile> ExtractDragFiles(DragEventArgs e)
    {
        var data = e.Data;
        if (data is null || !data.GetDataPresent(DataFormats.FileDrop)) return Array.Empty<MicroSugar.Mxui.Input.DragFile>();
        // CF_HDROP is always a string[]; avoid TryGetData<T>, whose typed decoding is not NativeAOT-safe.
        if (data.GetData(DataFormats.FileDrop, false) is not string[] paths || paths.Length == 0)
            return Array.Empty<MicroSugar.Mxui.Input.DragFile>();

        // OLE 给的是全路径；DragFile.Name 只要文件名（Path.GetFileName 已剥路径）。
        var files = new List<MicroSugar.Mxui.Input.DragFile>(paths.Length);
        foreach (var path in paths)
        {
            if (string.IsNullOrEmpty(path)) continue;
            files.Add(new MicroSugar.Mxui.Input.DragFile(System.IO.Path.GetFileName(path), path));
        }
        return files;
    }

    /// <summary>把 WinForms 拖放事件翻译成 Core 的表面路由：屏幕坐标 → 根视图本地坐标（DIP）。
    /// 返回 <c>null</c> 表示表面还没就绪（消费方把 <see cref="DragEventArgs.Effect"/> 置 None）。</summary>
    (IView View, double X, double Y, string? Text, IReadOnlyList<MicroSugar.Mxui.Input.DragFile> Files) SurfaceArgs(DragEventArgs e)
    {
        var window = VirtualView;
        if (window is null) return default;
        var local = ScreenToLocal(e.X, e.Y);
        if (local is null) return default;
        return (window, local.Value.X, local.Value.Y, ExtractDragText(e), ExtractDragFiles(e));
    }

    void Form_DragEnter(object? sender, DragEventArgs e)
    {
        var s = SurfaceArgs(e);
        if (s.View is null) { e.Effect = DragDropEffects.None; return; }
        e.Effect = RouteDrag(MicroSugar.Mxui.Input.DragPhase.Enter, s, s.Files, e);
    }

    void Form_DragOver(object? sender, DragEventArgs e)
    {
        var s = SurfaceArgs(e);
        if (s.View is null) { e.Effect = DragDropEffects.None; return; }
        e.Effect = RouteDrag(MicroSugar.Mxui.Input.DragPhase.Over, s, s.Files, e);
    }

    void Form_DragLeave(object? sender, EventArgs e)
    {
        var window = VirtualView;
        if (window is null) return;
        DragDrop.RouteSurfaceLeave(window);
    }

    void Form_DragDrop(object? sender, DragEventArgs e)
    {
        var s = SurfaceArgs(e);
        if (s.View is null) { e.Effect = DragDropEffects.None; return; }
        FileImportBatch? virtualFiles = null;
        try
        {
            if (e.Data is not null && s.Files.Count == 0) virtualFiles = WindowsVirtualFileImports.ReadDrop(e.Data);
            var files = virtualFiles is null ? s.Files : virtualFiles.Files.Select(file => new MicroSugar.Mxui.Input.DragFile(file)).ToArray();
            e.Effect = RouteDrag(MicroSugar.Mxui.Input.DragPhase.Drop, s, files, e);
        }
        catch { e.Effect = DragDropEffects.None; return; }
        finally { virtualFiles?.Dispose(); }
    }

    static DragDropEffects RouteDrag(MicroSugar.Mxui.Input.DragPhase phase,
        (IView View, double X, double Y, string? Text, IReadOnlyList<MicroSugar.Mxui.Input.DragFile> Files) s,
        IReadOnlyList<MicroSugar.Mxui.Input.DragFile> files, DragEventArgs e)
    {
        const int shift = 4, control = 8, alt = 32; // DragEventArgs.KeyState
        var keys = ((e.KeyState & shift) != 0 ? MicroSugar.Mxui.Input.ModifierKeys.Shift : 0) | ((e.KeyState & control) != 0 ? MicroSugar.Mxui.Input.ModifierKeys.Ctrl : 0) | ((e.KeyState & alt) != 0 ? MicroSugar.Mxui.Input.ModifierKeys.Alt : 0);
        // Copy, Move and Link have the same values in both enumerations.
        var allowed = (MicroSugar.Mxui.Input.DragEffect)(int)(e.AllowedEffect & (DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link));
        return (DragDropEffects)(int)DragDrop.RouteSurface(phase, s.View, s.X, s.Y, s.Text, files, ReadDragPackage(e), keys, allowed);
    }

    /// <summary>
    /// <see cref="IScreenCoordinateMapper"/> 的 WinForms 落地：
    /// <b>屏幕坐标 → 本窗口客户区本地坐标（逻辑像素）</b>。
    ///
    /// <para>
    /// <b>为什么落在窗口这一层就够</b>：<see cref="IView.LayoutRect"/> 是"相对父容器的位置"，
    /// 所以从任意视图沿 <c>Parent</c> 累加到窗口，得到的就是"该视图相对窗口客户区原点"的偏移 ——
    /// Core 的 <c>PointerPosition.ToLocal</c> 负责这段累加，本方法只需要回答"客户区原点在哪"。
    /// 于是在窗口 handler 上实现一次，覆盖整棵视觉树，不必每个 handler 都实现。
    /// </para>
    ///
    /// <para>
    /// <b>两步换算，缺一不可</b>：
    /// <list type="number">
    /// <item><c>PointToClient</c> 做屏幕 → 客户区。入参是<b>物理像素</b> ——
    /// 与 <see cref="PointerMonitorProvider.Poll"/> 的 <c>Cursor.Position</c> 同空间，
    /// 所以能直接喂进去，这正是"入参坐标系 = Poll 的坐标系"那条约定的兑现。</item>
    /// <item><c>Dpi.ToLogical</c> 做物理 → 逻辑。这一步<b>不能省</b>：
    /// Core 的 <see cref="IView.LayoutRect"/> 是逻辑像素，残差减法也是按逻辑像素做的，
    /// 交一个物理像素回去会让 150% 缩放下的结果整体偏大 1.5 倍。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>不做"减去窗口外框原点"的近似</b>：<c>Form.Left/Top</c> 是<b>外框</b>原点，
    /// 与客户区差了标题栏 + 边框，那个差值随主题而变，Core 无从知道。
    /// <c>PointToClient</c> 直接给正确答案，这正是本能力必须由平台实现的原因
    /// （见 <see cref="IScreenCoordinateMapper"/> 的接口注释）。
    /// </para>
    ///
    /// <para>
    /// 窗口还没创建 / 已销毁时返回 <c>null</c>（不抛、不用 (0,0) 冒充）。
    /// </para>
    /// </summary>
    public Point? ScreenToLocal(double screenX, double screenY)
    {
        var form = PlatformView?.View;
        if (form is null || form.IsDisposed) return null;

        // 物理像素的屏幕坐标 → 客户区坐标（同样是物理像素）。
        var client = form.PointToClient(new WinFormsPoint(
            (int)Math.Round(screenX, MidpointRounding.AwayFromZero),
            (int)Math.Round(screenY, MidpointRounding.AwayFromZero)));

        // 物理 → 逻辑：返回值必须是 DIP（见上面的"两步换算"）。
        return new Point(Dpi.ToLogical(form, client.X), Dpi.ToLogical(form, client.Y));
    }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 WinForms 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 窗口是<b>顶层表面</b>：它的内容被 Win32 裁在窗口客户区之内，八平台一致。
    /// <c>true</c> 是既成事实；<c>false</c>（让内容画到窗口之外）在本平台不可能。
    /// </para>
    ///
    /// <para>
    /// <b>声明本接口只为把结论写成有据可查的</b>：<c>ClipToBounds</c> 在窗口上不构成可配置项，
    /// 与 <see cref="PanelHandler"/> 在 WinForms / GTK3 上的"如实声明 + 如实降级"同一姿态。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：窗口内容被 Win32 裁在客户区之内，false 无任何表达路径。
    }

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindow.Owner)] = MapOwner,
        [nameof(IWindow.Content)] = MapContent,
        [nameof(IWindow.X)] = MapX,
        [nameof(IWindow.Y)] = MapY,
        [nameof(IWindow.Width)] = MapWidth,
        [nameof(IWindow.Height)] = MapHeight,
        // P0
        [nameof(IWindow.WindowState)] = MapWindowState,
        [nameof(IWindow.TopMost)] = MapTopMost,
        [nameof(IWindowActivationPolicy.CanActivate)] = MapCanActivate,
        [nameof(IWindow.ShowInTaskbar)] = MapShowInTaskbar,
        [nameof(IWindow.Icon)] = MapIcon,
        [nameof(IWindow.MinWidth)] = MapMinSize,
        [nameof(IWindow.MinHeight)] = MapMinSize,
        [nameof(IWindow.MaxWidth)] = MapMaxSize,
        [nameof(IWindow.MaxHeight)] = MapMaxSize,
        // P1
        [nameof(IWindow.ResizeMode)] = MapResizeMode,
        [nameof(IWindow.WindowStyle)] = MapWindowStyle,
        [nameof(IWindow.Opacity)] = MapOpacity,
        [nameof(IWindow.StartPosition)] = MapStartPosition,
        // P2 Core
        [nameof(IWindow.ControlBox)] = MapControlBox,
        [nameof(IWindow.MaximizeBox)] = MapMaximizeBox,
        [nameof(IWindow.MinimizeBox)] = MapMinimizeBox,
        // 背景已收敛到 IView.Background，由全局 ViewMapper 分发，不再在这里注册。
        [nameof(IWindow.Backdrop)] = MapBackdrop,
        [nameof(IWindow.NativeMenu)] = MapNativeMenu,
        // 桌面挂件骨架 ①：输入命中。与 Backdrop / Opacity 的视觉语义严格正交
        // （见 IWindow.IsInputTransparent 的注释），由宿主维护输入样式和有效的 Alpha 来源。
        [nameof(IWindow.IsInputTransparent)] = MapInputTransparent,
        [nameof(IWindow.InputRegion)] = MapInputRegion,
        // 窗口形状 ①：圆角。走 DWM 合成圆角（Win11），半径被系统量化（见 DwmApiInterop）。
        [nameof(IWindow.CornerRadius)] = MapCornerRadius,
        ["CornerPreference"] = MapCornerRadius, // IWindowCornerPreference
        // 窗口形状 ②：自由形状。并集轮廓 → SetWindowRgn，视觉与输入一起裁（全版本）。
        [nameof(IWindow.Shape)] = MapShape,
        // 自定义标题栏（模型 B）。排在 Content 之后：装配时要把已挂上的内容根搬进
        // 包裹层的 row1，所以 Content 必须已经跑过（与 WinUI 的依赖同源，见 ApplyTitleBar）。
        [nameof(IWindow.TitleBarContent)] = MapTitleBarContent,
        [nameof(IWindowTitleBarVisibility.TitleBarVisibility)] = MapTitleBarOptions,
        [nameof(IWindow.RequestedTitleBarHeight)] = MapTitleBarOptions,
        [nameof(IWindow.CaptionButtonsArea)] = MapTitleBarOptions,
        [nameof(IWindow.CaptionButtonsMargin)] = MapTitleBarOptions,
        [nameof(IWindow.VisibleCaptionButtons)] = MapTitleBarOptions,
        [nameof(IWindow.EnabledCaptionButtons)] = MapTitleBarOptions,
        [nameof(IWindow.CaptionButtonMode)] = MapTitleBarOptions,
        [nameof(IWindow.IsFullScreen)] = MapFullScreen,
        [nameof(IWindow.TitleBarLayoutMode)] = MapTitleBarLayoutMode,
    };

    public static ICommandMapper<IWindow, IWindowHandler> WindowCommandMapper = new CommandMapper<IWindow, IWindowHandler>(ViewHandler.ViewCommandMapper)
    {
        [WindowMoveRequest.Command] = MapBeginMove,
        [TrayCommands.RefreshMenu] = MapRefreshNativeMenu,
        [WindowPresentationRecoveryRequest.Command] = static (h, _, args) =>
        {
            if (args is WindowPresentationRecoveryRequest request && h.PlatformView?.View is BufferedForm form)
            { form.RecoverPresentation(); request.TrySetResult(true); }
        },
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [WindowChromeRequest.Command] = static (handler, view, args) =>
        {
            if (args is WindowChromeRequest request && handler.PlatformView?.View is Form form)
                PlatformInput.WindowsWindowChrome.Handle(form.Handle, view, request, Dpi.Scale(form));
        },
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        [nameof(IWindow.Activate)] = MapActivate,
        [nameof(IWindow.Close)] = MapClose,
        [nameof(IWindow.Show)] = MapShow,
        [nameof(IWindow.Hide)] = MapHide,
        [nameof(IWindow.IsBackdropSupported)] = MapIsBackdropSupported,
        [nameof(IWindow.IsShapeSupported)] = MapIsShapeSupported,
        [nameof(IWindow.IsTitleBarCustomSupported)] = MapIsTitleBarCustomSupported,
        // 屏幕：**只剩这一条** —— 枚举 / 点查询 / 变化通知都是操作系统级能力，
        // 挂在 Display 的静态面上（由 DisplayProvider 注册），不经这条通道。
        // 落地细节（单位换算、每块屏的 DPI 怎么取）见 Displays.cs。
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = MapInputPaneEnvironment,
        [WindowInputBlockRequest.Command] = MapInputBlock,
    };

    static void MapWindowCapabilities(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowCapabilitiesRequest request) return;
        var features = WindowFeatures.FullScreen | WindowFeatures.TitleBarOverlay | WindowFeatures.CustomTitleBar | WindowFeatures.DragMove | WindowFeatures.Resize |
            WindowFeatures.SystemMenu | WindowFeatures.WholeWindowInputTransparency | WindowFeatures.InputRegion | WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion;
        if (v.IsBackdropSupported(WindowBackdropKind.Transparent)) features |= WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces;
        if (v.IsShapeSupported(WindowShapeKind.Region)) features |= WindowFeatures.ShapeRegion;
        if (v.IsShapeSupported(WindowShapeKind.RoundedCorners)) features |= WindowFeatures.RoundedCorners;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) features |= WindowFeatures.SnapLayouts;
        request.TrySetResult(new("WinForms", features, WindowCaptionButtons.All,
            transparencyRequiresBorderless: true, inputRegionRequiresGpu: false, inputRegionRequiresTransparency: true,
            notes: "Independent input regions retain separate software-bitmap and GPU presentation paths."));
    }

    private readonly PlatformInput.WindowsInputBlock _inputBlock = new();

    static void MapInputBlock(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowInputBlockRequest request || h is not WindowHandler handler) return;
        var form = handler.PlatformView?.View;
        handler._inputBlock.Apply(form is { IsHandleCreated: true, IsDisposed: false } ? form.Handle : 0, request.BlockedBy);
    }

    static void MapBeginMove(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowMoveRequest request || h.PlatformView?.View is not Form form || !form.Visible) return;
        request.TrySetResult(true);
        WinRegionInterop.BeginMove(form.Handle);
    }

    protected override PlatformView<Form> CreatePlatformElement()
    {
        if (MxuiApplication.IsInitialized) NativeApplicationAppearance.ApplyInitialTheme(MxuiApplication.SharedApplication);
        // 用 BufferedForm 而不是裸 Form：窗口的客户区渐变要靠自绘（见 OnFormPaint），
        // 而自绘要开双缓冲与"尺寸变化就重绘"，这两个开关都是 protected。
        var form = new BufferedForm();

        // 显式关掉 WinForms 的自动缩放（2026-09-15 定案）。
        //
        // 本框架所有尺寸都由 Core 布局算好后经 SetFrame 下发，平台侧不该再自己缩放一遍 ——
        // 那是两个布局权威，必然打架。**这正是 Dpi 那层换算成立的前提**：
        // 只有 WinForms 不再缩放子控件树，"逻辑 → 物理"才只有一个执行者（见 Dpi 的类注释）。
        //
        // ⚠️ 这条注释原先写的依据是「实测 AutoScaleDimensions 是 {0,0}，自动缩放本就失效」——
        // 那个测量是在**进程还处于 DpiUnaware** 时做的（见 ApplicationLifeCycle 的说明），
        // 一旦 DPI 感知模式真正生效，就不再成立。之所以从"恰好失效"升级成**显式约定**，
        // 就是为了不再依赖这种巧合：日后无论 AutoScaleDimensions 算出什么，
        // 布局都不会突然变成两套。
        form.AutoScaleMode = AutoScaleMode.None;

        // 抓在任何人写 BackColor 之前 —— 它是"透明/半透明填充"的预合成基色。
        _defaultBackColor = form.BackColor;

        return new PlatformView<Form>(form, form.Handle, form.Dispose);
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<Form> platformView)
    {
        if (virtualView is null || platformView is null) return;
        var form = platformView.View;
        if (form is null) return;

        form.Load += Form_Load;
        // 「平台就绪」（契约见 IPlatformInitialized）走 Form.Shown 而不是 Form.Load：
        // Load 发生在窗体还**没显示**、客户区尺寸未定的时刻，而 Shown 是首次显示之后 ——
        // 这一刻句柄树已建好、布局已走过一趟，平台才答得出固有尺寸。
        // ⚠️ 只报就绪、**不碰 OnShown** —— 下面注释里那个"与 VisibleChanged 重复"的坑
        // 只在两边都调 OnShown 时才成立，这里不调，所以不会重现。
        form.Shown += Form_Shown;
        form.SizeChanged += Form_SizeChanged;
        form.HandleDestroyed += Form_HandleDestroyed;
        form.HandleCreated += Form_HandleCreated;
        form.FormClosing += Form_FormClosing;
        form.FormClosed += Form_FormClosed;
        form.Activated += Form_Activated;
        form.Deactivate += Form_Deactivate;
        form.LocationChanged += Form_LocationChanged;
        // 不再单独订阅 Form.Shown —— 它与 VisibleChanged 在首次显示时会同时触发，
        // 两边都调 OnShown 会让订阅方在首次显示时收到两次事件。VisibleChanged
        // 本身已经覆盖首次显示与之后的每一次 Show()/Hide() 循环，单独一路足够。
        form.VisibleChanged += Form_VisibleChanged;
        form.ClientSizeChanged += Form_ClientSizeChanged;
        // 密度变化 → 通知 Core 按新密度重放布局（本桥唯一需要补的一件事，
        // 窗口尺寸/字体由 WinForms 自己处理，见 Form_DpiChanged）。
        form.DpiChanged += Form_DpiChanged;

        // 键盘（B 通道）：用消息过滤器而不是 form.KeyDown / KeyPreview。
        //
        // 为什么不用 KeyPreview：WinForms 里每个控件都是真 HWND，按键消息先送到**被聚焦的
        // 那个子控件**；KeyPreview 只是让 Form 在该控件的 PreProcessMessage 里"插队"看一眼，
        // 而且 Tab / 方向键 / Enter / Esc 被 WinForms 当作 **dialog key** 由
        // ProcessDialogKey 处理（焦点在窗口自己身上时甚至不走 KeyDown 事件路径）——
        // 于是"窗口能收到哪些键"变成"取决于焦点落在哪类控件上"的猜谜。
        // 消息过滤器在消息泵取到消息之后、派发给任何 HWND 之前看到 WM_KEY*，
        // 一次不漏、且返回 true 就是真正吃掉（含 WM_CHAR 与 dialog key 的后续处理）。
        Application.AddMessageFilter(this);

        // 注：屏幕变化（插拔 / 分辨率 / 缩放）**不在这里订阅** ——
        // 那是进程级事件（挂在 IMxuiApplication.Displays 上），由 DisplayProvider 统一监听，
        // 不再每窗口一份（也就不再有"哪个窗口先收到广播就由它代表进程"这种不确定）。
        // 与 Form_DpiChanged 的分工不变：那个管"**本窗口的密度**变了要重排"，
        // 屏幕变化只管"**屏幕世界**变了，想知道的话去重查"。

        // OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件）：宿主注册了 UseDragDrop 才接线 ——
        // 未注册完全不碰 OLE（应用内拖拽是纯 Core 合成，不经过这里）。
        // 注册在 Form 上：OLE 的拖放目标是"最近注册的祖先"——子控件没注册时自然落到窗口，
        // 事件里给的是屏幕坐标，经 ScreenToLocal 转根视图本地坐标后喂回 Core。
        if (MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)
        {
            form.AllowDrop = true;
            form.DragEnter += Form_DragEnter;
            form.DragOver += Form_DragOver;
            form.DragLeave += Form_DragLeave;
            form.DragDrop += Form_DragDrop;
        }
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<Form> platformView)
    {
        _inputPaneEnvironment?.Dispose(); _inputPaneEnvironment = null;
        _captionInteraction?.Dispose(); _captionInteraction = null;
        _inputBlock.Detach();
        // 消息过滤器先摘，且**放在守卫之前** ——
        // 它是进程级注册、只持有 handler 引用（不碰原生控件），所以"平台视图取不到"
        // 不该把撤销一起带走：留着会让 handler 被复用到下一个窗口时收到两个窗口的消息。
        Application.RemoveMessageFilter(this);

        if (platformView?.View is BufferedForm inputForm) inputForm.DetachInputRegion();

        if (virtualView is null || platformView is null) return;
        var form = platformView.View;
        if (form is null) return;

        form.Load -= Form_Load;
        form.Shown -= Form_Shown;
        form.SizeChanged -= Form_SizeChanged;
        form.DpiChanged -= Form_DpiChanged;
        form.HandleDestroyed -= Form_HandleDestroyed;
        form.HandleCreated -= Form_HandleCreated;
        form.FormClosing -= Form_FormClosing;
        form.FormClosed -= Form_FormClosed;
        form.Activated -= Form_Activated;
        form.Deactivate -= Form_Deactivate;
        form.LocationChanged -= Form_LocationChanged;
        form.VisibleChanged -= Form_VisibleChanged;
        _formClosed = false;
        _platformInitializedRaised = false;
        form.ClientSizeChanged -= Form_ClientSizeChanged;
        // 拖放（接收侧）：撤销对未订阅的事件做 -= 是无害的，不必为接线与否分叉。
        form.DragEnter -= Form_DragEnter;
        form.DragOver -= Form_DragOver;
        form.DragLeave -= Form_DragLeave;
        form.DragDrop -= Form_DragDrop;

        // 先摘重绘回调再放手：窗口对象可能被复用，留着回调会让它继续按上一轮的画笔重绘。
        DetachPaint(form);

        // 自定义标题栏的包裹状态一并拆除：handler 可能被复用（SetVirtualView 到新窗口），
        // 留着旧包裹根会让下一次 MapContent 把内容塞进已废弃的 row1（与 WinUI/macOS
        // 的 Disconnect 清理同一条职责）。restoreContent: false = 窗口要没了，
        // 用户根不还回 Form（还回去也没意义，且 Controls 可能已在销毁路径上）。
        DetachTitleBar(form, restoreContent: false);
        _fullScreenTransition?.Dispose(); _fullScreenTransition = null;
        _fullScreen = _fullScreenApplying = false;
        _fullScreenRestoreBounds = default; _windowedNativeStyle = 0;

        // 原生档的背景图也是"上一轮的画笔"，只是由 Form 自己画 —— 一并撤下。
        if (form.BackgroundImage is not null) form.BackgroundImage = null;

        // 解出来的位图由 Handler 持有，放掉它（一张 32bpp 图并不小）。
        _image.Dispose();

        // Form.Dispose 不负责释放赋给 Icon 的图标；先从 Form 摘下，再释放自己的句柄。
        if (_mappedIcon is { } icon)
        {
            if (!form.IsDisposed && ReferenceEquals(form.Icon, icon)) form.Icon = null;
            _mappedIcon = null;
            icon.Dispose();
        }

        _background = null;
    }

    // —— 键盘（B 通道）：窗口级按键 → Core 路由 ——
    //
    // 职责边界（与八个桥一致）：桥只做两件事 —— ①把原生按键**原样**报给
    // IWindow.OnKeyDown / OnKeyUp（不解析焦点、不做快捷键匹配）；
    // ②按 Core 的裁决处理后续（e.Handled 为 true 就把这次按键从系统里吃掉）。
    // 焦点视图 → 冒泡 → 窗口级、Tab 遍历，全部在 Core 里完成。

    const int WM_KEYDOWN = 0x0100;
    const int WM_KEYUP = 0x0101;
    const int WM_SYSKEYDOWN = 0x0104;
    const int WM_SYSKEYUP = 0x0105;

    /// <summary>自动重复的标志：lParam 第 30 位（Win32 原文）。</summary>
    const int RepeatBit = 1 << 30;

    /// <summary>
    /// 见 <see cref="IMessageFilter"/>。为什么用消息过滤器而不是 <c>Form.KeyDown</c>，
    /// 见 <see cref="ConnectHandler"/> 里的说明。
    /// </summary>
    public bool PreFilterMessage(ref Message m)
    {
        var isDown = m.Msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        if (!isDown && m.Msg is not (WM_KEYUP or WM_SYSKEYUP)) return false;

        // 只处理属于本窗口的按键：过滤器是**进程级**注册的，多窗口时每个 handler
        // 都会看到全部消息，不筛就会让 A 窗口的按键同时进 B 窗口的路由。
        var form = PlatformView?.View;
        if (form is null || !BelongsTo(form, m.HWnd)) return false;

        var virtualView = VirtualView;
        if (virtualView is null) return false;

        var key = KeyMap.ToKey((int)m.WParam);
        // 框架没建模的键（IME 专用键、厂商自定义键…）：既不报给 Core（不猜），
        // 也不拦截（系统按原样处理）—— 与 KeyEventArgs.Key 的"译不出报 None"同一条立场。
        if (key == Input.Key.None) return false;

        var e = new KeyEventArgs(key, CurrentModifiers(), isDown && IsRepeat(m.LParam));
        if (isDown) virtualView.OnKeyDown(e);
        else virtualView.OnKeyUp(e);

        // true = 消息不再派发：连 WM_CHAR 与 WinForms 的 dialog key 处理一起没了。
        // 这正是 KeyEventArgs.Handled 的语义（应用说要拦，就把这次按键从平台侧吃掉）。
        return e.Handled;
    }

    /// <summary>lParam 第 30 位 = "这一条是按住不放的重复"。WinForms 的
    /// <c>KeyEventArgs</c> 不暴露它，但 Core 的 <c>KeyEventArgs.IsRepeat</c> 要。</summary>
    static bool IsRepeat(nint lParam) => ((long)lParam & RepeatBit) != 0;

    /// <summary>
    /// 键消息的目标是不是本窗口（含它的子控件）。
    ///
    /// <para>
    /// WinForms 的每个控件都有真 HWND，按键消息先送到<b>被聚焦的那个子控件</b>，
    /// 所以不能只比 Form 自己的句柄。用 <see cref="Control.FromHandle"/> 把 HWND 换回
    /// 控件，再问它的顶级控件是不是本窗口 —— 落在窗口之外（比如另开的一个非 mxui 窗体、
    /// 菜单/工具提示句柄）就如实跳过，FromHandle 对非 Control 的句柄返回 null。
    /// </para>
    /// </summary>
    static bool BelongsTo(Form form, nint hwnd)
    {
        if (hwnd == nint.Zero || form.IsDisposed || form.Disposing || !form.IsHandleCreated) return false;
        if (form.Handle == hwnd) return true;

        var control = Control.FromHandle(hwnd);
        return control is not null && ReferenceEquals(control.TopLevelControl, form);
    }

    /// <summary>
    /// 此刻按着的修饰键。读系统当前状态而不是从消息里拼 ——
    /// WM_KEY* 的 wParam 只有裸虚拟键码，修饰信息根本不在消息里；
    /// 而 <c>GetKeyState</c> 与"消息此刻的修饰状态"本来就是同一个权威。
    ///
    /// <para>
    /// Windows 上不存在 macOS 的 Cmd：Win 键<b>不</b>上报为
    /// <see cref="Input.ModifierKeys.Cmd"/>（它有自己的键位 <c>Key.LWin</c>），
    /// 这里不替用户做"在 Windows 上把 Win 当 Cmd"的隐式归一化 —— 与平台无关的
    /// 语义由应用自己决定。
    /// </para>
    /// </summary>
    static Input.ModifierKeys CurrentModifiers()
    {
        var keys = Control.ModifierKeys;
        var result = Input.ModifierKeys.None;
        if ((keys & Keys.Control) != 0) result |= Input.ModifierKeys.Ctrl;
        if ((keys & Keys.Shift) != 0) result |= Input.ModifierKeys.Shift;
        if ((keys & Keys.Alt) != 0) result |= Input.ModifierKeys.Alt;
        return result;
    }

    // —— 已有属性映射（均添加赋值前相等性检查，避免触发平台事件导致冗余往返）——
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        var title = v.Title ?? string.Empty;
        if (f.Text != title) f.Text = title;
    }
    // —— 窗口几何：逻辑 → 物理（唯一换算点在 Dpi）——
    //
    // 这五个映射与下面的 Form_ClientSizeChanged / Form_LocationChanged 是<b>互为逆运算</b>
    // 的一对：写下去的是 <c>Dpi.ToDevice</c>，读回来的是 <c>Dpi.ToLogical</c>。
    // 两边必须同时存在 —— 只改一边就会变成"每来一次事件尺寸就漂一次"的反馈环。
    // 换算之所以要取<b>窗口所在屏</b>的 DPI（而不是主屏），见 Dpi.Scale 的注释。

    static void MapX(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _fullScreen: true }) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        int x = Dpi.ToDevice(f, v.X);
        if (f.Left != x) f.Left = x;
    }
    static void MapY(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _fullScreen: true }) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        int y = Dpi.ToDevice(f, v.Y);
        if (f.Top != y) f.Top = y;
    }
    static void MapWidth(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _fullScreen: true }) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        int w = Dpi.ToDevice(f, v.Width);
        if (f.Width != w) f.Width = w;
    }
    static void MapHeight(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _fullScreen: true }) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        int hh = Dpi.ToDevice(f, v.Height);
        if (f.Height != hh) f.Height = hh;
    }
    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || h is null) return;
        var f = h.PlatformView?.View;
        if (f is null) return;
        if (v.Content?.Handler?.PlatformView?.View is not Control c) return;

        // 自定义标题栏活着时，客户区归包裹层的 row1 管 —— 内容根若还留在 Form 上，
        // 会与包裹层同层竞争（两层都铺满客户区），且 TLP 的停靠会让它盖住标题带。
        // 这里把新增/替换的内容放进包裹层的 row1（内容行），不能调 SetTitleBarContent——
        // 那个方法管的是标题带槽（row0），误调会把窗口内容塞进约 32px 高的标题条里，
        // 还会顶掉标题带原有的内容和关闭按钮。
        if (h is WindowHandler handler && handler._titleBarRoot is not null)
        {
            handler.SetWrappedContent(c);
            return;
        }

        // With a native menu bar the content lives in the body panel under the MenuStrip.
        if (h is WindowHandler { _menuBody: { } menuBody })
        {
            if (menuBody.Controls.Count != 1 || menuBody.Controls[0] != c) { menuBody.Controls.Clear(); menuBody.Controls.Add(c); }
            return;
        }
        // 内容控件树无法高效比较，直接替换
        if (f.Controls.Count != 1 || f.Controls[0] != c)
        {
            f.Controls.Clear();
            f.Controls.Add(c);
        }
    }
    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;
        // 这就是 Dpi.Scale 的同一个值 —— 本桥的"逻辑 → 物理"因子与框架查询到的
        // 显示密度必须永远一致，否则 Core 按密度算的位图/文本尺寸会与
        // 平台侧实际摆放的几何对不上。两者都从窗口的 DeviceDpi 出发，天然同源。
        // 注意 Result 必须写出：Window.GetDisplayDensity() 直接读 request.Result，
        // 未写入会抛；所以这里是 TrySetResult 而不是"拿不到就 return"。
        r.TrySetResult(h?.PlatformView?.View is Form f ? (float)Dpi.Scale(f) : 1.0f);
    }

    // —— 屏幕 ——
    // 只剩"本窗口在哪块屏"这一条（枚举 / 点查询在 Display 的静态面上，不走这里）。
    // 单位换算与"每块屏的 DPI 怎么取"都在 Displays.cs 里；这里只负责通道与写 Result。
    // TrySetResult 的兜底是"合法但不精确"的 null，而不是抛 ——
    // 与 GetDisplayDensity 的"必须写出 Result"不同，屏幕查询允许"没有"。

    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        r.TrySetResult(Displays.Current(h?.PlatformView?.View));
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null || h is WindowHandler { _fullScreen: true }) return;
        var state = v.WindowState switch
        {
            WindowState.Normal => FormWindowState.Normal,
            WindowState.Minimized => FormWindowState.Minimized,
            WindowState.Maximized => FormWindowState.Maximized,
            _ => FormWindowState.Normal
        };
        if (f.WindowState != state) f.WindowState = state;
    }
    static void MapTopMost(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        if (f is BufferedForm buffered) buffered.SetMappedTopMost(v.TopMost);
        else if (f.TopMost != v.TopMost) f.TopMost = v.TopMost;
    }
    // Takes effect immediately on a shown window: later clicks follow the current value
    // Turning it off does not deactivate an active window.
    static void MapCanActivate(IWindowHandler h, IWindow v)
    {
        if (h?.PlatformView?.View is BufferedForm { IsDisposed: false, Modal: false } buffered &&
            v is IWindowActivationPolicy policy)
            buffered.PrepareActivation(policy.CanActivate, buffered.ActivatesOnShow);
    }
    static void MapShowInTaskbar(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        if (f.ShowInTaskbar != v.ShowInTaskbar) f.ShowInTaskbar = v.ShowInTaskbar;
    }
    static void MapIcon(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        var src = v.Icon;
        if (src is null)
        {
            // 首次映射时没有自有图标；Form.Icon getter 此时返回共享默认图标。
            if (handler._mappedIcon is not { } cleared) return;
            f.Icon = null;
            handler._mappedIcon = null;
            cleared.Dispose();
            return;
        }
        Icon? replacement = null;
        try
        {
            // 先造新的、造好了再换 —— 造失败就保持原 Icon。
            // 不能反过来（先 Dispose 旧的再 new）：那样 new 抛异常时窗口就没图标了。
            if (src.ToLocalFilePath() is { } iconPath) replacement = new Icon(iconPath);
            else if (src.Bytes is not null) { using var ms = new MemoryStream(src.Bytes); replacement = new Icon(ms); }
            else if (src.Stream is not null) replacement = new Icon(src.Stream);
        }
        catch { return; } // 图标来源不可用时保持原 Icon

        if (replacement is null) return;
        var previous = handler._mappedIcon;
        try
        {
            f.Icon = replacement;
        }
        catch
        {
            // Form.Icon setter 可能在赋值后的原生更新阶段抛异常；此时仍需保持所有权。
            if (ReferenceEquals(f.Icon, replacement))
            {
                handler._mappedIcon = replacement;
                previous?.Dispose();
            }
            else replacement.Dispose();
            return;
        }
        handler._mappedIcon = replacement;
        // 仅释放之前由本 handler 创建的图标，绝不释放 WinForms 的默认图标。
        previous?.Dispose();
    }
    static void MapMinSize(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _fullScreen: true }) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        // 0 表示"不设下限"，必须原样传 0 —— 换算会把它变成 0，但绝不能替用户挑一个下限。
        var min = new WinFormsSize(
            v.MinWidth > 0 ? Dpi.ToDevice(f, v.MinWidth) : 0,
            v.MinHeight > 0 ? Dpi.ToDevice(f, v.MinHeight) : 0);
        if (f.MinimumSize != min) f.MinimumSize = min;
    }
    static void MapMaxSize(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _fullScreen: true }) return;
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        // 同上：0 = 不设上限。
        var max = new WinFormsSize(
            v.MaxWidth > 0 ? Dpi.ToDevice(f, v.MaxWidth) : 0,
            v.MaxHeight > 0 ? Dpi.ToDevice(f, v.MaxHeight) : 0);
        if (f.MaximumSize != max) f.MaximumSize = max;
    }

    // —— P1 外观 / 尺寸 / 启动位置 ——
    static void MapResizeMode(IWindowHandler h, IWindow v) => ApplyWindowChrome(h, v);
    static void MapWindowStyle(IWindowHandler h, IWindow v) => ApplyWindowChrome(h, v);
    static void ApplyWindowChrome(IWindowHandler h, IWindow v)
    {
        if (h.PlatformView?.View is not { } form || h is WindowHandler { _fullScreen: true }) return;
        // Both mappings derive the same result. ResizeMode must never restore a
        // dialog border after WindowStyle.None, regardless of property update order.
        var canResize = v.ResizeMode == ResizeMode.CanResize;
        var border = v.WindowStyle switch
        {
            WindowStyle.None => WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible ? (canResize ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog) : FormBorderStyle.None,
            WindowStyle.Single => FormBorderStyle.FixedSingle,
            WindowStyle.Dialog => FormBorderStyle.FixedDialog,
            WindowStyle.ToolWindow => canResize ? FormBorderStyle.SizableToolWindow : FormBorderStyle.FixedToolWindow,
            _ => canResize ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog
        };
        if (h is WindowHandler { _titleBarRoot: not null }) border = FormBorderStyle.None;
        if (form.FormBorderStyle != border) form.FormBorderStyle = border;
        form.MaximizeBox = canResize && v.MaximizeBox;
        form.MinimizeBox = v.ResizeMode != ResizeMode.NoResize && v.MinimizeBox;
    }
    /// <summary>Uniform opacity on ordinary windows; source alpha times uniform opacity
    /// on transparent full-client drawing windows. Never mix SetLayeredWindowAttributes
    /// with UpdateLayeredWindow for the same active presentation.</summary>
    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        if (f is BufferedForm alphaForm)
        {
            var wasPerPixel = alphaForm.HasAlphaPresentation;
            alphaForm.SetPerPixelAlpha(v.Backdrop == WindowBackdropKind.Transparent, v.Opacity);
            if (alphaForm.HasAlphaPresentation || alphaForm.UsesGpuComposition || alphaForm.UsesIndependentSoftwareInput) return;
            if (wasPerPixel)
            {
                // Reset WinForms' cached uniform-opacity state before restoring it.
                f.Opacity = 1;
                f.AllowTransparency = false;
            }
        }
        var op = v.Opacity;
        if (op < 0.0) op = 0.0;
        if (op > 1.0) op = 1.0;

        // 需要半透明：先把开关打开，再写值 —— 顺序反了就是"分层但没 alpha"的全透窗口。
        if (op < 1.0 && !f.AllowTransparency) f.AllowTransparency = true;

        if (Math.Abs(f.Opacity - op) > 1e-6) f.Opacity = op;

        // 不需要半透明：先写 1.0（WinForms 自己撤掉 WS_EX_LAYERED），再把开关收回去。
        if (op >= 1.0 && f.AllowTransparency) f.AllowTransparency = false;
        if (f is BufferedForm inputForm) inputForm.ApplyInputTransparent();
    }
    static void MapStartPosition(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        var pos = v.StartPosition switch
        {
            StartPosition.Manual => FormStartPosition.Manual,
            StartPosition.CenterScreen => FormStartPosition.CenterScreen,
            StartPosition.CenterParent => FormStartPosition.CenterParent,
            _ => FormStartPosition.Manual
        };
        if (f.StartPosition != pos) f.StartPosition = pos;
    }

    // —— P2 Core：控制按钮 + 近似属性 ——
    static void MapControlBox(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;

        // 自定义标题栏活着时，"控制按钮区"落到无边框窗口的自绘按钮上 ——
        // 原生 ControlBox 开关会把整个系统菜单一起关掉，那不是我们要的粒度。
        if (h is WindowHandler handler && handler._titleBarRoot is not null)
        {
            handler.ApplyTitleBarButtons(f, v);
            return;
        }

        if (f.ControlBox != v.ControlBox) f.ControlBox = v.ControlBox;
    }
    static void MapMaximizeBox(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;

        if (h is WindowHandler handler && handler._titleBarRoot is not null)
        {
            handler.ApplyTitleBarButtons(f, v);
            return;
        }

        var enabled = v.ResizeMode == ResizeMode.CanResize && v.MaximizeBox;
        if (f.MaximizeBox != enabled) f.MaximizeBox = enabled;
    }
    static void MapMinimizeBox(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;

        if (h is WindowHandler handler && handler._titleBarRoot is not null)
        {
            handler.ApplyTitleBarButtons(f, v);
            return;
        }

        var enabled = v.ResizeMode != ResizeMode.NoResize && v.MinimizeBox;
        if (f.MinimizeBox != enabled) f.MinimizeBox = enabled;
    }

    // —— 命令映射 ——
    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        if (h?.PlatformView?.View is { } form && (form.Modal || v is not IWindowActivationPolicy { CanActivate: false }))
            form.Activate();
    }
    static void MapClose(IWindowHandler h, IWindow v, object? _) => h?.PlatformView?.View?.Close();
    bool INativeWindowOwner.HasNativeOwner => PlatformView?.View?.Owner is not null;
    static void MapOwner(IWindowHandler handler, IWindow view)
    {
        if (handler.PlatformView?.View is not Form form || form.IsDisposed) return;
        if (view.Owner is not null && NativeWindowOwnership.GetOwner(view) is null) return; // Invalid cycles remain a Core lifecycle concern.
        var owner = (view.Owner?.Handler?.PlatformView as PlatformView<Form>)?.View;
        if (owner is { IsDisposed: true }) owner = null;
        if (!ReferenceEquals(form.Owner, owner)) form.Owner = owner;
    }
    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        if (h?.PlatformView?.View is not { IsDisposed: false } form) return;
        WindowLayout.PrepareFirstShow(v);
        if (form.IsDisposed || !ReferenceEquals(h.PlatformView?.View, form) || form.Visible) return;
        if (form is BufferedForm buffered && v is IWindowActivationPolicy window)
            buffered.PrepareActivation(window.CanActivate, window.ShowActivated);
        form.Show();
    }
    static void MapHide(IWindowHandler h, IWindow v, object? _) => h?.PlatformView?.View?.Hide();

    // —— 事件触发 ——
    void Form_SizeChanged(object? s, EventArgs e)
    {
        // 平台端窗口状态变化（最大化/最小化/还原）回写到 VirtualView
        if (s is Form f && VirtualView is not null && !_fullScreenApplying && !_fullScreen)
        {
            VirtualView.WindowState = f.WindowState switch
            {
                FormWindowState.Normal => WindowState.Normal,
                FormWindowState.Minimized => WindowState.Minimized,
                FormWindowState.Maximized => WindowState.Maximized,
                _ => WindowState.Normal
            };
        }
        VirtualView?.OnSizeChanged();

        // 窗口 region 不随窗口缩放（SetWindowRgn 的几何是窗口坐标下的绝对值），
        // 尺寸一变必须按新 ClientSize 重建 —— 与 GTK3 的 SizeAllocated 重放同一条规则。
        // 没设 Shape 时 ApplyWindowShape 直接走撤下分支被 _regionApplied 挡住，零成本。
        ApplyWindowShape();

        // 自定义标题栏的让位量随窗口宽度变（系统按钮贴右缘），高度随 DPI 变 ——
        // 尺寸一变就刷新一次。未启用时 RefreshTitleBarOnLayout 首行即返回。
        RefreshTitleBarOnLayout();
    }
    void Form_Load(object? s, EventArgs e) => VirtualView?.OnLoaded();

    // 「平台就绪」只报一次（契约见 IPlatformInitialized）—— Form.Shown 在 Hide()/Show()
    // 循环里会重复触发，所以要护栏。
    bool _platformInitializedRaised;

    void Form_Shown(object? s, EventArgs e) => ReportPlatformInitialized();

    /// <summary>
    /// 上报一次「平台就绪」：**先让 Core 重测、再报** —— 顺序是契约的一半
    ///（<c>InvalidateMeasure()</c> 会当场跑完一整趟布局，所以处理器里读到的
    /// <c>DesiredSize</c> / <c>LayoutRect</c> 已是新值；先报后测等于事件白报）。
    /// </summary>
    void ReportPlatformInitialized()
    {
        if (_platformInitializedRaised) return;
        _platformInitializedRaised = true;

        VirtualView?.InvalidateMeasure();
        VirtualView?.OnPlatformInitialized();
    }

    // 句柄重建（改 ShowInTaskbar / FormBorderStyle / ResizeMode，或启用自定义标题栏）
    // 会先 HandleDestroyed 再 HandleCreated，中间窗口本身仍在正常运行 —— 不是真的关闭。
    // OnUnloaded 应该只在窗口真的没了的时候触发一次；用 _formClosed 区分：
    // 只有先经过 Form_FormClosed（真正关闭）才允许 HandleDestroyed 转发成 OnUnloaded。
    bool _formClosed;

    void Form_HandleDestroyed(object? s, EventArgs e)
    {
        _captionInteraction?.Dispose(); _captionInteraction = null;
        if (_formClosed) VirtualView?.OnUnloaded();
    }
    void Form_HandleCreated(object? s, EventArgs e)
    {
        // 句柄重建（改 ShowInTaskbar / FormBorderStyle 都会）会同时丢掉 DWM 圆角
        // 与窗口 region —— 两个形状能力都在这里重放。
        ApplyCornerPreference();
        ApplyWindowShape();
        UpdateCaptionInteraction();
        if (s is Form form) _inputBlock.Reapply(form.Handle);
    }
    void Form_FormClosing(object? s, FormClosingEventArgs e)
    {
        if (VirtualView is null) return;
        var a = new WindowClosingEventArgs(isCancelable: true);
        VirtualView.OnClosing(a);
        if (a.Cancel) e.Cancel = true;
    }
    void Form_FormClosed(object? s, FormClosedEventArgs e)
    {
        _formClosed = true;
        _inputBlock.Detach();
        // The closed window may remain referenced by application code. Native input no longer belongs to it.
        Application.RemoveMessageFilter(this);
        VirtualView?.OnClosed(EventArgs.Empty);
    }
    void Form_Activated(object? s, EventArgs e) => VirtualView?.OnActivated(EventArgs.Empty);
    void Form_Deactivate(object? s, EventArgs e) => VirtualView?.OnDeactivated(EventArgs.Empty);
    void Form_LocationChanged(object? s, EventArgs e)
    {
        // 平台端窗口位置变化回写到 VirtualView。窗口的 Left/Top 是<b>物理</b>像素
        // （桌面坐标系），而 Core 的 X/Y 是逻辑值 —— 必须换算，
        // 否则 150% 下窗口搬到 (300,300) 会被 Core 记成 (300,300) 逻辑，
        // 再有任何一次"写回窗口位置"就会把窗口拽到 450 物理像素处，越搬越偏。
        if (s is Form f && VirtualView is not null && !_fullScreenApplying && !_fullScreen)
        {
            VirtualView.X = Dpi.ToLogical(f, f.Left);
            VirtualView.Y = Dpi.ToLogical(f, f.Top);
        }
        VirtualView?.OnLocationChanged(EventArgs.Empty);
    }
    void Form_VisibleChanged(object? s, EventArgs e)
    {
        if (VirtualView is null || s is not Form f) return;
        // ShowWindow dispatches messages; a window closed in there still reports VisibleChanged when the call returns.
        if (f.IsDisposed) return;
        if (f.Visible) VirtualView.OnShown(EventArgs.Empty);
        else VirtualView.OnHidden(EventArgs.Empty);
    }

    /// <summary>
    /// DPI 变化（跨屏拖动 / 运行中改系统缩放）：通知 Core <b>按新密度重放一趟布局</b>。
    ///
    /// <para>
    /// <b>这个处理器<b>不</b>负责改窗口尺寸 —— 那是 WinForms 自己的事</b>（2026-09-15 实测纠正）。
    /// 先前这里有一段"把窗口设成 OS 建议矩形"的代码，理由是"WinForms 在 <c>AutoScaleMode.None</c>
    /// 下不会代劳"。读 <c>ContainerControl.ScaleContainerForDpi</c> 的真源码后确认该理由<b>是错的</b>：
    /// 它无条件地做 <c>SetWindowPos(this, HWND_TOP, suggestedRectangle…)</c>，
    /// 并且随后还会 <c>GetScaledFont</c> + 换算 <c>MinimumSize</c>/<c>MaximumSize</c>，
    /// 与 <c>AutoScaleMode</c> 无关。所以框架再改一次尺寸纯属重复劳动，
    /// 而且本处理器<b>早于</b> WinForms 应用矩形与字体（<c>Form.OnDpiChanged</c> 先调事件、
    /// 再调 <c>ScaleContainerForDpi</c>），同步动手必然拿旧的窗口尺寸与旧字体算一遍。
    /// </para>
    ///
    /// <para>
    /// <b>真正必须由框架补上的是"重放布局"</b>：WinForms 会把窗口物理尺寸按新 DPI 缩放，
    /// 而 OS 的建议矩形是<b>为"逻辑尺寸不变"而算的</b> —— 于是 Core 收到的逻辑客户区
    /// 与上一趟<b>逐位相同</b>：<c>SetValue</c> 的相等短路吃掉失效，
    /// <c>Arrange</c> 又因槽位没变而早退，子控件就停在<b>旧密度的物理帧</b>上。
    /// 症状：改缩放后窗口变了而按钮大小没跟着变，降缩放时按钮溢出被裁。
    /// 详见 <c>IView.InvalidateLayoutForDensityChange</c>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么要 <c>BeginInvoke</c></b>：必须等 WinForms 把建议矩形与字体都落定。
    /// 事件处理器此刻还跑在 <c>ScaleContainerForDpi</c> <b>之前</b>，同步重放会用旧尺寸、
    /// 旧字体算一遍，白跑且可能算歪。
    /// </para>
    /// </summary>
    void Form_DpiChanged(object? s, DpiChangedEventArgs e)
    {
        if (s is not Form f) return;
        if (e.DeviceDpiNew == e.DeviceDpiOld) return;

        var target = VirtualView;
        if (target is null) return;

        f.BeginInvoke((Action)(() =>
        {
            if (f.IsDisposed) return;
            target.InvalidateLayoutForDensityChange();

            // —— 顺带把 Min/Max 尺寸按 Core 的逻辑值重新断言一次 ——
            //
            // WinForms 在 <c>ScaleContainerForDpi</c> 中按建议矩形与旧尺寸的比值
            // 缩放 Min/Max；本桥的约束却是 Core 逻辑值 × 当前 DPI（见 MapMinSize）。
            // BufferedForm 已让 Windows 线性计算跨屏建议矩形，但整数舍入、窗口
            // 被屏幕工作区约束等情况仍可能令两种计算有差异。这里按 Core 的值
            // 重新下发，避免多次跨屏后约束尺寸漂移。
            //
            // 未设过 Min/Max 时这会写回 (0,0)，与默认值相等 → 内部相等检查直接跳过，无副作用。
            var self = (IViewHandler)this;
            WindowMapper.UpdateProperty(self, target, nameof(MxuiWindow.MinWidth));
            WindowMapper.UpdateProperty(self, target, nameof(MxuiWindow.MinHeight));
            WindowMapper.UpdateProperty(self, target, nameof(MxuiWindow.MaxWidth));
            WindowMapper.UpdateProperty(self, target, nameof(MxuiWindow.MaxHeight));
        }));
    }

    // 客户区尺寸变化：直接通过接口属性回写（SetValue 内部值相等检查阻止循环）
    //
    // ClientSize 是<b>物理</b>像素，而 Core 的布局是逻辑像素 —— 这里是"物理 → 逻辑"
    // 的唯一入口，也是排版正确性的地基：Core 拿到的逻辑客户区若偏大，
    // 整棵视图树（含每个子控件的 SetFrame）都会按错的尺寸排布。
    // 注意缩放因子取<b>窗口所在屏</b>：跨屏拖动时 DeviceDpi 会先于本事件更新。
    void Form_ClientSizeChanged(object? s, EventArgs e)
    {
        if (s is not Form f || VirtualView is null) return;

        // 自定义标题栏激活时（TitleBarMode），WM_NCCALCSIZE 把整个窗口矩形都让给了
        // 客户区 —— ClientSize 含标题带那一行，而 Core 契约里 ClientHeight 是
        // "内容区（不含标题带）"（见 IWindow.TitleBarContent 的客户区口径）。
        // 按包裹根 row0 的实际行高扣掉，标题带与内容各归各的尺寸。
        // 未启用时 band 为 0，回写值与旧行为逐位一致。
        int band = _titleBarRoot is not null ? (int)WindowTitleBarPolicy.ContentInset(VirtualView, TitleBarBandDevice(f)) : 0;
        using (WindowLayout.BeginUpdate(VirtualView))
        {
            VirtualView.ClientWidth = Dpi.ToLogical(f, f.ClientSize.Width);
            VirtualView.ClientHeight = Dpi.ToLogical(f, Math.Max(0, f.ClientSize.Height - band - MenuBandDevice()));
        }
        VirtualView.InvalidateWindowEnvironment();
    }

    // —— 客户区底色：Background（填充语义）与 Backdrop（合成语义）的唯一出口 ——
    //
    // 背景色已收敛到 IView.Background —— 由框架侧 ViewHandler.ViewMapper 统一分发，
    // 本类通过 IBackgroundSetter 声明能力即可，不再单独注册映射键。
    // 于是"窗口设背景"与"容器设背景"走的是同一个方法。
    // 参数类型必须写成全名 —— System.Drawing 与 MicroSugar.Mxui.Media 都有 Color，
    // 本文件同时 using 了两者，裸写 Color 会 CS0104 二义。
    //
    // <b>WinForms 顶层窗口的 alpha 能力边界（实测结论，2026-09）</b>：
    // Form 不带 ControlStyles.SupportsTransparentBackColor 样式位，所以
    // <c>Form.BackColor</c> 只要 alpha &lt; 255 就抛
    // <c>ArgumentException: Control does not support transparent background colors.</c>
    // —— A=0、A=1、A=128 一律抛。而且两个常见的"补救写法"都不成立：
    // <c>AllowTransparency = true</c> 不会补上该样式位（实测样式位恒为 false）；
    // <c>Color.Empty</c> 会被直接重置回默认色（读回即 Color[Control]）。
    //
    // 容器侧完全没有这个问题：Panel / TableLayoutPanel / FlowLayoutPanel / GroupBox /
    // Button / Label / UserControl 天生带该样式位，A=0 会真的透出父色、
    // A=128 会与父色正确混合（像素采样：父红 + 子 A=0 → (255,0,0)；
    // 父红 + 子 rgba(0,0,255,128) → (127,0,128)）。
    // 所以「透明背景」在 WinForms 上的正道是<b>设在容器上</b>，而不是设在窗口上。
    //
    // 窗口侧按下列规则降级，保证「设背景永不抛异常」：
    //   A == 255    → 直写 BackColor。
    //   A == 0      → 不填充（ResetBackColor）。顶层窗口没有父窗口可借景，
    //                 "表面透明"在 Windows 上属于窗口合成问题，只能由 Backdrop 承担。
    //                 渐变里的 A==0 色标走同一条规则：预合成到窗口默认底色，
    //                 结果恰是默认底色本身 —— 与"不填充"视觉一致（见 Flatten）。
    //   0 < A < 255 → 预合成到窗口默认底色（out = src*a + base*(1-a)），<b>不是</b>丢掉 alpha。
    //                 丢 alpha 会让 rgba(0,0,0,0) 变成纯黑 —— 纯色分支里"透明"是"不画"，
    //                 渐变分支里"透明"却成了"画黑"，同一份语义两个结果（2026-09 修）。
    //                 整窗"统一半透明"是 IWindow.Opacity 的职责，不该由背景色代劳。

    /// <summary>
    /// 框架最近一次下发的背景填充。想取填充色时走
    /// <see cref="BrushExtensions.TryGetSolid"/> —— 本平台只实现纯色，
    /// 认不出的形态一律按"不填充"处理，与 <c>null</c>（不干预）走同一个分支。
    /// 缓存它是因为"窗口材质"变更时也要重算客户区底色，需要回读这个值。
    ///
    /// <para>
    /// 类型写全名：本文件同时 using 了 <c>System.Drawing</c>（WinForms 的隐式 using）
    /// 与 <c>MicroSugar.Mxui.Media</c>，两边都有 <c>Brush</c>，裸写会 CS0104 二义。
    /// 而与 <c>Color</c> 同理，<c>MicroSugar.Mxui.Media</c> 这个 using 不能省 ——
    /// <c>TryGetSolid</c> 是那个命名空间下的扩展方法。
    /// </para>
    /// </summary>
    MicroSugar.Mxui.Media.Brush? _background;

    // 平台原生的窗口默认底色 —— 所有"带 alpha 的填充"都预合成到它上面。
    //
    // 必须在<b>第一次写 BackColor 之前</b>抓（见 CreatePlatformElement）：
    // 这里要的是"平台本来会显示什么"，也就是 ResetBackColor 会恢复到的那个值。
    // 绝不能拿当前 BackColor 当基色 —— 那样每次 ApplyClientAreaFill 都会在上一次
    // 的结果上再混一次，颜色会越跑越偏（反馈环）。
    WinFormsColor _defaultBackColor = SystemColors.Control;

    // 渐变专用的"已把色标预合成到不透明基色"的那一份。为什么需要单独存一份见 ApplyClientAreaFill。
    //
    // 存两种形态各一个字段（而不是存基类再判类型）：预合成后的对象必须能被 OnFormPaint
    // 直接拿去建画笔，而两种渐变分别要调 GradientPainter 的两个重载 ——
    // 存基类反而要在绘制热路径上再判一次类型。两者只会有一个非 null。
    LinearGradientBrush? _windowGradient;
    RadialGradientBrush? _windowRadialGradient;

    // 贴图自绘档的画笔（原生档时恒为 null —— 那时由 Form 自己画，我们不插手）。
    // 与上面两个渐变字段不同，这里存的是 Brush 本身而不是"预合成过的"副本：
    // 图像没有色标可预合成，它的"透明"由 PNG 自己的 alpha 通道表达，
    // 而底色的合成在 GDI+ 的 DrawImage 里天然就是 src-over —— 不需要我们做。
    ImageBrush? _windowImage;

    // 贴图的解码 + 单条目记忆。与 PanelHandler 各持一份：两个 Handler 的生命周期
    // 各自独立，共用会让"窗口换图把容器的缓存挤掉"这种耦合变得难查。
    readonly ImagePainter _image = new();

    // 挂在 Form 上的重绘回调。只为渐变/贴图自绘而装，切回纯色时摘掉 ——
    // 留着它会让纯色窗口每帧都白跑一遍 Paint。
    PaintEventHandler? _paintHandler;

    // 本平台支持哪些形态：
    //   SolidColorBrush      → Form.BackColor（A==0 与半透明还要各自降级，见 ApplyClientAreaFill）
    //   LinearGradientBrush  → 挂 Paint 自绘 GDI+ 渐变（几何见 GradientPainter）
    //   RadialGradientBrush  → 同样挂 Paint，用 PathGradientBrush 近似（见 GradientPainter）
    //   ImageBrush           → Fill / Uniform 交给原生 BackgroundImage（零换算）；
    //                          None / UniformToFill 挂 Paint 自绘，几何见 ImagePainter
    //   其余                 → 降级为不填充
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        _background = brush;
        ApplyClientAreaFill();
    }

    /// <summary>
    /// 客户区底色的唯一出口 —— 显式背景填充与窗口材质在这里汇合。
    ///
    /// <para>
    /// <b>为什么合并成一个出口</b>：这两件事最终都只回答同一个问题
    /// 「窗口客户区要不要画底色、画什么色」。分成两处写会互相覆盖 ——
    /// 典型的坏情况是先设了白色背景、随后设材质时又把底色改回透明。
    /// </para>
    ///
    /// <para>
    /// <b>优先级</b>与 GTK 桥接保持一致：显式 <see cref="IView.Background"/>
    /// 压过 <see cref="IWindow.Backdrop"/> 的透明意图。
    /// </para>
    /// </summary>
    void ApplyClientAreaFill()
    {
        if (PlatformView?.View is not Form f) return;

        // 贴图：与渐变同为"显式填充"，同样放在最前面。它在两档原生/两档自绘之间
        // 还要再分一次路（见 ImagePainter.CanUseNativeLayout），所以收在单独的方法里。
        if (_background is ImageBrush image)
        {
            ApplyWindowImage(f, image);
            return;
        }

        // 渐变：本平台没有"一个属性就能收下渐变"的落点（Form.BackColor 只收纯色），
        // 只能挂 Paint 自绘。它在优先级上同样属于"显式填充"，所以放在最前面 ——
        // 下面的材质透明分支不会被走到。
        if (_background is LinearGradientBrush gradient)
        {
            _windowRadialGradient = null;
            _windowGradient = Flatten(gradient, _defaultBackColor);
            AttachGradientPaint(f);
            return;
        }

        if (_background is RadialGradientBrush radial)
        {
            // 与线性那条路完全对称，只是预合成后换一种画笔（见 GradientPainter 的径向重载）。
            _windowGradient = null;
            _windowRadialGradient = Flatten(radial, _defaultBackColor);
            AttachGradientPaint(f);
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：先撤掉自绘，再回到"窗口底色"这一条路。
        DetachPaint(f);

        // 上一轮可能是原生档的贴图 —— 那是 Form 自己画的，摘回调管不到，必须显式撤下。
        if (f.BackgroundImage is not null) f.BackgroundImage = null;

        var fill = _background.TryGetSolid(out var solid) ? solid : (MicroSugar.Mxui.Media.Color?)null;

        // Backdrop = Transparent 在其它七个平台上都等价于"窗口表面透明"
        // （Wasm→CSS transparent、iOS→UIColor.Clear、macOS→IsOpaque=false…），
        // 这里对齐成同一个语义入口，再走本平台的能力降级。
        //
        // 注意 `_background is null` 这个前置条件：用户显式设过 Background 时，
        // "显式填充压过材质"这条优先级就必须成立 —— 哪怕那份填充本平台画不出来
        // （比如将来的径向渐变），也不能掉头去执行材质的透明意图，否则"我明确要一个填充"
        // 会被悄悄翻译成"窗口透明"，那是两件完全不同的事。
        if (_background is null && VirtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            fill = Colors.Transparent;
        }

        if (fill is not { } c)
        {
            // null = 不干预：撤下框架设过的颜色，恢复 WinForms 的默认背景。
            // 注意与"系统默认背景色"的区别：这里是让平台自己决定，不是我们挑一个颜色。
            f.ResetBackColor();
            return;
        }

        if (c.A == 0)
        {
            // Form.BackColor cannot carry per-pixel alpha. Native child HWNDs keep their
            // ordinary fill policy. Transparent drawing windows use BufferedForm's separate
            // software layered-bitmap or GPU composition presenter, selected by MapOpacity;
            // neither presenter uses a color key or this GDI background fill as its alpha source.
            f.ResetBackColor();
            return;
        }

        // 0 < A < 255：Form.BackColor 拒收任何 alpha < 255 的值，
        // 而顶层窗口没有父窗口可供 PaintTransparentBackground 借景 ——
        // 硬塞进去只会抛 ArgumentException。这里按"盖在窗口默认底色上"预合成，
        // 与渐变色标走同一条规则（见 Flatten）。
        //
        // 为什么不是"保留 RGB、丢掉 alpha"：那样 rgba(0,0,0,0)（Colors.Transparent）
        // 会得到纯黑 —— 同一份"透明"语义，在纯色分支被当成"不画"、在渐变分支被当成"画黑"。
        // 预合成到默认底色后，A==0 的结果就是默认底色本身，两边一致。
        var winFormsColor = Flatten(c, _defaultBackColor);
        if (f.BackColor != winFormsColor) f.BackColor = winFormsColor;
    }

    /// <summary>
    /// 窗口贴图（<see cref="ImageBrush"/>）的落地。
    ///
    /// <para>
    /// <b>为什么窗口也要自己写一遍</b>：容器与窗口在各桥里是<b>两条独立的
    /// <c>IBackgroundSetter</c> 实现</b>（不共用代码），只改容器会得到
    /// "容器能贴图、窗口静默什么都不画"的半通状态。这与渐变当年的情形一样。
    /// 几何与解码本身是共用的（都在 <see cref="ImagePainter"/>），这里只是路由。
    /// </para>
    ///
    /// <para>
    /// <b>窗口的路由比容器简单一档</b>：窗口没有 <c>CornerRadius</c>
    /// （<c>IWindow.CornerRadius</c> 已回滚移除，视觉圆角统一由 <c>IBorder.CornerRadius</c>
    /// 承担），所以不存在"圆角逼着贴图自绘"这一条，直接传 <see cref="CornerRadius.Zero"/>。
    /// </para>
    ///
    /// <para>
    /// <b>底色为什么要统一设回窗口默认底色</b>：贴图没有"背景色"这一层，
    /// <see cref="ImageStretch.Uniform"/> 的留白与带 alpha 的 PNG 应当露出窗口表面本身
    /// —— 这正是其余七平台"未设 <c>background-color</c> 时透出窗口自身"的等价物。
    /// 它同时是<b>防闪基色</b>：与渐变那条路取头色的用途相同，
    /// 只是一个图像没有"头色"可取，用窗口默认色是唯一稳定的选择。
    /// </para>
    /// </summary>
    void ApplyWindowImage(Form f, ImageBrush image)
    {
        // 先把上一轮的状态整个撤下（渐变字段 + 贴图字段 + 自绘回调）再重设 ——
        // 三种形态是互斥的，不撤干净就会出现"渐变字段还在，OnFormPaint 同时画渐变和贴图"。
        DetachPaint(f);
        f.BackgroundImage = null;

        if (!_image.TryGet(image.Source, out var bitmap, out _))
        {
            // 解不出来：与"本平台画不了"收敛到同一个动作 —— 不填充。
            // 不复用下面的透明降级：那是"我明确不要背景"，这里是"我给了但读不到"，
            // 使用者看到的结果相同（窗口保持默认外观），但语义上不该去动 Backdrop。
            f.ResetBackColor();
            f.Invalidate();
            return;
        }

        if (ImagePainter.CanUseNativeLayout(image, CornerRadius.Zero))
        {
            // 原生档：Form 自己画。枚举先写、图后写，避免一帧"按上一档布局渲染新图"的中间态。
            f.BackgroundImageLayout = ImagePainter.ToNativeLayout(image.Stretch);
            f.BackgroundImage = bitmap;
            if (f.BackColor != _defaultBackColor) f.BackColor = _defaultBackColor;
            f.Invalidate();
            return;
        }

        // 自绘档：挂回调，在 OnFormPaint 里画（见那里的说明）。
        _windowImage = image;
        if (f.BackColor != _defaultBackColor) f.BackColor = _defaultBackColor;

        _paintHandler = OnFormPaint;
        f.Paint += _paintHandler;

        // 只换了 Brush、尺寸没变时系统不会有重绘事件 —— 得自己排一次。
        f.Invalidate();
    }

    /// <summary>
    /// 渐变的绘制。装在 <c>Paint</c> 事件上，而不是靠派生类重写 ——
    /// 派生类只负责开双缓冲（见 <see cref="BufferedForm"/>），画笔与映射逻辑留在 Handler 里，
    /// 与其它七个平台的分工保持一致。
    /// </summary>
    void OnFormPaint(object? sender, PaintEventArgs e)
    {
        if (sender is not Form form) return;

        // 贴图（自绘档）。窗口没有父层可借景，所以"未被子图覆盖的区域"要自己铺出来
        // —— 铺的就是窗口底色，与原生档留白露出的东西一致（见 ApplyWindowImage）。
        // 不铺的话，Uniform 档的留白会由 BufferedForm 的离屏缓冲决定，是个不确定值。
        if (_windowImage is { } image && _image.TryGet(image.Source, out var bitmap, out _))
        {
            using (var backdrop = new SolidBrush(form.BackColor))
            {
                e.Graphics.FillRectangle(backdrop, form.ClientRectangle);
            }

            // 溢出（UniformToFill 必然溢出）由 Graphics 自身的客户区裁剪处理。
            ImagePainter.DrawFill(e.Graphics, form, bitmap, image);
            return;
        }

        if (_windowGradient is null && _windowRadialGradient is null) return;

        // 每次重绘都用"这一刻的尺寸"重算投影：Core 是先设属性、后布局、最后才绘制，
        // 尺寸只有在绘制这一刻才是准的。盒子的尺寸用客户区（不含标题栏与边框）。
        var client = form.ClientSize;
        var box = new Size(client.Width, client.Height);

        using System.Drawing.Brush? brush = _windowGradient is { } linear
            ? GradientPainter.CreateBrush(linear, box)
            : _windowRadialGradient is { } radial ? GradientPainter.CreateBrush(radial, box) : null;

        if (brush is null) return;   // 还没布局（0 尺寸），无从下笔

        // 径向：PathGradientBrush 的作用域只是那条椭圆，圆外不会被它覆盖，
        // 而其它平台的窗口径向渐变在圆外都是末色铺满。必须先铺末色再画渐变，
        // 否则末色会盖掉椭圆边缘那圈已经渐变的像素（出现可见接缝）。
        if (_windowRadialGradient is { } windowRadial)
        {
            GradientPainter.FillRemainder(e.Graphics, windowRadial, box);
        }

        e.Graphics.FillRectangle(brush, form.ClientRectangle);
    }

    /// <summary>
    /// 挂上渐变的 Paint 回调，并把底色设成渐变起点色防闪。
    ///
    /// <para>
    /// <b>为什么底色取起点色</b>：不是为了"画"它（渐变铺满客户区后它完全不可见），
    /// 而是为了让 Paint 事件到达之前的那一帧不闪一下系统默认灰。
    /// </para>
    ///
    /// <para>
    /// <b>为什么收成一个方法</b>：线性与径向都要做完全相同的三件事
    /// （取头色设底色、装回调、排一次重绘），只有"用哪个字段里的渐变"不同 ——
    /// 各写一遍就是两处会不同步的拷贝。头色从<b>已预合成</b>的那份里取，
    /// 因为预合成后才是真正会被画的颜色。
    /// </para>
    /// </summary>
    void AttachGradientPaint(Form f)
    {
        var head = _windowGradient is { } linear
            ? linear.GradientStops[0].Color
            : _windowRadialGradient!.GradientStops[0].Color;

        var baseColor = WinFormsColor.FromArgb(255, head.R, head.G, head.B);
        if (f.BackColor != baseColor) f.BackColor = baseColor;

        if (_paintHandler is null)
        {
            _paintHandler = OnFormPaint;
            f.Paint += _paintHandler;
        }

        // 只换了 Brush、尺寸没变时，系统不会有任何重绘事件 —— 得自己排一次。
        f.Invalidate();
    }

    void DetachPaint(Form form)
    {
        _windowGradient = null;
        _windowRadialGradient = null;
        _windowImage = null;

        if (_paintHandler is null) return;
        form.Paint -= _paintHandler;
        _paintHandler = null;
    }

    /// <summary>
    /// 把<b>半透明填充</b>预合成到不透明基色上（src-over）。
    ///
    /// <para>
    /// <b>为什么必须是"合成"而不是"丢 alpha"</b>（2026-09 修，探针抓到）：
    /// 半透明色标的本意是"与背后混色"。顶层窗口背后没有可借景的父层
    /// （<c>Form</c> 连半透明底色都拒收，见 <see cref="ApplyClientAreaFill"/> 的实测注释），
    /// 所以只能挑一个基色来代表"背后"。选<b>窗口默认底色</b>是因为它正是
    /// 纯色分支 <c>A == 0</c> 走 <c>ResetBackColor()</c> 后用户看到的东西 ——
    /// 这样"渐变里的透明色标"与"纯色里的透明"落到同一个视觉结果。
    /// </para>
    ///
    /// <para>
    /// 丢 alpha 保留 RGB 的做法在这里是错的：<c>Colors.Transparent</c> 的 RGB 恰好是 (0,0,0)，
    /// 于是"透明"被渲染成<b>纯黑</b>，一条 <c>Transparent → DodgerBlue</c> 的渐变
    /// 会变成"黑 → 蓝"，与另外七个平台完全不同。
    /// </para>
    ///
    /// <para>
    /// 反过来说，<b>容器上不做这个合成</b> —— 那里有真正的父层可以混色，
    /// 这也正是"同一份 Brush 在容器与窗口上表现不同"的唯一原因，属于平台能力差异。
    /// </para>
    /// </summary>
    static LinearGradientBrush Flatten(LinearGradientBrush gradient, WinFormsColor baseColor)
    {
        var stops = gradient.GradientStops;
        var flat = new GradientStop[stops.Count];
        for (int i = 0; i < stops.Count; i++)
        {
            var c = stops[i].Color;
            Flatten(c.A, c.R, c.G, c.B, baseColor, out var r, out var g, out var b);
            // Color 的构造顺序是 (A, R, G, B)。基色不透明，合成结果也不透明。
            flat[i] = new GradientStop(stops[i].Offset, new MicroSugar.Mxui.Media.Color(255, r, g, b));
        }

        return new LinearGradientBrush(gradient.StartPoint, gradient.EndPoint, flat);
    }

    /// <summary>
    /// 径向渐变版的同一条规则 —— 预合成的对象换成 <see cref="RadialGradientBrush"/>，
    /// 几何（圆心 / 半径 / 焦点）原样保留，只有色标被换成预合成后的那份。
    ///
    /// <para>
    /// <b>为什么几何要原样搬而不是"反正窗口尺寸会变、不如丢掉"</b>：
    /// 窗口的客户区尺寸确实会变（用户拖边框），但几何是<b>相对坐标</b>，
    /// 对它来说尺寸变化由 <c>GradientPainter</c> 在绘制那一刻重新投影处理 ——
    /// 这里搬的是与尺寸无关的那一半，丢掉它反而会让渐变失去圆心与半径的信息。
    /// </para>
    /// </summary>
    static RadialGradientBrush Flatten(RadialGradientBrush gradient, WinFormsColor baseColor)
    {
        var stops = gradient.GradientStops;
        var flat = new GradientStop[stops.Count];
        for (int i = 0; i < stops.Count; i++)
        {
            var c = stops[i].Color;
            Flatten(c.A, c.R, c.G, c.B, baseColor, out var r, out var g, out var b);
            // Color 的构造顺序是 (A, R, G, B)。基色不透明，合成结果也不透明。
            flat[i] = new GradientStop(stops[i].Offset, new MicroSugar.Mxui.Media.Color(255, r, g, b));
        }

        return new RadialGradientBrush(gradient.Center, gradient.RadiusX, gradient.RadiusY, gradient.Origin, flat);
    }

    /// <summary>
    /// 纯色版的同一条规则。<c>A == 255</c> 时基色不参与，结果就是原色。
    /// </summary>
    static WinFormsColor Flatten(MicroSugar.Mxui.Media.Color color, WinFormsColor baseColor)
    {
        if (color.A == 255) return WinFormsColor.FromArgb(255, color.R, color.G, color.B);

        Flatten(color.A, color.R, color.G, color.B, baseColor, out var r, out var g, out var b);
        return WinFormsColor.FromArgb(255, r, g, b);
    }

    /// <summary>
    /// src-over 的定点实现：<c>out = src * a + base * (1 - a)</c>。
    /// 用整数运算并做四舍五入（<c>+127</c>），避免逐通道的浮点误差把同一条渐变算出色阶。
    /// </summary>
    static void Flatten(byte a, byte srcR, byte srcG, byte srcB, WinFormsColor baseColor, out byte r, out byte g, out byte b)
    {
        int inv = 255 - a;
        r = (byte)((srcR * a + baseColor.R * inv + 127) / 255);
        g = (byte)((srcG * a + baseColor.G * inv + 127) / 255);
        b = (byte)((srcB * a + baseColor.B * inv + 127) / 255);
    }

    /// <summary>Native backdrop selection. Transparent selects per-pixel presentation,
    /// implemented by a full-client software drawing host; unsupported GPU hosts fail
    /// explicitly rather than read back or silently change rendering mode.</summary>
    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        MapOpacity(h, v);
        if (h is not WindowHandler handler) return;
        var f = handler.PlatformView?.View;
        if (f is null || v is null) return;

        if (!DwmApiInterop.IsBackdropSupportedOnSystem(v.Backdrop))
        {
            // 系统不支持材质：退化为 Auto，并由统一出口决定底色。
            // DWM 材质无法读取当前值，始终调用以保持一致
            DwmApiInterop.SetSystemBackdropType(f.Handle, DwmApiInterop.SystemBackdropType.Auto);
            handler.ApplyClientAreaFill();
            return;
        }

        var kind = v.Backdrop switch
        {
            WindowBackdropKind.Mica => DwmApiInterop.SystemBackdropType.Mica,
            WindowBackdropKind.MicaAlt => DwmApiInterop.SystemBackdropType.MicaAlt,
            WindowBackdropKind.Acrylic or WindowBackdropKind.AcrylicThin => DwmApiInterop.SystemBackdropType.Acrylic,
            // "不要材质"的三种意图全部落到 None —— 不能掉进下面的 Auto：
            // Auto 的含义是"交给 DWM 决定"，而 DWM 通常会给普通窗口套上 Mica，
            // 那正好与"不使用任何材质"相反（2026-09 修）。
            WindowBackdropKind.None
                or WindowBackdropKind.Transparent
                or WindowBackdropKind.Solid => DwmApiInterop.SystemBackdropType.None,
            _ => DwmApiInterop.SystemBackdropType.Auto
        };
        // DWM 材质无法读取当前值，始终调用以保持一致
        DwmApiInterop.SetSystemBackdropType(f.Handle, kind);
        handler.ApplyClientAreaFill();
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        q.TrySetResult(DwmApiInterop.IsBackdropSupportedOnSystem(q.Kind));
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    // 最近一次下发的圆角半径。不直接在静态 Map* 里写 DWM，是因为 DWM 属性挂在
    // 窗口句柄上，而 WinForms 的句柄会被重建（改 ShowInTaskbar / FormBorderStyle 都会）——
    // 重建后 DWM 恢复默认（无边框窗口 = 方角），必须重放一次，见 Form_HandleCreated。
    double _cornerRadius;

    /// <summary>
    /// 圆角 → <c>DWMWA_WINDOW_CORNER_PREFERENCE</c>。
    ///
    /// <para>
    /// <b>半径被量化</b>：DWM 只认系统定义的两档圆角（Round / RoundSmall），
    /// 不接受任意像素值。任意大于 0 的 CornerRadius 在本平台都得到同一个系统圆角，
    /// 与 macOS（精确半径）、WASM（CSS）不可逐像素对齐 —— 这是 Win11 的能力上限，
    /// 不是参数被丢弃。设 0 显式写 DoNotRound：Win11 对无边框窗口默认就是方角，
    /// 明确写回才能在"圆 → 方"切换时真正还原。
    /// </para>
    ///
    /// <para>
    /// <b>为什么选 DWM 而不是 SetWindowRgn / 内容自绘</b>：见 DwmApiInterop.
    /// SetWindowCornerPreference 的注释。Win10 上该属性不可用，静默失败 ——
    /// 调用方应先用 IsShapeSupported(RoundedCorners) 查询，自行降级到
    /// "透明 + Border 画圆角"的内容级方案。
    /// </para>
    /// </summary>
    static void MapCornerRadius(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || v is null) return;
        handler._cornerRadius = v.CornerRadius;
        handler.ApplyCornerPreference();
        // 轮廓来源的优先级（Shape 压过 CornerRadius）在 ApplyWindowShape 里合成：
        // 圆角变化可能意味着"Shape 撤下后要回到 DWM 圆角"，两个出口都要走。
        handler.ApplyWindowShape();
    }

    void ApplyCornerPreference()
    {
        if (PlatformView?.View is not Form f) return;

        // Shape 压过 CornerRadius（IWindow.Shape 的关系注释）：自由形状接管轮廓时
        // 不再圆化 —— DWM 圆角按窗口矩形裁，叠在 region 上会把轮廓的角再削一次。
        bool shapeOwnsOutline = VirtualView?.Shape is not null;

        // Standard WindowCornerPreference: an explicit preference wins over the rounding CornerRadius implies.
        var pref = !shapeOwnsOutline && VirtualView is IWindowCornerPreference { CornerPreference: not WindowCornerPreference.Default } explicitCorner
            ? (DwmApiInterop.WindowCornerPreference)(int)explicitCorner.CornerPreference
            : _cornerRadius > 0 && !shapeOwnsOutline
            ? DwmApiInterop.WindowCornerPreference.Round
            : DwmApiInterop.WindowCornerPreference.DoNotRound;
        DwmApiInterop.SetWindowCornerPreference(f.Handle, pref);
    }

    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(q.Kind switch
        {
            // 圆角走 DWM，Win11 才有。Win10 只能靠内容级方案（透明 + Border），
            // 但那是应用层组合，不是本属性承诺的能力。
            WindowShapeKind.RoundedCorners => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000),
            // Region 档位：SetWindowRgn 全版本可用，并集轮廓经 System.Drawing 的
            // Region 并集后直挂窗口（见 ApplyWindowShape）。命中区域由系统跟随轮廓。
            WindowShapeKind.Region => true,
            WindowShapeKind.InputRegion => h.PlatformView?.View is BufferedForm && v.Backdrop == WindowBackdropKind.Transparent,
            _ => false,
        });
    }

    // —— 窗口形状（异形窗口 ②：自由形状）——

    // 是否已给当前句柄挂过 region。用于 Shape → null 时精准撤下（SetWindowRgn(hwnd, 0)），
    // 避免对从没设过轮廓的窗口做无意义调用；也压住"失败后反复清"的空转。
    bool _regionApplied;

    /// <summary>
    /// 自由形状 → <c>SetWindowRgn</c>。<b>视觉与输入一起裁</b>：窗口 region 是 Win32
    /// 的硬性裁剪，命中区域由系统跟随轮廓 —— 轮廓外的点击直接落到下方窗口，
    /// 这是 region 路线相对"内容层画形状"的核心优势。
    ///
    /// <para>
    /// <b>轮廓来源的优先级</b>：Shape 压过 CornerRadius（见 IWindow.Shape 的关系
    /// 注释）。Shape 非空时走 region；为空时撤下 region、把形状表达还给
    /// <see cref="ApplyCornerPreference"/> 的 DWM 圆角。
    /// </para>
    ///
    /// <para>
    /// Region 是布尔几何，硬边无 AA；平滑边缘可使用兼容的透明自绘窗口。
    /// 内容 Alpha 与独立 InputRegion 分工，不用 GPU 回读推断窗口命中区域。
    /// </para>
    ///
    /// <para>
    /// <b>坐标与生命周期</b>：相对坐标按 ClientSize 投影、加客户区在窗口内的
    /// 边框偏移（SetWindowRgn 的坐标相对窗口原点，不是客户区原点 —— 无边框窗口
    /// 两者重合，带边框时差一圈）。region 不随窗口缩放，resize / 句柄重建都要重放
    /// （分别挂在 Form_SizeChanged 与 Form_HandleCreated）。
    /// </para>
    /// </summary>
    static void MapShape(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || v is null) return;
        handler.ApplyWindowShape();
        // Shape 增删改变"谁拥有轮廓"：撤下 Shape 时 DWM 圆角要回来（优先级判断
        // 在 ApplyCornerPreference 里读 Shape）。
        handler.ApplyCornerPreference();
    }

    void ApplyWindowShape()
    {
        if (PlatformView?.View is not Form f) return;
        var v = VirtualView;
        if (v is null) return;

        if (f is BufferedForm buffered)
        {
            buffered.SetWindowShape(v.Shape);
            if (buffered.UsesGpuComposition || buffered.UsesIndependentSoftwareInput) { _regionApplied = false; return; }
        }

        if (v.Shape is not { } shape)
        {
            if (_regionApplied)
            {
                WinRegionInterop.SetWindowRgn(f.Handle, 0, redraw: true);
                _regionApplied = false;
            }
            return;
        }

        // 客户区在窗口坐标系里的偏移：PointToScreen(空) 是客户区原点的屏幕位置，
        // 减窗口原点即边框厚度。无边框窗口恒为 (0,0)。
        var clientOrigin = f.PointToScreen(System.Drawing.Point.Empty);
        int offX = clientOrigin.X - f.Left;
        int offY = clientOrigin.Y - f.Top;

        using var graphics = f.CreateGraphics();
        if (f.ClientSize.Width <= 0 || f.ClientSize.Height <= 0) return;
        using var region = WindowShapeRegion.Build(shape, f.ClientSize.Width, f.ClientSize.Height);
        region.Translate(offX, offY);
        nint hrgn = region.GetHrgn(graphics);
        // 成功：句柄归系统，绝不能 DeleteObject（见 WinRegionInterop 的 remarks）。
        // 失败：句柄仍归我们，收掉避免泄漏。
        if (WinRegionInterop.SetWindowRgn(f.Handle, hrgn, redraw: true))
            _regionApplied = true;
        else
            WinRegionInterop.DeleteObject(hrgn);
    }

    // —— 输入命中（桌面挂件骨架 ①）——

    static void MapInputRegion(IWindowHandler h, IWindow v)
    {
        if (h.PlatformView?.View is BufferedForm form) form.InputRegion = WindowInputRegions.InNativeClient(v);
    }

    /// <summary>Whole-window input transparency, including across process boundaries.
    /// The form maintains the layered-window alpha source alongside its style bits.</summary>
    static void MapInputTransparent(IWindowHandler h, IWindow v)
    {
        var f = h?.PlatformView?.View;
        if (f is null || v is null) return;
        // 穿透开关挂在 BufferedForm 上（PlatformView.View 的静态类型只是 Form）。
        // 宿主若不是 BufferedForm（理论上不会），这里静默跳过 —— 与整体降级策略一致。
        if (f is BufferedForm bf && bf.InputTransparent != v.IsInputTransparent)
            bf.InputTransparent = v.IsInputTransparent;
    }

    // —— 自定义标题栏（模型 B：标题带由 Core 布局，系统按钮保留）——
    //
    // 本平台的落地通路（在其它七桥里只有 WinForms 需要"搬运内容根"，原因见下）：
    //
    //   FormBorderStyle = None       系统装饰整条撤下（含标题栏与边框），客户区铺满窗口；
    //   WS_THICKFRAME                None 会连缩放边框一起撤掉，手动补回可拖拽缩放；
    //   WS_MAXIMIZEBOX / WS_MINIMIZEBOX + MaximizeBox/MinimizeBox
    //                                系统按钮由 WinForms 在无边框形态下<b>自动绘制</b>并接管命中；
    //   WM_NCCALCSIZE                客户区从窗口左上角 (0,0) 起算（否则无边框窗口顶部
    //                                仍会被系统占掉约 8px 的隐藏 resize 边）。
    //
    // 结构：客户区里是一棵树（而不是 Form 直接挂用户根）——
    //
    //   Form
    //   └ Panel                              包裹根，Dock = Fill
    //      ├ 标题带宿主（TitleBarDragPanel）      按原生度量分配，置于最前
    //      └ 正文宿主（Panel）                   Separate 避让标题，Overlay 铺满
    //         └ 用户内容根                     Dock = Fill
    //
    // **为什么 WinForms 必须搬内容根，而其它平台不用**：WinForms 的 Form 只能承载
    // 平级子控件，没有"标题带通道"这种"排在内容之上、不占内容尺寸"的原生承载位
    // （对比 WinUI 的 ExtendsContentIntoTitleBar、GTK 的 GtkWindow.Titlebar）。
    // 因此由桥拥有两个宿主并按 ContentInset 安排正文，用户内容的 Dock 不参与标题避让。
    //
    // 拖拽：标题带宿主与系统按钮之间的空白区域靠 <see cref="TitleBarDragPanel"/> 的
    // 原生 caption 消息假装成非客户区（见该类的注释说明它替我们省掉了什么）；
    // 带内的交互控件（按钮等）各自收到真实的鼠标消息，命中不会被拖拽吃掉。
    //
    // 标题带高度的对齐：标题宿主高度、Core 的 TitleBarHeight、以及
    // WM_NCCALCSIZE 让出的量，三者都取自同一份系统度量（SystemInformation.CaptionHeight），
    // 所以"平台让多少"与"Core 量多少"必然一致 —— Core 的 TitleBarHeight 决定
    // 标题带内容怎么排，但<b>不</b>决定系统按钮占多宽（那由宿主 Padding 让位表达）。

    /// <summary>
    /// 系统标题栏（caption）的自然高度，<b>物理</b>像素。
    ///
    /// <para>
    /// WinForms 没有公开"本机 caption 多高"的 API。比"写死 32"更耐用的是从系统
    /// 度量里来：<see cref="SystemInformation.CaptionHeight"/> 就是系统标题栏自身的高度，
    /// 会随 DPI 缩放（100% 下 31~32，150% 下约 46）—— 与系统按钮的实际高度同源。
    /// 取不到（0，理论上不会）时退经验值 32。
    /// </para>
    ///
    /// <para>
    /// 它是"回写 Core 的源"，同时也是"客户区行高的源"，两处用的是同一个数，
    /// 所以 Core 的 measure 约束与平台让出的高度不会差一像素。
    /// </para>
    /// </summary>
    int TitleBarBandDevice(Form f)
    {
        int caption = SystemInformation.CaptionHeight;
        if (caption <= 0) caption = 32;
        return VirtualView is { } model && !WindowTitleBarPolicy.IsVisible(model) ? 0 : Math.Max(caption, Dpi.ToDevice(f, VirtualView?.RequestedTitleBarHeight ?? 0));
    }

    /// <summary>标题／正文双宿主的包裹根。null = 自定义标题栏未启用。</summary>
    System.Windows.Forms.Panel? _titleBarRoot;
    System.Windows.Forms.Panel? _titleBarBodyHost;
    LayoutEventHandler? _titleRootLayout;

    /// <summary>标题带宿主 —— 整条标题带，同时是拖拽带。</summary>
    TitleBarDragPanel? _titleBarHost;
    System.Windows.Forms.Panel? _titleBarContentHost;

    /// <summary>包裹根 row1 里当前放着的用户内容根。拆包裹时用来还原 Form.Controls。</summary>
    Control? _titleBarRow1;

    static void MapTitleBarOptions(IWindowHandler h, IWindow v)
    {
        MapTitleBarContent(h, v);
        ApplyWindowChrome(h, v);
        if (h is WindowHandler handler && h.PlatformView?.View is Form form)
            handler.Form_ClientSizeChanged(form, EventArgs.Empty);
    }

    static void MapTitleBarContent(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler) return;
        var f = handler.PlatformView?.View;
        if (f is null || v is null) return;

        if (v.TitleBarContent is null && WindowTitleBarPolicy.Visibility(v) != WindowTitleBarVisibility.Hidden) handler.RemoveTitleBar(f, v);
        else handler.ApplyTitleBar(f, v);
    }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not TitleBarSupportRequest q) return;
        // FormBorderStyle.None + 系统按钮自绘 + WM_NCCALCSIZE 全是 Win32 / WinForms 的正式能力，
        // 全版本可用（对齐 GTK 的"全版本"与 WinUI 的"全版本"）。
        q.TrySetResult(true);
    }

    /// <summary>
    /// 装配自定义标题栏：建包裹根、把已挂上的内容根搬进 row1、撤系统装饰、补缩放边框。
    /// 幂等 —— 已装配时只做标题带内容的换绑与几何刷新（与 WinUI 的 ApplyTitleBar 同一契约）。
    ///
    /// <para>
    /// <b>为什么先撤装饰、再建结构</b>：撤装饰（<c>FormBorderStyle.None</c>）会把句柄的
    /// 样式位改掉，句柄样式位一变，WinForms 不重建句柄但客户区几何会立刻改变 ——
    /// 先改装饰能让后面写下的几何（宿主高度、让位边距）落在最终的客户区尺寸上。
    /// </para>
    /// </summary>
    void ApplyTitleBar(Form f, IWindow v)
    {
        if (_titleBarRoot is null)
        {
            var bounds = CaptureTitleBarBounds(f);
            var root = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            _titleRootLayout = (_, _) => RefreshTitleBarMetrics(f, v);
            root.Layout += _titleRootLayout;
            var bodyHost = new System.Windows.Forms.Panel { Margin = Padding.Empty };
            _titleBarBodyHost = bodyHost;
            root.Controls.Add(bodyHost);

            var host = new TitleBarDragPanel
            {
                Dock = DockStyle.None,
                Margin = Padding.Empty,
            };
            _titleBarContentHost = new System.Windows.Forms.Panel { Margin = Padding.Empty };
            host.Controls.Add(_titleBarContentHost);
            root.Controls.Add(host);

            // 现有内容根搬进 row1。此时 MapContent 已经跑过（Content 键在前），
            // Form 上唯一那个控件就是用户根（可能为 null —— 那时 row1 先空着，
            // 由 MapContent 的包裹层分支在内容到来时填进来）。
            if (f.Controls.Count == 1 && f.Controls[0] is Control existing)
            {
                f.Controls.Remove(existing);
                existing.Dock = DockStyle.Fill;
                bodyHost.Controls.Add(existing);
                _titleBarRow1 = existing;
            }

            _titleBarRoot = root;
            _titleBarHost = host;

            // 撤系统装饰。None 会把标题栏、边框、缩放边框一并撤掉 —— 缩放边框
            // 由下面的 TitleBarMode 经 CreateParams 补回 WS_THICKFRAME 找回。
            if (f.FormBorderStyle != FormBorderStyle.None) f.FormBorderStyle = FormBorderStyle.None;

            if (f is BufferedForm bf) bf.TitleBarMode = true;

            f.Controls.Add(root);
            RestoreTitleBarBounds(f, bounds);

            // A borderless HWND has no native caption buttons. The bridge owns
            // a separate button group; application content is never inspected.
            ApplyTitleBarButtons(f, v);
            RefreshTitleBarMetrics(f, v);

            // 装配改变了客户区几何（FormBorderStyle.None + NCCALCSIZE 让出整窗），
            // 立即重算一次回写，不依赖"样式变化必定触发 ClientSizeChanged"——
            // 客户区尺寸恰好没变时那条事件不会来，Core 会停在旧尺寸上。
            Form_ClientSizeChanged(f, EventArgs.Empty);
        }

        // 标题带内容挂到宿主上。它不在任何容器的 Children 里（是窗口的直属属性），
        // 所以由本 handler 负责挂载 —— 与 MapContent 挂 Content 是同一份职责。
        // 内容控件树无法高效比较，直接整槽替换（根不再重复 Add —— 它已由包裹根托管）。
        SetTitleBarContent(v.TitleBarContent?.Handler?.PlatformView?.View as Control);
    }

    /// <summary>
    /// 把窗口内容（<see cref="IWindow.Content"/>）放进包裹层的 row1（内容行）。
    ///
    /// 与 <see cref="SetTitleBarContent"/> 是两个不同的槽位 —— 那边管标题带（row0），
    /// 这里管真正的窗口内容（row1）。<see cref="MapContent"/> 之前误把两者混用，
    /// 会把窗口内容塞进标题带那道窄条，还会顶掉标题带本身的内容和补的关闭按钮。
    /// </summary>
    void SetWrappedContent(Control content)
    {
        if (_titleBarRoot is not { } root) return;
        if (ReferenceEquals(_titleBarRow1, content)) return;

        if (_titleBarRow1 is { } old) old.Parent?.Controls.Remove(old);

        content.Dock = DockStyle.Fill;
        _titleBarBodyHost!.Controls.Add(content);
        _titleBarRow1 = content;
    }

    void SetTitleBarContent(Control? titleUi)
    {
        if (_titleBarContentHost is not { } contentHost) return;
        if (titleUi is null || !ReferenceEquals(titleUi.Parent, contentHost))
        {
            // Removing the borrowed view leaves its handler alive for reuse.
            contentHost.Controls.Clear();
            if (titleUi is not null)
            {
                titleUi.Dock = DockStyle.Fill;
                contentHost.Controls.Add(titleUi);
            }
        }
        if (VirtualView is { } model && PlatformView?.View is { } form) ApplyTitleBarButtons(form, model);
    }

    private sealed class CaptionButton(WindowCaptionButtons role) : Button, IWindowCaptionControl
    {
        internal readonly WindowCaptionButtons Role = role;
        private WindowCaptionTarget? _target;
        private bool _ncHover, _ncPressed;
        internal WindowCaptionTarget MaximizeTarget => _target ??= new(ContainsPoint, Pointer, () => IsHandleCreated ? Handle : 0);
        private bool ContainsPoint(Point point)
        {
            if (IsDisposed || !Visible || !Enabled || FindForm() is not { } form) return false;
            var screen = form.PointToScreen(new System.Drawing.Point(Dpi.ToDevice(form, point.X), Dpi.ToDevice(form, point.Y)));
            return RectangleToScreen(ClientRectangle).Contains(screen);
        }
        private void Pointer(PointerPhase phase, Point point)
        {
            var hover = phase is not (PointerPhase.Exited or PointerPhase.Cancelled) && ContainsPoint(point);
            var pressed = phase == PointerPhase.Pressed || _ncPressed && phase == PointerPhase.Moved;
            var invoke = phase == PointerPhase.Released && _ncPressed && hover;
            if (_ncHover != hover || _ncPressed != pressed) { _ncHover = hover; _ncPressed = pressed; Invalidate(); }
            if (invoke && Enabled) OnClick(EventArgs.Empty);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_ncHover || _ncPressed)
            {
                using var fill = new System.Drawing.SolidBrush(_ncPressed ? SystemColors.ControlDark : SystemColors.ControlLight);
                e.Graphics.FillRectangle(fill, ClientRectangle);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (FindForm() is IWinFormsWindowAlphaHost { UsesPerPixelAlpha: true, UsesGpuComposition: false } host) host.RefreshSurface(this);
        }
    }

    private PlatformInput.WindowsCaptionInteraction? _captionInteraction;
    private void UpdateCaptionInteraction()
    {
        if (_titleBarHost is null || PlatformView?.View is not { IsHandleCreated: true } form || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        { _captionInteraction?.Dispose(); _captionInteraction = null; return; }
        _captionInteraction ??= new(form.Handle, point =>
        {
            if (VirtualView is not { } window || window.IsInputTransparent || (WindowTitleBarPolicy.Enabled(window) & WindowCaptionButtons.Maximize) == 0) return null;
            if (WindowTitleBarPolicy.UsesDrawingButtons(window)) return WindowCaptionInput.HitTest(window, point);
            var target = _titleBarHost?.Controls.OfType<CaptionButton>().FirstOrDefault(button => button.Role == WindowCaptionButtons.Maximize)?.MaximizeTarget;
            return target?.Contains(point) == true ? target : null;
        });
        _captionInteraction.Refresh();
    }

    /// <summary>补出的关闭按钮宽度（逻辑像素）。与 <see cref="MeasureTitleBarRightReserve"/> 同源。</summary>
    const int CloseButtonWidth = 46;


    /// <summary>
    /// 拆除自定义标题栏：把 row1 的用户根还回 Form、还原内容根、还原系统装饰、清回写值，
    /// 并重放所有写过 FormBorderStyle / 内容根的映射，让它们在还原后的结构上重新断言。
    /// 标题带内容与内容根都属于用户的视图树，只摘引用、不销毁。
    /// </summary>
    void RemoveTitleBar(Form f, IWindow v)
    {
        if (_titleBarRoot is null) return;
        var bounds = CaptureTitleBarBounds(f);
        DetachTitleBar(f, restoreContent: true);
        UpdateCaptionInteraction();

        // 还原系统装饰：这次不带"被包裹"的前提，回到 Core 期望的形态。
        UpdateValue(nameof(IWindow.WindowStyle));
        UpdateValue(nameof(IWindow.ResizeMode));
        UpdateValue(nameof(IWindow.ControlBox));
        UpdateValue(nameof(IWindow.MaximizeBox));
        UpdateValue(nameof(IWindow.MinimizeBox));
        RestoreTitleBarBounds(f, bounds);

        v.TitleBarHeight = 0d; v.TitleBarLayout = default;
        Form_ClientSizeChanged(f, EventArgs.Empty);
    }

    private static System.Drawing.Rectangle? CaptureTitleBarBounds(Form form)
    {
        if (!form.IsHandleCreated) return null;
        return form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
    }

    private static void RestoreTitleBarBounds(Form form, System.Drawing.Rectangle? bounds)
    {
        // Form caches an explicit Bounds assignment for the next restore
        // while maximized or minimized. Keep the pre-switch outer rectangle.
        if (bounds is { Width: > 0, Height: > 0 } original && form.Bounds != original) form.Bounds = original;
    }

    /// <summary>
    /// 拆结构 + 还内容根，但<b>不</b>重放映射、不还原装饰 —— 供 DisconnectHandler 与
    /// RemoveTitleBar 共用。拆下的一切都只 Remove（不 Dispose）：包裹根与宿主是本桥
    /// 自建的私产，但用户根与标题带内容属于用户的视图树，必须活着还回去。
    /// </summary>
    /// <param name="f">宿主窗口。包裹根、内容根都在它身上。</param>
    /// <param name="restoreContent">
    /// true = 把 row1 的用户根还原成 Form 的直属子控件（RemoveTitleBar 用）；
    /// false = 直接放手（DisconnectHandler 用：窗口要没了，还回去也没意义，
    /// 而且那时 Form.Controls 可能已在销毁路径上）。
    /// </param>
    void DetachTitleBar(Form f, bool restoreContent)
    {
        if (_titleBarRoot is not { } root) return;
        if (_titleRootLayout is not null) root.Layout -= _titleRootLayout;
        _titleRootLayout = null;

        // 标题带：先摘用户内容，再连同宿主一起从包裹根里撤下。
        if (_titleBarHost is { } host)
        {
            _titleBarContentHost?.Controls.Clear();
            _titleBarContentHost = null;
            root.Controls.Remove(host);
            host.Dispose();
            _titleBarHost = null;
        }

        // 客户区：用户根从 row1 里摘出来，选择性地还回 Form。
        if (_titleBarRow1 is { } content)
        {
            content.Parent?.Controls.Remove(content);
            if (restoreContent)
            {
                content.Dock = DockStyle.None;
                f.Controls.Add(content);
            }
            _titleBarRow1 = null;
        }

        f.Controls.Remove(root);
        root.Dispose();
        _titleBarRoot = null;
        _titleBarBodyHost = null;

        // 退出无边框模式：样式位回退 + 让 WM_NCCALCSIZE 恢复正常算法。
        if (f is BufferedForm bf) bf.TitleBarMode = false;

        // 图标在 TitleBarMode 里被关掉了，还原系统装饰时也要还回来。
        if (!f.ShowIcon) f.ShowIcon = true;
    }

    /// <summary>
    /// 把 Core 的"控制按钮区 + 最大化 + 最小化"落到 WinForms 的两个按钮开关上。
    ///
    /// <para>
    /// <b>只有两枚按钮，没有第三个开关</b>：WinForms 的 <c>ControlBox</c> 是"系统菜单
    /// + 三枚按钮"的总闸，关掉后系统按钮不再绘制；但它关闭的同时也会连带禁掉
    /// 系统菜单等行为。所以无边框形态下统一以 <c>MaximizeBox</c> / <c>MinimizeBox</c>
    /// 两个开关表达"画不画这两枚"（它们才是真正管按钮绘制的），ControlBox 只用来
    /// 表达总闸（全关）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不用 ControlBox 表达"全不显示"</b>：ControlBox=false 时 WinForms
    /// 只把两枚按钮变灰而不移除，用户看到的是两枚不可点的灰按钮 —— 那与"不显示
    /// 控制按钮区"的意图不符，所以"全不显示"必须落到两枚开关一起关。
    /// </para>
    /// </summary>
    void ApplyTitleBarButtons(Form f, IWindow v)
    {
        if (_titleBarHost is not { } host) return;
        if (f.ShowIcon) f.ShowIcon = false;
        var visible = WindowTitleBarPolicy.NativeVisible(v);
        var enabled = WindowTitleBarPolicy.Enabled(v);
        var roles = new[] { WindowCaptionButtons.Close, WindowCaptionButtons.Maximize, WindowCaptionButtons.Minimize };
        foreach (var role in roles)
        {
            var key = "Mxui.TitleBar." + role;
            var button = host.Controls.OfType<CaptionButton>().FirstOrDefault(c => c.Role == role);
            if ((visible & role) == 0)
            {
                if (button is not null) { host.Controls.Remove(button); button.Dispose(); }
                continue;
            }
            if (button is null)
            {
                button = new CaptionButton(role) { Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, TabStop = false,
                    AccessibleName = key, Width = Dpi.ToDevice(host, CloseButtonWidth) };
                button.FlatAppearance.BorderSize = 0;
                button.Click += (_, _) =>
                {
                    if (role == WindowCaptionButtons.Close) f.Close();
                    else if (role == WindowCaptionButtons.Minimize) f.WindowState = FormWindowState.Minimized;
                    else f.WindowState = f.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                };
                host.Controls.Add(button);
            }
            button.Text = role == WindowCaptionButtons.Close ? "✕" : role == WindowCaptionButtons.Minimize ? "−" :
                f.WindowState == FormWindowState.Maximized ? "❐" : "□";
            button.Enabled = (enabled & role) != 0;
            button.Width = Dpi.ToDevice(host, CloseButtonWidth);
            button.BringToFront();
        }
        RefreshTitleBarMetrics(f, v);
    }

    /// <summary>
    /// 按当前窗口尺寸刷新标题带的几何：高度（逻辑 → 物理）与"系统按钮占掉的右侧宽度"。
    /// The separate content slot clips application input to the available title width.
    /// </summary>
    void RefreshTitleBarMetrics(Form f, IWindow v)
    {
        if (_titleBarHost is not { } host || _titleBarRoot is not { } root) return;

        int band = TitleBarBandDevice(f);
        host.Visible = band > 0;
        var maximize = host.Controls.OfType<CaptionButton>().FirstOrDefault(b => b.Role == WindowCaptionButtons.Maximize);
        if (maximize is not null) maximize.Text = f.WindowState == FormWindowState.Maximized ? "❐" : "□";
        host.Bounds = new System.Drawing.Rectangle(0, 0, root.ClientSize.Width, band);
        if (_titleBarBodyHost is { } body)
        {
            var inset = (int)WindowTitleBarPolicy.ContentInset(v, band);
            body.Bounds = new System.Drawing.Rectangle(0, inset, root.ClientSize.Width, Math.Max(0, root.ClientSize.Height - inset));
        }
        host.BringToFront();

        int reserve = MeasureTitleBarRightReserve(f);
        if (_titleBarContentHost is { } contentHost)
            contentHost.Bounds = new System.Drawing.Rectangle(0, 0, Math.Max(0, host.ClientSize.Width - reserve), band);

        double logical = Dpi.ToLogical(f, band);
        var width = Dpi.ToLogical(f, Math.Max(0, host.ClientSize.Width));
        var reserved = Dpi.ToLogical(f, reserve);
        v.TitleBarLayout = new WindowTitleBarLayout(logical, new Rect(0, 0, Math.Max(0, width - reserved), logical),
            reserved > 0 ? new Rect(Math.Max(0, width - reserved), 0, reserved, logical) : Rect.Zero);
        if (Math.Abs(v.TitleBarHeight - logical) > 0.01d) v.TitleBarHeight = logical;
        MapInputRegion(this, v);
        UpdateCaptionInteraction();
    }

    /// <summary>
    /// 按可见的框架操作按钮数量计算标题带右侧保留宽度（物理像素）。
    /// </summary>
    int MeasureTitleBarRightReserve(Form f)
    {
        if (VirtualView is not { } window) return 0;
        var visible = WindowTitleBarPolicy.NativeVisible(window);
        int count = 0;
        foreach (var role in new[] { WindowCaptionButtons.Close, WindowCaptionButtons.Minimize, WindowCaptionButtons.Maximize })
            if ((visible & role) != 0) count++;
        return Dpi.ToDevice(f, CloseButtonWidth) * count;
    }

    /// <summary>
    /// 重算标题带几何。Resize 会改客户区宽度、DPI 变化会改 caption 高度 ——
    /// 两个事件都指向这里。未启用自定义标题栏时首行即返回，零成本。
    /// </summary>
    void RefreshTitleBarOnLayout()
    {
        if (_titleBarRoot is null) return;
        if (PlatformView?.View is not Form f || VirtualView is not { } v) return;
        RefreshTitleBarMetrics(f, v);
    }

}
