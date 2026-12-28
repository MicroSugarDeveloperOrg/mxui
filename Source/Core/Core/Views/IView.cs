using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

public interface IView 
{
    double Width { get; set; }
    double Height { get; set; }

    // —— 尺寸下限 / 上限 ——
    // 这一组回答的是同一个问题：「父容器给的槽位比我要的还小的时候，谁说了算」。
    // 本框架其余部分一律把槽位当上限（见 View.ResolveAxis），于是内容大于盒子时
    // 视图会被安静地压扁 —— 连显式设了 Width / Height 都救不了（min(显式值, 槽位)）。
    // 下限就是给这件事留的出口，代价是可能越出槽位（越界之后看不看得见由父容器的
    // ClipToBounds 决定）；上限则永远收在槽位内。
    //
    // ⚠️ 它们与 IWindow 上同名的四个成员是**同一个属性**（IWindow : IView）——
    //    窗口上它兼任"平台窗口最小尺寸"（各桥 MapMinSize）与"布局根的下限"，
    //    与 WPF 把 MinWidth 定义在 FrameworkElement 上、Window 直接继承是同一形态。
    //    所以 IWindow 不再重复声明这四个成员。

    /// <summary>
    /// 宽度下限（逻辑像素）。默认 <c>0</c>，含义是"<b>不设下限</b>"。
    ///
    /// <para>
    /// <b>它是框架里唯一能突破父容器槽位的规则。</b>
    /// 其余规则（<see cref="Width"/> 优先于 Stretch、Stretch 填满、按期望值收缩）
    /// 全部以槽位为上限。所以当父容器给的空间不够时，只有下限能把尺寸保住 ——
    /// <b>代价是本视图会越出槽位</b>，越界之后是否可见由父容器的 <see cref="ClipToBounds"/> 决定。
    /// </para>
    ///
    /// <para>
    /// <b><c>0</c> 为什么是"不设"而不是"下限恰为 0"</b>：与
    /// <see cref="IWindow"/> 上同名成员的既有约定一致（那里同样用 0 表示不设下限），
    /// 且让"没设过"与"设成 0"完全等价 —— 两类视图在八个平台上的原生行为一致。
    /// 负值按 0 处理。
    /// </para>
    ///
    /// <para>
    /// <b>上限先收、下限后放</b>：两者冲突时下限赢
    /// （<c>Max(MinWidth, Min(MaxWidth, 结算值))</c>，与 WPF 同侧）。
    /// </para>
    ///
    /// <para>
    /// <b>它同时作用于期望尺寸与最终占位</b>：父容器（<c>StackPanel</c> 的求和、
    /// <c>Grid</c> 的 Auto 行）拿的是子视图上报的 <see cref="DesiredSize"/>，
    /// 只改 Arrange 会让"我至少要 48"这句话在父容器算尺寸时根本不存在。
    /// </para>
    ///
    /// <para>
    /// <b>它管不了两件事，别指望它</b>：
    /// ① <b>控件自身内容大于盒子</b> —— 本属性管的是"本视图占多大"，
    /// 内容在自己的盒子里是裁掉、溢出还是缩字号，仍由各平台原生行为决定
    /// （八平台并不一致，且框架暂未立契约）；
    /// ② <b><c>Grid</c> 的 Star 行分配</b> —— Star 只看可用空间与权重，
    /// 不看子视图的下限（与 WPF 同侧）。要给某一行保底，用
    /// <c>RowDefinition.MinHeight</c>（在 <c>Controls</c> 程序集），否则该行会算出 0 高，
    /// 而这一行的所有子视图都会在同一个 y 上互相压住。
    /// </para>
    ///
    /// <para>
    /// <b>参与布局</b>：与 <see cref="ClipToBounds"/> 相反，这四个属性会改变
    /// Measure / Arrange 的结果，所以变更会触发 <see cref="InvalidateMeasure"/>。
    /// </para>
    ///
    /// <para>
    /// <b>在窗口上还多一层含义</b>：各平台把它映射成窗口的最小尺寸
    /// （用户拖不小），见 <see cref="IWindow"/>。<b>那条通道与布局无关，
    /// 平台之间也不一致，别把它当成"这个属性的效果"</b>——目前的实际情况是：
    /// <c>WinForms</c> / <c>GTK3</c> / <c>macOS</c> 四条键都落地；
    /// <c>Wasm</c> 落地但语义被翻译过（没有"拖不动"，改成页面可滚，见下）；
    /// <c>GTK4</c> 只落地下限（它的 <c>MapMaxSize</c> 是空的，GTK4 已删除窗口最大尺寸约束且无等价物）；
    /// <c>WinUI</c> / <c>Android</c> / <c>iOS</c> 是空实现（各自的 <c>MapMinSize</c> 里写明了原因）。
    /// <b>而布局这一侧与这些都无关，八个平台一致生效</b>。
    /// </para>
    /// </summary>
    double MinWidth { get; set; }

