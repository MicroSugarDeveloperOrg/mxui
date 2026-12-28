using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Panel>>;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="IScrollViewer"/> 的 WinForms 实现：外层 <c>AutoScroll</c> 的 Panel + 内层内容层。
///
/// <para>
/// 内层是一个<b>真实的子控件</b>（而不是"把子视图直接挂在滚动面板上"），原因是一条实测结果
/// （2026-09-16 探针）：<b>WinForms 滚动时会直接改写子控件的 <c>Location</c></b>
/// （内容层偏移 300 后，它的 <c>Location.Y</c> 实测变成 <c>-300</c>）。
/// 若把 Core 的子视图直接挂在滚动面板上，它们的 <c>Location</c> 就会被平台改写，
/// 与 Core 下一次 <c>SetFrame</c> 冲突 —— 子视图会在"Core 给的内容坐标"和
/// "平台改过的坐标"之间反复跳。加一层内容层之后，平台改的是内容层，
/// 子视图的坐标始终相对内容层，<b>两层互不干扰</b>。
/// </para>
///
/// <para>
/// <b>偏移的读写不对称（实测，勿凭直觉改）</b>：
/// <list type="bullet">
/// <item><b>写</b> <c>AutoScrollPosition = new Point(+x, +y)</c> —— 写正值才滚动；
/// 写负值被静默当成 0（实测：写 <c>-300</c> 回读 <c>VerticalScroll.Value = 0</c>）。</item>
/// <item><b>读</b> <c>AutoScrollPosition</c> 给的是<b>负值</b>
/// （偏移 300 时读回 <c>(0, -300)</c>），取反后才是 Core 的正偏移。
/// 内容层移动的回调发生在 WinForms 同步 <c>Scroll.Value</c> 之前，必须读取实际显示偏移。</item>
/// <item>两者都是<b>设备像素</b>，进出都要过 <see cref="Dpi"/>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>滚动条只有两档（实测，不是偷懒）</b>：<c>HorizontalScroll.Visible</c> 与
/// <c>.Enabled</c> 的 setter 在 <c>AutoScroll</c> 下<b>设了不生效</b>
/// （实测：赋 <c>false</c> 之后回读仍是 <c>True</c>）—— 它们被 WinForms 自己的
/// 滚动条同步逻辑覆盖。所以本平台只能表达"能滚 / 不能滚"：
/// <see cref="ScrollBarVisibility.Hidden"/> 与 <see cref="ScrollBarVisibility.Visible"/>
/// 一律降级为 <see cref="ScrollBarVisibility.Auto"/>（条由平台按内容自动决定），
/// 只有<b>两个方向都</b> <see cref="ScrollBarVisibility.Disabled"/> 时才关掉 <c>AutoScroll</c>。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<Panel>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 WinForms 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 与 <see cref="PanelHandler"/> 同因：外层滚动容器是 <c>BufferedPanel</c>（<c>AutoScroll = true</c>），
    /// 子控件是真 HWND，Win32 把它裁到父客户区。<c>true</c> 是既成事实
    /// （滚动视口本来就必须裁，否则谈不上"滚动"）；<c>false</c>（让内容溢出视口）在本平台
    /// <b>物理上做不到</b>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么声明本接口而不是像 Wasm 的 ButtonHandler 那样不声明</b>：<c>true</c> 既是框架默认值、
    /// 也是本平台的原生行为，两者一致 —— 声明它等于把"这里关不掉"写成一句有据可查的结论
    /// （同 <see cref="PanelHandler"/> 的姿态），而不是留给人反复猜测"为什么设了没效果"。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：true 是既成事实（视口必须裁），false 是操作系统层面做不到。
    }

    /// <summary>
    /// 内层内容层。不在 <c>PlatformView</c> 里（它只包外层滚动容器），生命周期由本 handler 管。
    /// </summary>
    Panel? _content;

    // Core publishes the two offset properties separately. Do not feed an
    // intermediate native position back into that same programmatic update.
    int _applyingOffset;

    /// <summary>最近一次下发的填充（背景画在外层视口，见 <see cref="IBackgroundSetter.SetBackground"/>）。</summary>
    MicroSugar.Mxui.Media.Brush? _background;

    /// <summary>贴图的解码缓存。与 <see cref="PanelHandler"/> 同一手法（挂在 handler 上而不是位图对象上）。</summary>
    readonly ImagePainter _image = new();

    /// <summary>贴图是否落在"必须自绘"那一档（判据见 <see cref="ImagePainter.CanUseNativeLayout"/>）。</summary>
    bool _imageSelfDraw;

    /// <summary>填充的自绘回调。只有渐变与自绘档贴图才装，其余时候摘掉（免得每帧白跑）。</summary>
    PaintEventHandler? _paintHandler;

    public static IPropertyMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerMapper =
        new PropertyMapper<IScrollViewer, IScrollViewerHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IView.Width)] = MapWidth,
            [nameof(IView.Height)] = MapHeight,
            [nameof(IScrollViewer.HorizontalOffset)] = MapHorizontalOffset,
            [nameof(IScrollViewer.VerticalOffset)] = MapVerticalOffset,
            [nameof(IScrollViewer.ExtentWidth)] = MapContentSize,
            [nameof(IScrollViewer.ExtentHeight)] = MapContentSize,
            [nameof(IScrollViewer.HorizontalScrollBarVisibility)] = MapScrollBarVisibility,
            [nameof(IScrollViewer.VerticalScrollBarVisibility)] = MapScrollBarVisibility,
        };

    public static ICommandMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerCommandMapper =
        new CommandMapper<IScrollViewer, IScrollViewerHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.Add] = MapAdd,
            [LayoutCommands.Insert] = MapAdd,
            [LayoutCommands.Remove] = MapRemove,
            [LayoutCommands.Clear] = MapClear,
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<Panel> CreatePlatformElement()
    {
        var scroller = new BufferedPanel
        {
            AutoScroll = true,

            // ⚠️ BackColor 在 WinForms 是<b>值继承</b>：不显式设色就会读父容器的颜色
            // 把自己填满 —— 那是"盖住"而不是"透出"，会把窗口级渐变整块遮掉
            // （2026-09-15 实机踩到，见 PanelHandler 的同名注释）。这里与那里一样清成透明。
            BackColor = System.Drawing.Color.Transparent,
        };

        // 内层同样必须透明：它是"内容层"而不是"背景层"，
        // 若按默认继承到父色，会把滚动容器（以及它下面的窗口背景）整块盖住。
        var content = new BufferedPanel
        {
            Location = new System.Drawing.Point(0, 0),
            BackColor = System.Drawing.Color.Transparent,
        };
        scroller.Controls.Add(content);
        _content = content;

        return new PlatformView<Panel>(scroller, scroller.Handle, scroller.Dispose);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<Panel> platformView)
    {
        if (platformView.View is { } scroller)
        {
            scroller.Scroll += OnNativeScroll;
            scroller.MouseWheel += OnNativeMouseWheel;
            if (_content is not null) _content.LocationChanged += OnContentLocationChanged;

            // 经典（占位）滚动条的出/收都会改 ClientSize —— 那是"有效视口"唯一的来源。
            scroller.ClientSizeChanged += OnClientSizeChanged;
        }
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<Panel> platformView)
    {
        if (platformView.View is { } scroller)
        {
            scroller.Scroll -= OnNativeScroll;
            scroller.MouseWheel -= OnNativeMouseWheel;
            if (_content is not null) _content.LocationChanged -= OnContentLocationChanged;
            scroller.ClientSizeChanged -= OnClientSizeChanged;

            // 内层刻意不 Dispose：断开后可能重连，而 CreatePlatformElement 只跑一次。
            // 但必须把内容层的子控件摘掉，否则复用到下一个视图时会白得一批子控件
            // （与 PanelHandler.DisconnectHandler 清 Controls 是同一个理由）。
            if (_content is not null) _content.Controls.Clear();
            scroller.Controls.Clear();

            if (_paintHandler is not null)
            {
                scroller.Paint -= _paintHandler;
                _paintHandler = null;
            }
        }

        _background = null;
        _imageSelfDraw = false;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 WinForms 落地：画在<b>外层滚动 Panel</b>（视口）上。
    ///
    /// <para>
    /// <b>画哪一层</b>：外层是滚动容器，<c>Paint</c> 画的是它的<b>客户区</b>（滚动不参与），
    /// 于是背景固定在视口、<b>不随内容滚动</b>（对齐 WPF，与其余七个桥同一约定）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么比 <see cref="PanelHandler"/> 短一半</b>：那边同一根 <c>Paint</c> 回调还要画描边，
    /// 且圆角会把纯色通道从 <c>BackColor</c> 挤到 <c>GraphicsPath</c>。
    /// 本控件既没有 <see cref="IBorderSetter"/> 也没有圆角，所以那两条分支在这里不存在 ——
    /// 纯色永远走 <c>BackColor</c>、渐变永远走矩形快路径。
    /// 绘制本身仍然复用同一批共享画笔（<see cref="GradientPainter"/> / <see cref="ImagePainter"/>），
    /// 于是支持形态与 <c>Panel</c> 完全一致。
    /// </para>
    ///
    /// <para>
    /// <b>参数类型写全名</b>：与 <see cref="PanelHandler"/> 同一个理由 —— WinForms 的隐式 using
    /// 带来了 <c>System.Drawing.Brush</c>，与 <c>MicroSugar.Mxui.Media.Brush</c> 构成 CS0104 二义。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        if (PlatformView?.View is not { } panel) return;
        _background = brush;

        if (brush is ImageBrush image)
        {
            ApplyImage(panel, image);
            return;
        }

        // 从贴图切走时必须撤下原生背景图 —— 否则上一张图会留在控件上，
        // 与新的纯色 / 渐变叠在一起（背景图是平台自己画的）。
        if (panel.BackgroundImage is not null) panel.BackgroundImage = null;
        _imageSelfDraw = false;

        if (brush is LinearGradientBrush || brush is RadialGradientBrush)
        {
            // 底色清成透明：与 CSS 那三个平台的 background-color: transparent 同义，
            // 让带 alpha 的色标跟**下层**混色，而不是跟自己的默认底色混。
            if (panel.BackColor != System.Drawing.Color.Transparent)
                panel.BackColor = System.Drawing.Color.Transparent;

            SyncPaintHandler(panel);

            // 只换了 Brush、尺寸没变时系统不会产生重绘事件 —— 得自己排一次。
            panel.Invalidate();
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：先重算自绘需求（可能刚从渐变切走），再交回原生属性。
        SyncPaintHandler(panel);

        if (brush is SolidColorBrush solid)
        {
            var winFormsColor = System.Drawing.Color.FromArgb(
                solid.Color.A, solid.Color.R, solid.Color.G, solid.Color.B);
            if (panel.BackColor != winFormsColor) panel.BackColor = winFormsColor;
            return;
        }

        // null（不干预）与认不出的形态：清成透明。
        //
        // ⚠️ 不能用 ResetBackColor —— WinForms 的 BackColor 是**值继承**，
        // 不显式设色会读父容器的颜色把自己整个填满（"盖住"而不是"透出"），
        // 会把窗口级渐变整块遮掉（2026-09-15 实机踩到，详见 PanelHandler 的同名注释）。
        if (panel.BackColor != System.Drawing.Color.Transparent)
            panel.BackColor = System.Drawing.Color.Transparent;
    }

    /// <summary>
    /// <see cref="ImageBrush"/> 的落地：按 <see cref="ImagePainter.CanUseNativeLayout"/>
    /// 决定交给原生 <c>BackgroundImage</c> 还是自绘（本控件无圆角，判据只缩放档）。
    /// </summary>
    void ApplyImage(Panel panel, ImageBrush image)
    {
        if (!_image.TryGet(image.Source, out var bitmap, out _))
        {
            // 解不出来：什么都不画，也不能留着旧的原生背景图（那是另一张图了）。
            panel.BackgroundImage = null;
            _imageSelfDraw = false;

            if (panel.BackColor != System.Drawing.Color.Transparent)
                panel.BackColor = System.Drawing.Color.Transparent;

            SyncPaintHandler(panel);
            panel.Invalidate();
            return;
        }

        // 底色一律清透明：贴图没有"背景色"这一层，未被图覆盖的区域应当透出父容器。
        if (panel.BackColor != System.Drawing.Color.Transparent)
            panel.BackColor = System.Drawing.Color.Transparent;

        _imageSelfDraw = !ImagePainter.CanUseNativeLayout(image, CornerRadius.Zero);

        if (_imageSelfDraw)
        {
            panel.BackgroundImage = null;
        }
        else
        {
            // 原生档：枚举先写、图后写 —— 反过来的话，那一刻控件按"上一档的布局"渲染新图。
            panel.BackgroundImageLayout = ImagePainter.ToNativeLayout(image.Stretch);
            if (!ReferenceEquals(panel.BackgroundImage, bitmap)) panel.BackgroundImage = bitmap;
        }

        SyncPaintHandler(panel);
        panel.Invalidate();
    }

    /// <summary>
    /// 按"当前是否需要自绘填充"装上或摘掉 <c>Paint</c> 回调。
    ///
    /// <b>判据只有两条</b>（比 <see cref="PanelHandler"/> 少两条）：渐变要自绘、
    /// 贴图落在自绘档要自绘 —— 本控件没有描边与圆角，那两条判据在这里不存在。
    /// </summary>
    void SyncPaintHandler(Panel panel)
    {
        bool needed = _background is LinearGradientBrush
                      || _background is RadialGradientBrush
                      || _imageSelfDraw;

        if (needed && _paintHandler is null)
        {
            _paintHandler = OnScrollPaint;
            panel.Paint += _paintHandler;
        }
        else if (!needed && _paintHandler is not null)
        {
            panel.Paint -= _paintHandler;
            _paintHandler = null;
        }
    }

    /// <summary>填充的自绘。只画填充 —— 本控件没有描边（<see cref="IBorderSetter"/> 不在它身上）。</summary>
    void OnScrollPaint(object? sender, PaintEventArgs e)
    {
        if (sender is not Panel panel) return;
        if (_background is null) return;

        var client = panel.ClientSize;
        if (client.Width <= 0 || client.Height <= 0) return;   // 还没布局，无从下笔

        if (_imageSelfDraw && _background is ImageBrush image)
        {
            if (!_image.TryGet(image.Source, out var bitmap, out _)) return;   // 解不出来：不画
            ImagePainter.DrawFill(e.Graphics, panel, bitmap, image);
            return;
        }

        // 矩形快路径（无圆角）：纯色已经在别处（BackColor）画过了，这里只管渐变。
        // 每次重绘都用"这一刻的尺寸"重算投影 —— 尺寸只有在绘制这一刻才是准的。
        var box = new Size(client.Width, client.Height);

        System.Drawing.Brush? gdi = null;
        if (_background is LinearGradientBrush linear) gdi = GradientPainter.CreateBrush(linear, box);
        else if (_background is RadialGradientBrush radial) gdi = GradientPainter.CreateBrush(radial, box);
        if (gdi is null) return;

        // 径向：先补椭圆之外的末色（其它平台圆外都是末色铺满，且必须先铺再画椭圆）。
        if (_background is RadialGradientBrush radialRect)
            GradientPainter.FillRemainder(e.Graphics, radialRect, box);

        using (gdi)
        {
            e.Graphics.FillRectangle(gdi, panel.ClientRectangle);
        }
    }

    /// <summary>
    /// 同步原生实际偏移。WinForms 的滚轮与焦点自动滚动不触发 <c>Scroll</c>；
    /// 内容层移动覆盖焦点及范围夹取，<c>MouseWheel</c> 在原生滚动完成后再同步一次。
    /// <c>Scroll</c> 保留对原生滚动条操作的覆盖。
    /// </summary>
    void OnNativeScroll(object? sender, ScrollEventArgs e) => ReportNativeOffset();

    void OnNativeMouseWheel(object? sender, MouseEventArgs e) => ReportNativeOffset();

    void OnContentLocationChanged(object? sender, EventArgs e) => ReportNativeOffset();

    void ReportNativeOffset()
    {
        if (_applyingOffset != 0) return;
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;

        // LocationChanged is raised inside SetDisplayRectLocation, before
        // SyncScrollbars updates Scroll.Value. AutoScrollPosition already holds
        // the clamped display rectangle, so it cannot lag behind by one scroll.
        var position = scroller.AutoScrollPosition;
        viewer.OnScrollOffsetChanged(
            Dpi.ToLogical(scroller, -position.X),
            Dpi.ToLogical(scroller, -position.Y));
    }

    /// <summary>
    /// 原生客户区变化 → <see cref="IScrollViewer.OnViewportChanged"/>。
    ///
    /// <para>
    /// <b>为什么必须有这条通道</b>：WinForms 是<b>经典（占位）滚动条</b> —— 横向条一出现就吃掉
    /// 客户区高度（本机 150% 实测 <b>17.3 逻辑像素</b>），而 Core 按布局槽位算的视口**不会变**
    /// ⇒ Core 报"纵向可滚量 = 0"、平台却画出了纵向条（2026-10-01 用户实测报障）。
    /// </para>
    ///
    /// <para>
    /// <c>ClientSize</c> 恰好<b>扣掉了滚动条占用</b>（实测：内容层在两个方向的占用各 17.3 逻辑像素，
    /// 与报障那天量到的差一致），所以它就是"有效视口"，直接报。
    /// ⚠️ 不要改读 <c>DisplayRectangle</c> —— 那是**可滚动的虚拟区域**，语义相反。
    /// </para>
    /// </summary>
    void OnClientSizeChanged(object? sender, EventArgs e)
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;

        var client = scroller.ClientSize;
        viewer.OnViewportChanged(
            Dpi.ToLogical(scroller, client.Width),
            Dpi.ToLogical(scroller, client.Height));
    }

    // —— 映射体 ——

    static void MapWidth(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        int w = Dpi.ToDevice(scroller, virtualView.Width);
        if (scroller.Width != w) scroller.Width = w;
    }

    static void MapHeight(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        int h = Dpi.ToDevice(scroller, virtualView.Height);
        if (scroller.Height != h) scroller.Height = h;
    }

    /// <summary>
    /// 程序化滚动。<b>必须写正值</b>（实测：写负值会被静默当成 0）。
    /// 值已经由 Core 在 <c>ScrollTo</c> 里夹过；这里再夹一次用的是平台自己的范围，
    /// 交给平台处理即可 —— 它是最终的裁决者（实测：写 99999 得到 917）。
    /// </summary>
    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        int x = Dpi.ToDevice(scroller, virtualView.HorizontalOffset);
        if (scroller.HorizontalScroll.Value == x) return;
        ApplyNativeOffset(viewHandler, scroller, new System.Drawing.Point(x, scroller.VerticalScroll.Value));
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        int y = Dpi.ToDevice(scroller, virtualView.VerticalOffset);
        if (scroller.VerticalScroll.Value == y) return;
        ApplyNativeOffset(viewHandler, scroller, new System.Drawing.Point(scroller.HorizontalScroll.Value, y));
    }

    static void ApplyNativeOffset(IScrollViewerHandler viewHandler, Panel scroller, System.Drawing.Point position)
    {
        var self = viewHandler as ScrollViewerHandler;
        if (self is not null) self._applyingOffset++;
        try { scroller.AutoScrollPosition = position; }
        finally { if (self is not null) self._applyingOffset--; }
    }

    /// <summary>
    /// 内容尺寸 → 内层尺寸 + <c>AutoScrollMinSize</c>。
    ///
    /// <para>
    /// <b>为什么两处都设</b>：<c>AutoScrollMinSize</c> 是"可滚动区域的下限"。
    /// 只设内层尺寸的话，滚动范围是从<b>子控件当前边界</b>算出来的，
    /// 而平台滚动时会把子控件挪到负坐标（实测：内容层 <c>Location.Y = -300</c>）——
    /// 那时再算一遍范围就会<b>变小</b>。显式给出下限就不受子控件位置影响。
    /// 两者取并集，不会重复计算。
    /// </para>
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        if (ContentOf(viewHandler) is not { } content) return;

        var size = new System.Drawing.Size(
            Dpi.ToDevice(scroller, virtualView.ExtentWidth),
            Dpi.ToDevice(scroller, virtualView.ExtentHeight));

        if (content.Size != size) content.Size = size;
        if (scroller.AutoScrollMinSize != size) scroller.AutoScrollMinSize = size;
    }

    /// <summary>
    /// 滚动条策略 → <c>AutoScroll</c>。只有"两方向都禁用"才关掉滚动 ——
    /// 分方向控制在本平台没有通路（见类型注释里的实测）。
    /// </summary>
    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        bool scrollable = virtualView.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled
                       || virtualView.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;

        if (scroller.AutoScroll != scrollable) scroller.AutoScroll = scrollable;
    }

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not Control child) return;

        content.Controls.Add(child);
        if (change.Index >= 0) content.Controls.SetChildIndex(child, change.Index);
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not Control child) return;

        content.Controls.Remove(child);
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (ContentOf(viewHandler) is not { } content) return;
        content.Controls.Clear();
    }

    static void MapSetFrame(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        int x = Dpi.ToDevice(scroller, rect.X);
        int y = Dpi.ToDevice(scroller, rect.Y);
        int w = Dpi.ToDevice(scroller, rect.Width);
        int h = Dpi.ToDevice(scroller, rect.Height);

        if (scroller.Location != new System.Drawing.Point(x, y))
            scroller.Location = new System.Drawing.Point(x, y);
        if (scroller.Size != new System.Drawing.Size(w, h))
            scroller.Size = new System.Drawing.Size(w, h);

        // 内容尺寸顺手刷一次：布局一趟就可能变一次，与 Wasm 桥同一手法，
        // 保证"视口尺寸"与"内容尺寸"这两条通道不会脱节。
        MapContentSize(viewHandler, virtualView);
    }

    /// <summary>取内层内容层。映射体是静态的，只能从 handler 实例上拿私有字段。</summary>
    static Panel? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;
}
