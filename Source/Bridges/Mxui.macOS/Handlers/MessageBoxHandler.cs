using AppKit;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名
// （类声明处的 `ViewHandler<...>` 能写短名，是因为 namespace 嵌套在那儿生效；文件级 using 不在其中）。
// 所以这里与其余各桥一样写全限定名。
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.macOS.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="IMessageBox"/> 的 macOS 实现：落到 <c>NSAlert</c> 上，
/// 按钮是逐个 <c>AddButton(string)</c> 加进去的。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>NSAlert</c>
/// 就在 <c>AppKit</c> 里，随本工程的目标框架（<c>net10.0-macos</c>）一起到手，没有额外的包。
/// </para>
///
/// <para>
/// <b>★ 平台元素是一个"持有物"，不是原生 <c>NSAlert</c></b> —— 理由是
/// <c>Buttons</c> 只读、<c>AddButton</c> 只追加、<b>没有清空入口</b>，复用会累积按钮。
/// 完整说明见 <see cref="MessageBoxPlatform"/>。
/// </para>
///
/// <para>
/// <b>★ 本桥的"默认键"靠按钮顺序表达</b>（macOS 约定：第一个 <c>AddButton</c> 进去的是默认键）。
/// <c>NSAlert</c> <b>没有</b> <c>DefaultButton</c> 这类属性（<c>[实测]</c>），
/// 所以 <see cref="IMessageBox.DefaultResult"/> 落在<b>顺序</b>上 —— 由
/// <see cref="MessageBoxButtonOrder"/> 算好（含"取消槽永不排第一"那条规则）。
/// </para>
///
/// <para>
/// <b>★★ 本桥最重要的平台事实：<see cref="MessageBoxResult.None"/> 在本平台不可达</b>
/// （与 WinForms / Wasm / iOS 同族，成因<b>第四种</b>）：
/// </para>
/// <list type="number">
/// <item><c>NSAlert</c> 的答案<b>只有一条通道</b> —— 按钮。它没有"被关掉"的回调，
/// 而 sheet 形态的对话框<b>连关闭按钮都没有</b>（sheet 不是窗口，没法关）。</item>
/// <item><b>Esc 不是"第二个信号"</b>：在 macOS 上 Esc 会去激活**绑了 Escape 键等价的那个按钮**
/// （通常就是取消键），于是回报的是那个按钮的结果 —— 与"用户点了取消键"
/// <b>完全同一个值</b>。⇒ 本平台<b>分不出"点了取消"与"按了 Esc"</b>，
/// 与 WinForms 同向、与 GTK3 / GTK4 相反（那两家把 Esc 绑在动作信号上，能分开）。
/// </item>
/// <item>唯一能产生非按钮答案的是<b>程序化</b>的 <c>NSApplication.AbortModal()</c>
/// （回报 <c>NSModalResponse.Cancel</c> = <c>0</c>）—— 本桥<b>从不调用它</b>，
/// 也没有任何用户手势能触发它。</item>
/// </list>
/// <para>
/// ⇒ <b>四家同结论、四种成因</b>：WinUI"两个信号被合并成 <c>None</c>"、
/// WinForms"被合并成 <c>Cancel</c>"、Wasm"两个答案共用一个 <c>bool</c>"、
/// iOS"根本没有第二个信号"，而 macOS 是"<b>第二个信号存在，但只有程序能发，用户发不出</b>"。
/// 处置同样是<b>如实降级，不编启发式</b>：桥仍然如实实现 <c>None</c> 那条分支
/// （它对应"会话被中止"这个真实状态），只是如实写明**用户操作产生不了它**。
/// </para>
///
/// <para>
/// <b>★ 呈现路径有两条，按"有没有宿主窗口"分流</b>：
/// </para>
/// <list type="bullet">
/// <item><b>有宿主窗口 → <c>BeginSheet(window, callback)</c></b>：sheet 依附宿主窗口是 macOS 的
/// 正确观感，而且是"提交即返回、完成后回调"的**真异步**形态。</item>
/// <item><b>没有宿主窗口 → <c>RunModal()</c></b>：应用模态，**阻塞**调用线程
/// （但跑的是嵌套事件循环，界面不冻）。</item>
/// </list>
/// <para>
/// ⚠️ <b>第二条与同工程文件对话框的既有规则冲突，这一条是刻意偏离，理由要写清楚</b>：
/// <c>FileDialogHandler</c> 定的是"桥内一律走 <c>Begin</c>/<c>BeginSheet</c>，绝不走 <c>RunModal</c>"。
/// 那条规则成立的前提是<b>存在一个非阻塞的替代品</b> —— <c>NSSavePanel</c> 有
/// <c>Begin</c>（无宿主的应用模态、非阻塞）。而 <c>NSAlert</c> <b>没有</b>这个替代品：
/// 它的 <c>BeginSheet*</c> 系列<b>全都要一个 <c>NSWindow</c></b>（<c>[实测]</c>：
/// <c>BeginSheet(NSWindow)</c> / <c>BeginSheet(NSWindow, Action)</c> /
/// <c>BeginSheet(NSWindow, Action&lt;NSModalResponse&gt;)</c> / <c>BeginSheetAsync(NSWindow)</c> /
/// <c>BeginSheetForResponse(NSWindow, …)</c>，<b>没有一个不带窗口参数</b>）。
/// ⇒ 要么在没有窗口时如实返回 <c>null</c>（消息框弹不出来），要么用阻塞的 <c>RunModal</c>。
/// 本桥选后者，因为"应用一个窗口都没有"是极窄的边角
/// （启动过程中、或所有窗口都关了），而"消息框彻底用不了"是实打实的能力缺失。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（每一档都在下面的映射函数上点名）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Message</c> → <c>MessageText</c>、<c>Detail</c> → <c>InformativeText</c>、
/// <c>Icon</c> → <c>AlertStyle</c>、六个按钮相关的键 → 按钮顺序</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>Title</c> —— 本平台<b>根本没有标题槽位</b>（<c>NSAlert</c> 的基类是
/// <c>Foundation.NSObject</c>、不在 <c>NSWindow</c> 链上；它自己的 15 个公开属性里也没有
/// <c>Title</c>）—— 用空映射登记，让"本桥考虑过这个键"在代码里可查。</description></item>
/// </list>
///
/// <para>
/// ⚠️ <b>本机（Windows）只能做到"编译级 + 单元测试"验证</b> —— Apple 运行时在开发机上跑不起来，
/// 所以 sheet 依附、<c>RunModal</c> 的返回值解释、Esc 到底激活哪个按钮三者都<b>未经实机验收</b>。
/// </para>
/// </summary>
public sealed class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<MessageBoxPlatform>>, IMessageBoxHandler, IMessageBoxPresenter
{
    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    /// <summary>
    /// 配置 → 持有物。
    ///
    /// <para>
    /// ⚠️ <b>六个按钮相关的键指向同一个函数</b>：<c>Buttons</c> / <c>DefaultResult</c> /
    /// 四个 <c>*Text</c> 描述的是<b>同一件事</b>（有哪些按钮 / 每个写什么 / 哪个是默认键），
    /// 而本平台三者最终都落在**同一个按钮序列**上。拆开写就会得到
    /// "先设哪个属性决定最终顺序"的隐蔽缺陷 —— 一个只在特定赋值顺序下复现的 bug。
    /// 那个函数每次都从虚拟视图<b>整套重算重写</b>，于是顺序无关。
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 如实无落地位的一处（登记空映射 + 说明，不是"忘了写"）——
            [nameof(IMessageBox.Title)] = MapTitle,