    /// <summary>
    /// 高度下限（逻辑像素）。默认 <c>0</c> = 不设。语义与取舍见 <see cref="MinWidth"/>。
    /// </summary>
    double MinHeight { get; set; }

    /// <summary>
    /// 宽度上限（逻辑像素）。默认 <c>0</c> = 不设上限。
    ///
    /// <para>
    /// <b>上限永远收在父容器的槽位之内</b> —— 它只会把视图变小，不会让它越出槽位，
    /// 这是它与 <see cref="MinWidth"/> 唯一的、也是刻意的区别：
    /// 越界只有"空间不够"这一个正当理由，上限不含这种理由。
    /// </para>
    ///
    /// <para>
    /// 与 <see cref="MinWidth"/> 冲突时下限赢。
    /// </para>
    /// </summary>
    double MaxWidth { get; set; }

    /// <summary>
    /// 高度上限（逻辑像素）。默认 <c>0</c> = 不设上限。语义见 <see cref="MaxWidth"/>。
    /// </summary>
    double MaxHeight { get; set; }

    /// <summary>
    /// 在父容器给的槽位里怎么横向放。默认 <see cref="HorizontalAlignment.Stretch"/>。
    /// 显式设定的 <see cref="Width"/> 优先于它。
    /// </summary>
    HorizontalAlignment HorizontalAlignment { get; set; }

    /// <summary>
    /// 在父容器给的槽位里怎么纵向放。默认 <see cref="VerticalAlignment.Stretch"/>。
    /// 显式设定的 <see cref="Height"/> 优先于它。
    /// </summary>
    VerticalAlignment VerticalAlignment { get; set; }

    /// <summary>
    /// 视图外部、与父容器之间的间隙。默认 <see cref="Thickness.Zero"/>（无边距）。
    /// 在 <see cref="Measure"/> / <see cref="Arrange"/> 中由视图自己扣掉，父容器无需感知。
    /// </summary>
    Thickness Margin { get; set; }

    /// <summary>
    /// 视图的背景填充。默认 <c>null</c>，含义是"<b>不干预</b>" ——
    /// 框架不会去写平台的背景属性，该区域由平台自身的默认外观决定。
    ///
    /// <para>
    /// <b>为什么不是 <see cref="Color"/></b>：本框架是 Native 映射与自绘的混合模型，
    /// 将来会有渐变、贴图这类平台无关的填充描述，它们无法用单一颜色表达。
    /// 属性类型从一开始就定为 <see cref="Brush"/>，加新填充类型时不必改动签名，
    /// 也不必改动任何平台的映射注册入口。当前请用 <see cref="SolidColorBrush"/>。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"这个默认值是有意选的</b>：框架只在用户显式设了值时才去写平台的背景。
    /// 若默认改成"白色"之类的具体值，框架就会在每个元素上写一遍背景，
    /// 把平台原生控件自带的外观（按钮的默认底色、输入框的边框内底色）全部覆盖掉 ——
    /// 这与"原生映射保留原生观感"的立场冲突。
    /// </para>
    ///
    /// <para>
    /// <b>不影响布局</b>：背景画在视图自己的区域内，不参与 Measure / Arrange，
    /// 所以变更只需重绘、不需要重算布局。
    /// </para>
    ///
    /// <para>
    /// <b>平台差异</b>：各平台对 alpha 通道与"背景画在哪一层"的处理不一致
    /// （例如 WinUI 的 <c>Window</c> 没有 Background 属性，只能画在其内容根元素上）。
    /// 设了半透明值在不同平台上可能有不同表现；这是平台能力差异，不是本属性的语义差异。
    /// </para>
    ///
    /// <para>
    /// <b>本属性同样作用于 <see cref="IWindow"/>（窗口表面）</b>，不只作用于容器。
    /// 窗口同时还有 <see cref="IWindow.Backdrop"/> 这个"材质"意图，两者的分工是：
    /// <list type="bullet">
    /// <item><b>Backdrop 是窗口表面自身的性质</b> —— 这块玻璃是磨砂的（Mica / Acrylic）
    /// 还是透明的，属于窗口合成。</item>
    /// <item><b>Background 是画在窗口表面上的填充</b> —— 用户明确要的颜色或渐变。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// 于是产生了三条跨平台约定，八个平台的窗口实现都必须遵守：
    /// <list type="number">
    /// <item><b>表面一致</b>：同一个平台的纯色与渐变永远落在<b>同一个表面</b>上，
    /// 不因为换成渐变而换一层（例如 WinForms 的窗口客户区、Wasm 的 <c>body</c>）。</item>
    /// <item><b>显式填充压过材质的透明意图</b>：设了 <see cref="Background"/>（<b>不论本平台
    /// 能否画出该形态</b>）时，<see cref="IWindow.Backdrop"/> 的透明意图不再生效。
    /// 这条不能反过来 —— 否则"我明确要一个填充"会被悄悄翻译成"窗口透明"，
    /// 那是两件性质完全不同的事。</item>
    /// <item><b>z 序固定</b>：窗口材质在最底，填充覆盖其上，内容永远在最上。</item>
    /// </list>
    /// 注意第 2 条只约束"透明意图"。<c>Backdrop = Mica / Acrylic</c> 这类合成器材质
    /// 与填充互不冲突：不透明填充自然把材质整个盖住，这本身就是用户的意图。
    /// </para>
    ///
    /// <para>
    /// WinForms 的 <c>Form.BackColor</c> 拒收 alpha &lt; 255；普通原生窗口填充会与默认底色合成。
    /// 这不是透明自绘窗口的能力上限：<see cref="IWindow.Backdrop"/> = Transparent 时，
    /// 兼容承载独立提交自绘表面的最终 Alpha（软件分层位图或 GPU 合成）。
    /// 仅设置 Background 不会自动选择该承载，普通 native 子 HWND 也不因此获得任意 Alpha 混排。
    /// </para>
    ///
    /// <para>
    /// 窗口透明、内容填充和输入穿透是不同能力。使用当前窗口及绘制后端的完整能力报告，
    /// 不从背景画刷或 PNG 的 Alpha 推断桌面透明或点击穿透；生产 GPU 路径不回读或自动降级。
    /// </para>
    /// </summary>
    Brush? Background { get; set; }