            // —— 真的落下去的那些 ——
            // 这两个是同一件事（两个原生文本槽位），必须指向同一个函数。
            [nameof(IMessageBox.Message)] = MapText,
            [nameof(IMessageBox.Detail)] = MapText,
            // ★ 这六个是同一件事（有哪些按钮 / 每个按钮写什么 / 默认哪个），必须指向同一个函数。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.DefaultResult)] = MapButtons,
            [nameof(IMessageBox.OkText)] = MapButtons,
            [nameof(IMessageBox.CancelText)] = MapButtons,
            [nameof(IMessageBox.YesText)] = MapButtons,
            [nameof(IMessageBox.NoText)] = MapButtons,

            [nameof(IMessageBox.Icon)] = MapIcon,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>重入护栏：同一实例同时只允许一次呈现（见 <see cref="ShowCoreAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 建立平台元素 —— 一个不持有原生对象的持有物（每次呈现现建一个 <c>NSAlert</c>，
    /// 用完交给系统回收，所以本桥<b>不需要重建、也就不需要重放配置键</b>，
    /// 与 WinForms / GTK3 / Wasm / iOS 四桥同构）。
    /// </summary>
    protected override PlatformView<MessageBoxPlatform> CreatePlatformElement()
    {
        var platform = new MessageBoxPlatform();
        return new PlatformView<MessageBoxPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：持有物不订阅任何事件。</summary>
    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：释放动作已经交给 <c>PlatformView</c>（见 <see cref="CreatePlatformElement"/>），
    /// 而它本身也没有要摘掉的原生对象。
    /// </summary>
    protected override void DisconnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    /// <summary>
    /// 弹一次，等用户点一个按钮。
    ///
    /// <para>
    /// <b>落在 <see cref="IMessageBoxPresenter"/> 上，而不是 <see cref="IMessageBox"/> 里</b>
    /// —— 与文件对话框同构。这是"本质异步、有返回值"的操作，按本框架的异步划线规则
    /// 走 handler 侧能力接口。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 返回值是 <c>null</c>（"这次呈现起不来"）而不是 <c>None</c> ——
    /// 后者会被当成"用户关掉了"，那是个假话。
    /// </para>
    /// </summary>
    public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<MessageBoxResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        // 无宿主退路那条（RunModal）**必须**在主线程上跑，所以这里也要marshal。
        if (dispatcher is null || !dispatcher.IsInvokeRequired) return ShowCoreAsync(owner);

        return dispatcher.InvokeAsync(() => ShowCoreAsync(owner));
    }