    /// <summary>
    /// 本视图是否把内容<b>裁剪到自己的边界内</b>（<see cref="LayoutRect"/>）。
    /// 默认 <c>true</c>：越出本视图的像素不显示，那一块区域由父容器在下面的内容顶上。
    ///
    /// <para>
    /// <b>本属性只回答一个问题："越界的那部分还看不看得见"。</b>
    /// 一个"子元素越出父容器"的场景其实牵动三件互相独立的事，本属性<b>不</b>管另外两件：
    /// <list type="number">
    /// <item><b>绘制裁剪</b>（本属性）—— 越界的像素看不见。</item>
    /// <item><b>命中测试</b> —— 越界处能不能点到。各平台原生默认值也不同，
    /// 而且可以和绘制<b>反向</b>：iOS 的 <c>UIView</c> 命中测试本来就以父视图的 bounds 为界
    /// （即"看得见但点不到"），而 WinUI 的 <c>UIElement.Clip</c> 则是"被裁的区域不可命中"。
    /// 两者不联动，框架如实透传各平台的原生行为。</item>
    /// <item><b>布局尺寸</b> —— 越界内容算不算进父容器的期望尺寸。
    /// 这一条 Core <b>已经拍板：不算</b>。<c>Canvas</c> 没显式设尺寸时上报
    /// <see cref="Size.Zero"/>、并明确"不按子视图包围盒收缩"。
    /// 于是<b>越界是设计内的常态，不是异常</b> —— 本属性的存在意义正是给这种常态一个确定的裁剪契约。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么默认是 <c>true</c></b>：
    /// 八个平台里 WinForms / Android / GTK3 / Wasm 的容器<b>本来就在裁</b>
    /// （WinForms 的子控件是真 HWND，Win32 直接裁到父客户区；Wasm 的桥里本来就写死了
    /// <c>overflow:hidden</c>）；GTK4 / WinUI / iOS / macOS 各写一行即可打开。
    /// 反过来，<c>false</c>（让越界可见）有<b>两个平台付不起</b>：
    /// WinForms <b>物理上做不到</b>（除非放弃原生子控件改自绘），
    /// GTK3 没有已验证的路径（见 <see cref="IClipBoundsSetter"/> 的支持矩阵）。
    /// 所以 <c>true</c> 是唯一能让八平台语义一致的选择 —— 选它等于"把四个平台本来就有的行为
    /// 提升成契约"，而不是"给八个平台新增一种能力"。
    /// </para>
    ///
    /// <para>
    /// <b>它顺带把一个真实缺陷钉死了</b>：GTK3 的契约要求"容器声明的绘制区必须包含所有子控件的绘制区"
    /// （<c>gtk_widget_set_clip</c> 的官方原文），而真正"不确定"的是越界之后它还愿不愿意画 ——
    /// 实测同一份几何会出现"完整 / 空白 / 裁掉"三种结果。声明 <c>ClipToBounds = true</c>
    /// 之后语义落在 GTK3 稳定的默认行为上，不再有第二种结果。
    /// </para>
    ///
    /// <para>
    /// <b>不影响布局</b>：裁剪不改变任何尺寸，也就<b>不参与 Measure / Arrange</b>。
    /// 变更只需要重绘，所以本属性没有 <c>propertyChanged</c> 回调整（与
    /// <see cref="Background"/> 同一写法），平台侧收到通知后自己决定要不要重绘。
    /// </para>
    ///
    /// <para>
    /// <b>需要"故意画到外面"的场景怎么办</b>：<see cref="IPopup"/> 这类浮层<b>不受本属性影响</b> ——
    /// 它刻意不进视觉树（见 <see cref="IPopup"/> 的说明），映射到各平台的原生浮层原语上，
    /// 本来就是一块独立的平台表面，父容器裁不到它。
    /// 而阴影、超出边界的装饰这类"画在本视图外部"的视觉，应当走<b>自绘层</b>
    /// （<c>IDrawingContext</c> 本来就能画到自己的边界之外），而不是把本属性设成 <c>false</c> ——
    /// 后者在 WinForms / GTK3 上根本表达不出来。
    /// </para>
    ///
    /// <para>
    /// <b>能力闸门</b>：平台 handler 要声明 <see cref="IClipBoundsSetter"/> 才会收到本属性，
    /// 没声明就静默不干预（可降级能力，与 <see cref="Background"/> / <see cref="LayoutCommands"/>
    /// 同一态度）。本属性注册在全局共享的 <see cref="ViewHandler.ViewMapper"/> 上游，
    /// 所以八个平台<b>每一个</b> handler 装配时都会走到一次 —— 该上游的键空间由
    /// <c>MapperContractTests.ViewMapper_键空间必须保持最小</c> 锁住，加键前先确认八平台语义一致。
    /// </para>
    ///
    /// <para>
    /// <b>哪些容器参与、各自做到什么程度</b>（2026-09-18 补齐 <c>ScrollViewer</c> / <c>Window</c>）：
    /// 本属性定义在 <see cref="IView"/> 上，所以 <c>Panel</c> / <c>Grid</c> / <c>Border</c> /
    /// <c>Canvas</c> / <c>ScrollViewer</c> / <c>Window</c> 都会走到这条映射。但"走到"不等于
    /// "有可配置项"，实际分三档：
    /// <list type="bullet">
    /// <item><b>Panel 类</b>（含 <c>Grid</c> / <c>Border</c>）与 <c>Canvas</c> —— 主战场：
    /// 六个平台双向可配，WinForms / GTK3 的 <c>false</c> 关不掉。</item>
    /// <item><b>ScrollViewer</b> —— GTK4 / iOS / macOS / Android 上真落地；
    /// WinForms / GTK3 / WinUI / Wasm 上<b>两个方向都无操作</b>，因为那些平台的"裁剪"
    /// 就是"滚动"本身（关掉它等于这个控件不再是滚动容器）。</item>
    /// <item><b>Window</b> —— 八平台一致<b>两个方向都无操作</b>：窗口内容被窗口系统裁在窗口内，
    /// 是"窗口"这个概念本身的约束，不是少给了一个属性。</item>
    /// </list>
    /// </para>
    /// </summary>
    bool ClipToBounds { get; set; }

    /// <summary>
    /// 鼠标光标形状。默认 <c>null</c>，含义是"<b>不干预</b>" ——
    /// 框架不会去写平台的光标属性，由平台自身的默认行为决定
    /// （输入框默认 IBeam、按钮默认箭头，等等）。
    ///
    /// <para>
    /// <b>为什么是 <see cref="CursorShape"/> 可空枚举</b>：
    /// <c>null</c> 是"不干预"而不是"用默认光标" —— 与 <see cref="Background"/>
    /// 的 <c>null</c> 同立场。框架侧在 <see cref="ViewHandler.MapCursor"/> 里
    /// 把 <c>null</c> 收敛成 <see cref="CursorShape.Default"/> 再下发到平台，
    /// <see cref="ICursorSetter.SetCursor"/> 拿到的一定是非空值。
    /// 所以"用户没设"和"用户设成 Default"在平台侧无差别，
    /// 但在用户语义层是两件事：前者是"让平台自己决定"，后者是"明确要默认光标"。
    /// </para>
    ///
    /// <para>
    /// <b>平台能力差异（诚实表达）</b>：
    /// <list type="bullet">
    /// <item>桌面五平台（macOS / WinForms / WinUI / GTK3 / GTK4）+ Wasm：完整支持。</item>
    /// <item>iOS / Android：无系统光标概念（手机端默认无鼠标场景）。
    /// 这两个平台的 handler <b>不实现</b><see cref="ICursorSetter"/>，
    /// <see cref="ViewHandler.MapCursor"/> 静默返回 —— 设了也不生效，不抛异常。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>本属性注册在全局共享的 <see cref="ViewHandler.ViewMapper"/> 上游</b>
    /// —— 与 <see cref="Background"/> / <see cref="ClipToBounds"/> 同标准
    /// （每个视图都有、语义与视图类型无关）。键空间由
    /// <c>MapperContractTests.ViewMapper_键空间必须保持最小</c> 锁住，加键前已同步更新该测试。
    /// </para>
    /// </summary>
    CursorShape? Cursor { get; set; }

    // —— 布局契约（Measure / Arrange 两趟，与 WPF / WinUI / MAUI 同源）——
    // 父容器把可用空间作为约束传给子视图，子视图算出 DesiredSize 上报；
    // 父容器再根据所有子的 DesiredSize 决定各自位置，调 Arrange 落位。
    // 布局计算全部在 Core 完成，平台桥接只负责"加进去"和"摆到指定位置"。