    /// <summary>
    /// 真正弹一次。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    ///
    /// <para>
    /// <b>读的全是持有物，不回头读虚拟视图</b> —— 配置总是先落到平台这一侧，
    /// 呈现只读平台侧（全框架一致的那条形状）。
    /// </para>
    /// </summary>
    private async Task<MessageBoxResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null) return null;

        var order = platform.Order;

        // ⚠️ 映射还没跑过时 Order 是 default，Slots 为 null —— 那意味着"一个按钮都放不出来"，
        // 而一个没有按钮的 alert 在 macOS 上<b>走不掉</b>（要么 Task 永远挂着、
        // 要么 RunModal 那条路直接卡住）。所以按"这次呈现起不来"收场，不去赌它。
        // （正常路径下 SetVirtualView 一定跑过全部映射。）
        if (order.Slots is null || order.Slots.Length == 0) return null;

        _isShowing = true;
        try
        {
            var alert = new NSAlert
            {
                // 主文本与次级文本**各占一个原生槽位**（本平台是原生 3/8 之一）——
                // 所以 Detail 不需要追加到正文之后，与 WinForms / WinUI / Wasm / iOS 四桥相反。
                MessageText = platform.MessageText,
                InformativeText = platform.InformativeText,
                AlertStyle = platform.AlertStyle,
            };
            using var appearance = new AppleApplicationAppearance(dark => alert.Window.Appearance = WindowHandler.AppearanceFor(dark));

            // ★ 顺序即默认键：下标 0 的那个就是回车会激活的按钮（macOS 的约定）。
            // 顺序由 MessageBoxButtonOrder 算好，这里只负责照单加。
            foreach (var slot in order.Slots) alert.AddButton(slot.Text);

            var window = MacOwnerWindowResolver.Resolve(owner);

            if (window is not null)
            {
                // ★ 回调参数已经是 NSModalResponse（不是 nint）—— `BeginSheet(NSWindow, Action<NSModalResponse>)`
                // 这个重载是绑好类型的，所以这条路径不需要那次显式转换。
                var completion = new TaskCompletionSource<MessageBoxResult>();
                alert.BeginSheet(window, response => completion.TrySetResult(Translate(order, response)));
                return await completion.Task.ConfigureAwait(true);
            }

            // ⚠️ 没有宿主窗口 ⇒ 只剩应用模态这条路，而它**是阻塞的**（跑嵌套事件循环）。
            // 这是本桥与文件对话框唯一一处刻意的规则偏离，理由见类型注释。
            // 注意：RunModal() 返回的是 IntPtr（nint），要按 NSAlertButtonReturn 解释，见 Translate。
            return Translate(order, (NSModalResponse)alert.RunModal());
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。
            // 这里兜住的是"宿主没装配好 / AppKit 拒绝这次呈现"之类的意外。
            return null;
        }
        finally
        {
            _isShowing = false;

            // ⚠️ 刻意**不** Dispose 那个 alert：它可能正在被系统拆卸（sheet 还在屏幕上）。
            // 它是每次呈现现造的短命对象，交给 GC 回收即可
            // （与 FileDialogHandler 对面板的处理、iOS 桥对 alert 的处理同款）。
        }
    }

    /// <summary>
    /// 原生响应码 → 契约结果。
    ///
    /// <para>
    /// <b>★★ 本桥最关键的一次解释，需要实机验证</b>：
    /// <c>NSAlert</c> 的按钮响应码是 <b>1000 + 按钮下标</b>（<c>[实测]</c>：
    /// <c>NSAlertButtonReturn.First = 1000</c> / <c>Second = 1001</c> / <c>Third = 1002</c>）。
    /// 它<b>不是</b> <c>NSModalResponse.OK</c>（= <c>1</c>）—— 后者是<b>另一套</b>通用模态响应码
    /// （<c>OK = 1</c> / <c>Cancel = 0</c> / <c>Stop = -1000</c> / <c>Abort = -1001</c> /
    /// <c>Continue = -1002</c>），由 <c>NSApplication.RunModalForWindow</c> /
    /// <c>StopModalWithCode</c> 那一族使用。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>两套枚举长得很像、名字也像，混用不会编译错、也不会抛</b> ——
    /// 后果是"永远报 <c>None</c>"（把 1000 当成越界）或"永远报第一个按钮"。
    /// 这正是为什么它必须单列一条待验、并在真机上按一遍。
    /// </para>
    ///
    /// <para>
    /// <b>下标用算术而不是枚举成员</b>：<c>NSAlertButtonReturn</c> 只命名了三个
    /// （<c>First</c>/<c>Second</c>/<c>Third</c>），但 Apple 的约定是
    /// "第四个按钮是 <c>Third + 1</c>" —— 本契约的按钮数上限是 3，所以够用；
    /// 写算术是为了让"三个以上"这件事不至于静默错位。
    /// </para>
    ///
    /// <para>
    /// <b>越界一律 <c>None</c></b>，而它有一条真实来源：<c>NSModalResponse.Cancel</c>（<c>0</c>）
    /// 表示"这次模态会话被程序化中止了"（<c>AbortModal</c>），不是一个按钮的答案。
    /// 用户操作产生不了它（见类型注释那条"<c>None</c> 不可达"）。
    /// </para>
    /// </summary>
    private static MessageBoxResult Translate(MessageBoxButtonOrder order, NSModalResponse response)
    {
        var index = (int)((long)response - FirstButtonReturn);

        return order.ResultAt(index);
    }

    /// <summary>
    /// 按钮响应码的基数。<b>从枚举取而不是写字面量 1000</b> —— 让"这个数字从哪来"可查，
    /// 将来绑定里改名了会编译报错而不是静默错位。
    /// </summary>
    private static readonly long FirstButtonReturn = (long)NSAlertButtonReturn.First;

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IMessageBox.Title"/> —— <b>如实无落地位</b>，空映射。
    ///
    /// <para>
    /// ⚠️ <b>这是预期，不是漏了。</b> 本平台<b>根本没有标题槽位</b>（<c>[实测]</c> 两条：
    /// ① <c>NSAlert</c> 的<b>基类是 <c>Foundation.NSObject</c></b>，<b>不在 <c>NSWindow</c> 链上</b>
    /// ⇒ 没有继承来的 <c>Title</c>；② 它<b>自己的</b>属性表里（15 个公开成员，逐个看过）
    /// 也没有 <c>Title</c>）。
    /// </para>
    ///
    /// <para>
    /// ⚠️⚠️ <b>绝不许"顺手"把 <c>Title</c> 塞进 <c>MessageText</c></b>：
    /// 那是<b>主文本槽位</b>，契约的 <see cref="IMessageBox.Message"/> 要落在那里，
    /// 两者会抢同一个原生属性（结果取决于赋值顺序），而且对话框正文里会多出一行
    /// 应用没打算当正文的字。GTK4 那一格当初就是这么填错的。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 唯一的技术性候选是 <c>NSAlert.Window</c>（<c>[实测]</c> 是 <c>NSPanel</c>，
    /// 而 <c>NSPanel : NSWindow</c>、<c>NSWindow.Title</c> 确实可写）—— 但那是
    /// <b>面板的窗口装饰</b>、不是"这个警报的标题"；而且主推路径是 <b>sheet</b>
    /// （sheet 没有标题栏），写进去在 sheet 上<b>根本看不见</b>。⇒ <b>不取</b>。
    /// </para>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box)
    {
        // 故意空着：本平台没有标题落地位（理由见上，已核实，不是遗漏）。
    }

    /// <summary>
    /// 主文本与次级文本 → <c>MessageText</c> / <c>InformativeText</c>。
    ///
    /// <para>
    /// ★ <b>本平台两个槽位都是原生的</b>，所以这里不需要合成 ——
    /// 与 WinForms / WinUI / Wasm / iOS 那四桥（<c>Detail</c> 只能追加到正文之后）<b>相反</b>，
    /// 与 GTK3 / GTK4 同向。这也是本桥<b>不需要</b> <c>MessageBoxText</c> 那个纯函数的原因。
    /// </para>
    ///
    /// <para>
    /// <c>null</c> 归一成空串：<c>MessageText</c> 与 <c>InformativeText</c> 收 <c>null</c>
    /// 在绑定里等于"清空"，但本桥的持有物用非空 <c>string</c> 承载（<c>string.Empty</c> = 没给），
    /// 于是呈现时永远给的是确定的值，不依赖"绑定怎么处理 nil"。
    /// </para>
    /// </summary>
    private static void MapText(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.MessageText = box.Message ?? string.Empty;
        platform.InformativeText = box.Detail ?? string.Empty;
    }

    /// <summary>
    /// 按钮组合 + 四个文案 + 默认键 → <b>一串有序的按钮槽位</b>。
    ///
    /// <para>
    /// 六个键共用这一个函数（理由见 <see cref="MessageBoxMapper"/>）。
    /// 顺序**有语义**：下标 0 就是默认键。算法与"取消槽永不排第一"的规则
    /// 全在 <see cref="MessageBoxButtonOrder.Create"/> 上，本函数只负责搬运。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Order = MessageBoxButtonOrder.Create(box);
    }

    /// <summary>
    /// <see cref="IMessageBox.Icon"/> → <c>NSAlert.AlertStyle</c>。
    ///
    /// <para>
    /// <c>NSAlertStyle</c> 只有三档（<c>Warning = 0</c> / <c>Informational = 1</c> /
    /// <c>Critical = 2</c>，<c>[实测]</c>），契约却有五档 ⇒ <b>必然撞车</b>：
    /// </para>
    /// <list type="bullet">
    /// <item><c>None</c> → <c>Informational</c>：本平台<b>撤不掉图标</b>（没有"无图标"档）。
    /// 这是约定的降级，<b>不做兜底</b>（不自绘、也不去动 <c>Icon</c> 属性）。</item>
    /// <item><c>Question</c> → <c>Informational</c>：没有对应档位，且微软自家 HIG 也已不建议用问号图标。</item>
    /// <item><c>Information</c> → <c>Informational</c>、<c>Warning</c> → <c>Warning</c>、
    /// <c>Error</c> → <c>Critical</c>。</item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>不碰 <c>NSAlert.Icon</c></b>：它确实存在且可写（<c>NSImage</c>），
    /// 但设了它就<b>脱离"语义图标"</b>了（变成应用自己贴的一张图），
    /// 与 <see cref="MessageBoxIcon"/> 的语义不是一回事。本轮只设 <c>AlertStyle</c>。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.AlertStyle = box.Icon switch
        {
            MessageBoxIcon.Warning => NSAlertStyle.Warning,
            MessageBoxIcon.Error => NSAlertStyle.Critical,

            // None / Information / Question 三档都落在这里（撞车的两档见上）。
            _ => NSAlertStyle.Informational,
        };
    }
}