    /// <summary>Measure 之后得到的期望尺寸。Arrange 之前有效。</summary>
    Size DesiredSize { get; }

    /// <summary>上一次 Arrange 的结果（相对父容器的位置与尺寸）。用户侧只读。</summary>
    Rect LayoutRect { get; }

    /// <summary>测量：给定可用空间约束，算出 <see cref="DesiredSize"/>。</summary>
    void Measure(double widthConstraint, double heightConstraint);

    /// <summary>排布：把布局结果落到本视图，并通知平台原生视图摆放。</summary>
    void Arrange(Rect rect);

    /// <summary>使测量结果失效并向上冒泡；冒泡到布局根时触发一次完整的 Measure + Arrange。</summary>
    void InvalidateMeasure();

    /// <summary>使排布结果失效并向上冒泡。</summary>
    void InvalidateArrange();

    /// <summary>
    /// 声明"显示密度（DPI / 屏幕缩放）变了"，让整棵树按新密度重新下发一次
    /// <see cref="Arrange"/> 结果。
    ///
    /// <para>
    /// <b>为什么是平台调用而不是 Core 自己发现</b>：Core 的布局是逻辑像素，密度变化
    /// 不改变逻辑布局，Core 的输入一个字节都没变；但平台要把逻辑值编码成各自的单位
    /// （WinForms→物理像素、Android→dp、GTK/Wasm 本身即逻辑单位），编码变了只有平台知道。
    /// 而平台的常规回写路径（新客户区尺寸）在密度变化时往往与上一趟<b>逐位相同</b>
    /// —— OS 的窗口建议矩形就是为"逻辑尺寸不变"而算的 —— 于是
    /// <c>SetValue</c> 的相等短路会让这次失效整个消失，子控件就停在了旧密度的物理帧上。
    /// </para>
    ///
    /// <para>
    /// 平台必须<b>在自身的尺寸/字体都落定之后</b>再调用（WinForms 上那意味着不能在
    /// <c>DpiChanged</c> 处理器里同步调 —— WinForms 会在事件之后才应用建议矩形）。
    /// 只在布局根（<see cref="IWindow"/>）上调用才有意义。
    /// </para>
    /// </summary>
    void InvalidateLayoutForDensityChange();

    void OnSizeChanged();
    void OnLoaded();
    void OnUnloaded();

    event EventHandler? SizeChanged;
    event EventHandler? Loaded;
    event EventHandler? Unloaded;

    // ---- 焦点（Core 持有状态，平台双向同步；约定见各成员注释）----

    /// <summary>
    /// 本视图是否可聚焦。默认 <c>false</c>（容器 / 纯展示视图不可聚焦）；
    /// <see cref="IButton"/> 等交互控件在自身构造里置 <c>true</c>。
    ///
    /// <para>
    /// <b>双通道语义</b>：① 决定 Core 的行为 —— <see cref="Focus"/> 与窗口的 Tab 遍历
    /// 只在 <c>true</c> 的视图上生效；② 决定平台的行为 —— 经
    /// <see cref="ViewHandler.ViewMapper"/>（全局键，八平台含义一致）转交给
    /// <see cref="IFocusSetter"/>，让"原生默认不可聚焦"的宿主（GTK 容器、WinForms Panel）
    /// 也能被聚焦。没声明 <see cref="IFocusSetter"/> 的桥在②上静默降级。
    /// </para>
    /// </summary>
    bool Focusable { get; set; }

    /// <summary>
    /// 本视图当前是否持有焦点。只读 —— 状态由 Core 收敛（迁移逻辑见 <see cref="Focus"/>），
    /// 外部只许读。
    /// </summary>
    bool IsFocused { get; }

    /// <summary>
    /// 请求把焦点移到本视图。<b>这是"应用 → 框架"方向的唯一入口</b>
    /// （平台原生焦点变化走 <see cref="OnGotFocus"/> 上报，方向相反）。
    /// </summary>
    /// <returns>
    /// 接受了焦点请求为 <c>true</c>；本视图 <see cref="Focusable"/> 为 <c>false</c>、
    /// 或视图还没挂到任何窗口树上为 <c>false</c>。
    /// </returns>
    /// <remarks>
    /// 成功时的完整动作序列：先在 Core 侧完成状态迁移（旧焦点视图收到
    /// <see cref="LostFocus"/>，本视图收到 <see cref="GotFocus"/>），
    /// 再经 <c>handler.Invoke(nameof(Focus))</c> 让平台把原生焦点挪过来 ——
    /// 平台的回执（原生焦点事件 → 桥 → <see cref="OnGotFocus"/>）是幂等的，
    /// 不会造成第二次事件。焦点是<b>进程级唯一</b>的（同一时刻只有一把键盘），
    /// 跨窗口请求焦点同样成立。
    /// </remarks>
    bool Focus();

    /// <summary>本视图获得焦点时触发。迁移语义见 <see cref="Focus"/>。</summary>
    event EventHandler? GotFocus;

    /// <summary>本视图失去焦点时触发（被其它视图抢走、或平台原生焦点移走）。</summary>
    event EventHandler? LostFocus;

    /// <summary>
    /// 平台原生焦点落到本视图时的上报入口（桥调用），与 <see cref="GotFocus"/>
    /// 成对 —— 本框架"平台 → 虚拟视图"的既定上报模式，与 <c>IButton.OnClick</c> 同款。
    /// </summary>
    /// <remarks>
    /// <b>桥只报"获得"，不报"丢失"</b>：原生焦点从 A 直接落到 B 时，桥通常只知道 B
    /// （A 是谁要查原生焦点栈，各平台成色不一）。Core 在应用 B 时自行收敛旧焦点
    /// （其 <see cref="LostFocus"/> 会触发）。重复上报幂等。
    /// </remarks>
    void OnGotFocus(EventArgs e);

    /// <summary>
    /// 平台原生焦点离开本视图时的上报入口（桥调用）。仅在当前确实持有焦点时生效
    /// （清状态并触发 <see cref="LostFocus"/>），否则是安全的无操作 —— 幂等。
    /// </summary>
    /// <remarks>
    /// 多数桥<b>不需要</b>调它：焦点迁移时桥只报新视图的 <see cref="OnGotFocus"/>
    /// 即可，旧视图由 Core 收敛。本入口留给"平台明确知道焦点丢了、且没有新视图"
    /// 的场景（如窗口整体失焦且平台把原生焦点交还系统）。
    /// </remarks>
    void OnLostFocus(EventArgs e);

    // ---- 键盘事件（Core 路由：焦点视图 → 沿可视树向上 → 窗口级）----

    /// <summary>
    /// 本视图收到按键按下时触发。<b>事件只会沿"焦点视图 → 根"这一条链发生</b>：
    /// 没有焦点的视图收不到（除非它在焦点视图的祖先链上）。
    /// 置 <see cref="KeyEventArgs.Handled"/> 为 <c>true</c> 即停止路由并让平台吃掉原生事件。
    /// </summary>
    event EventHandler<KeyEventArgs>? KeyDown;

    /// <summary>本视图收到按键抬起时触发。路由与拦截语义同 <see cref="KeyDown"/>。</summary>
    event EventHandler<KeyEventArgs>? KeyUp;

    /// <summary>按键下行的路由执行点：触发 <see cref="KeyDown"/>。
    /// 由 Core 的窗口路由调用（第三方桥 / 程序化派发也会自然写出这种调用）。</summary>
    void OnKeyDown(KeyEventArgs e);

    /// <summary>按键抬起的路由执行点：触发 <see cref="KeyUp"/>。</summary>
    void OnKeyUp(KeyEventArgs e);
}
