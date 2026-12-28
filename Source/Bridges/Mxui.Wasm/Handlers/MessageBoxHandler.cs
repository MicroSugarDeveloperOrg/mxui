// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名
// （类声明处的 `ViewHandler<...>` 能写短名，是因为 namespace 嵌套在那儿生效；文件级 using 不在其中）。
// 所以这里与其余各桥一样写全限定名。
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Wasm.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="IMessageBox"/> 的 Wasm（浏览器）实现：落到 <c>window.alert</c> / <c>window.confirm</c>
/// 上，由 <see cref="IMessageBox.Buttons"/> 决定调哪一个。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：承载它的
/// <c>window.alert</c> / <c>window.confirm</c> 是 DOM 自带的东西，入口就在本工程自己的
/// <c>mxui.js</c> / <c>DomApiInterop</c> 里，没有额外的包要拖进来。
/// </para>
///
/// <para>
/// <b>★ 平台元素是一个"持有物"，不是原生对话框对象</b>（与 WinForms 桥同因，
/// 两者情况相同）：两个原语都是<b>全局函数</b>，
/// 没有实例可持有。完整说明见 <see cref="MessageBoxPlatform"/>。
/// </para>
///
/// <para>
/// <b>★★ 本桥最重要的平台事实：<see cref="MessageBoxResult.None"/> 在本平台不可达。</b>
/// 两个原语<b>都只产出"按钮的答案"</b>：
/// <list type="bullet">
/// <item><c>alert</c> 没有返回值 ⇒ 恒为 <see cref="MessageBoxResult.Ok"/>；</item>
/// <item><c>confirm</c> 返回一个 <c>bool</c> ⇒ 恒为两个答案之一。</item>
/// </list>
/// 而"没有按钮语义的关闭"（Esc / 点关闭）在浏览器里就是<b>返回 <c>false</c></b> ——
/// 与用户真的点了取消键<b>完全同一个信号</b>，没有任何第二个信号可以把它拆开。
/// ⇒ 本桥把 Esc 也算进第二个键的结果里（<c>OkCancel</c> 上是
/// <see cref="MessageBoxResult.Cancel"/>、<c>YesNo</c> 上是
/// <see cref="MessageBoxResult.No"/>）。
/// <b>这与 WinForms 同族、但比它更细</b>：WinForms 是"一律并进 <c>Cancel</c>"，
/// 本平台是"并进当前组合的第二个键"。处置同样是<b>如实降级，不编启发式</b>
/// （"返回得太快就当成 Esc"那种）。
/// </para>
///
/// <para>
/// <b>★ 两者都是同步阻塞的，而且阻塞整个标签页</b>（不只是我们的事件回调）——
/// 所以 <see cref="ShowAsync"/> 返回一条<b>已完成</b>的 <c>Task</c>（与 WinForms 同类），
/// 但"不阻塞调用方"这条在这里<b>做不到</b>：浏览器就是这么设计的。如实写进注释，
/// 不假装成异步。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（每一档都在下面的映射函数上点名）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Message</c> 与 <c>Detail</c>（<b>同一个函数</b>，合成一段正文，
/// 见 <see cref="MessageBoxText"/>）／<c>Buttons</c>（算成
/// <see cref="MessageBoxCallPlan"/>：调哪个原语 + 两个答案各翻成什么）</description></item>
/// <item><term>如实无落地位（四处，都登记空映射 + 说明）</term>
/// <description><c>Title</c>（浏览器把两个原语画在自己的界面里，没有标题栏可设）、
/// <c>Icon</c>（图标固定）、四个文案属性（按钮上的字由浏览器按当前语言自绘）、
/// <c>DefaultResult</c>（<c>confirm</c> 的默认键由浏览器定，网页没有入口）</description></item>
/// </list>
///
/// <para>
/// </para>
/// </summary>
public sealed class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<MessageBoxPlatform>>, IMessageBoxHandler, IMessageBoxPresenter
{
    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    /// <summary>
    /// 配置 → 持有物。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘 / 文件对话框等非布局对象同一处理：上游那几个键对不是 <c>IView</c> 的虚拟视图
    /// 是空操作，链上来是为了让本对象也能被全局规则覆盖，而不是另起一套生命周期）。
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            // 这两个是同一件事（合起来写一段正文），必须指向同一个函数。
            [nameof(IMessageBox.Message)] = MapText,
            [nameof(IMessageBox.Detail)] = MapText,
            [nameof(IMessageBox.Buttons)] = MapButtons,

            // —— 如实无落地位的四处（登记空映射 + 说明，不是"忘了写"）——
            [nameof(IMessageBox.Title)] = MapTitle,
            [nameof(IMessageBox.Icon)] = MapIcon,
            [nameof(IMessageBox.DefaultResult)] = MapDefaultResult,
            [nameof(IMessageBox.OkText)] = MapButtonText,
            [nameof(IMessageBox.CancelText)] = MapButtonText,
            [nameof(IMessageBox.YesText)] = MapButtonText,
            [nameof(IMessageBox.NoText)] = MapButtonText,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素 —— 一个不持有任何 DOM 元素的持有物（两个原语不需要元素，
    /// 也没有"用过就不能再用"这回事，所以本桥<b>不需要重建、也就不需要重放配置键</b>，
    /// 与 WinForms / GTK3 两桥同构）。
    /// </summary>
    protected override PlatformView<MessageBoxPlatform> CreatePlatformElement()
    {
        var platform = new MessageBoxPlatform();
        return new PlatformView<MessageBoxPlatform>(platform, nint.Zero, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：持有物不订阅任何事件。</summary>
    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：释放动作已经交给 <c>PlatformView</c>（见 <see cref="CreatePlatformElement"/>），
    /// 而它本身也没有要摘掉的 DOM 元素。
    /// </summary>
    protected override void DisconnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的消息框。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现消息框并等用户点按钮，返回结果。三条出路的语义写在
    /// <see cref="IMessageBoxPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：本平台是<b>单线程</b>的（浏览器端的 .NET 只有一条线程，
    /// C# 代码与 JS 事件回调共用它，见 <c>MxuiDispatcher</c>），
    /// 所以不存在"跨线程触碰 DOM"这回事，<c>IsInvokeRequired</c> 恒为 <c>false</c>。
    /// 下面仍然写了一次调度器判断：它在本平台<b>永远走不到那条分支</b>，
    /// 但保持与其余七桥同一形状，是为了将来若开启 WASM 多线程（<c>WasmEnableThreads</c>），
    /// 这里不需要改结构就已经是对的。
    /// </para>
    ///
    /// <para>
    /// <b>返回值是一条已完成的 <c>Task</c></b>：<c>alert</c> / <c>confirm</c> 是同步阻塞的，
    /// 调用返回时用户已经操作完了，结果<b>当场就在手上</b>。
    /// 按框架的异步划线规则，这里<b>刻意不套 <c>TaskCompletionSource</c></b> ——
    /// 那会把一个"早就拿到"的结果包装成一次假等待。
    /// </para>
    ///
    /// <para>
    /// <b>owner 被整体忽略</b>（契约里点名的唯一一处）：浏览器里没有"模态对话框依附某窗口"
    /// 这回事 —— <c>alert</c> / <c>confirm</c> 挂在 <c>window</c> 上，没有宿主窗口的概念。
    /// 所以下面调用 <see cref="ShowCore"/> 时<b>根本不往下传</b>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 返回值是 <c>null</c>（"这次呈现起不来"）而不是 <c>None</c> ——
    /// 后者会被当成"用户关掉了"，那是个假话。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这个位在本平台当前是走不到的</b>：两个原语阻塞整个标签页，
    /// 于是"呈现期间"不可能有别的 C# 代码跑起来。留着它有两个理由：
    /// ① 与其余七桥同一形状，对照时不必先想"这一桥为什么没有"；
    /// ② 将来若 JS 侧换成非阻塞实现（或开启 <c>WasmEnableThreads</c>），
    /// 这里<b>不需要改结构就已经是对的</b>。与 <c>FileDialogHandler</c> 保留
    /// 那一次调度器判断是同一个姿态。
    /// </para>
    /// </summary>
    public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<MessageBoxResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        if (dispatcher is null || !dispatcher.IsInvokeRequired) return Task.FromResult(ShowCore());

        return dispatcher.InvokeAsync(() => ShowCore());
    }

    /// <summary>
    /// 真正弹一次。<b>绝不抛</b>：起不来就是 <c>null</c>。
    ///
    /// <para>
    /// <b>读的全是持有物，不回头读虚拟视图</b> —— 配置总是先落到平台这一侧，
    /// 呈现只读平台侧（全框架一致的那条形状）。
    /// </para>
    /// </summary>
    private MessageBoxResult? ShowCore()
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null) return null;

        _isShowing = true;
        try
        {
            var plan = platform.Plan;

            // 一键确定：走 alert，没有第二个答案可读（所以这里只读 TrueResult）。
            if (!plan.IsConfirm)
            {
                DomApiInterop.ShowAlert(platform.Message);
                return plan.TrueResult;
            }

            // 两个键：confirm 的 bool 按槽位翻 —— 翻法在 MessageBoxCallPlan 里，
            // 这里不做任何"按文案猜"的事（文案在浏览器上本来就给不出去）。
            return DomApiInterop.ShowConfirm(platform.Message)
                ? plan.TrueResult
                : plan.FalseResult;
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。这里兜住的都是
            // JS 互操作层的意外（window.alert / window.confirm 被宿主脚本替换掉了…）。
            // ⚠️ 注意区分：**用户操作本身**永远不会走到这里 ——
            // 沙箱 iframe 抑制模态时浏览器不抛异常，而是让函数立刻返回
            // （见 mxui.js 里那一段说明），所以那种情形会落到"报成按钮的答案"上，
            // 不是 null。这是浏览器的行为，桥分辨不了。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IMessageBox.Message"/> 与 <see cref="IMessageBox.Detail"/>
    /// → 持有物上那一段合成好的正文。<b>两个键指向同一个函数</b>：
    /// 它们写的是同一个字段，各写一半就会得到"先设哪个属性决定最终正文"的隐蔽缺陷。
    ///
    /// <para>
    /// 合成规则（含"两个空都不能留下痕迹"）见 <see cref="MessageBoxText.Compose"/>。
    /// 两边都从虚拟视图<b>整套重算</b>，所以顺序无关。
    /// </para>
    /// </summary>
    private static void MapText(IMessageBoxHandler handler, IMessageBox box)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        platform.Message = MicroSugar.Mxui.MessageBoxText.Compose(box.Message, box.Detail);
    }

    /// <summary>
    /// <see cref="IMessageBox.Buttons"/> → 持有物上的 <see cref="MessageBoxCallPlan"/>
    /// （调哪个原语 + 两个答案各翻成什么）。
    ///
    /// <para>
    /// ⚠️ <b>本桥只有这一个键指向本函数</b>，与 WinForms 桥"<c>Buttons</c> +
    /// <c>DefaultResult</c> 同指一处"<b>不同</b>：那边 <c>DefaultResult</c> 真的有落地位
    /// （<c>MessageBoxDefaultButton</c>），本平台<b>没有"默认按钮"这个概念</b>可设，
    /// 所以它是空映射（见 <see cref="MapDefaultResult"/>）。
    /// 既然没有第二个键会写同一个字段，也就不存在赋值顺序问题。
    /// </para>
    ///
    /// <para>
    /// 四个文案属性同理不并进来：它们在浏览器上<b>给不出去</b>。
    /// 把它们指向本函数会让人以为"改文案能影响这次呈现"，那是假的。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        platform.Plan = MessageBoxCallPlan.Create(box);
    }

    /// <summary>
    /// <see cref="IMessageBox.Title"/>：<b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 理由不是"没查到"：<c>alert</c> / <c>confirm</c> 弹出的框是<b>浏览器自己的界面</b>，
    /// 标题栏归浏览器（很多实现连标题栏都没有，只在框里显示来源域名）。
    /// 网页没有任何属性可以影响它。所以这里连"兜底成别的什么"都无从谈起 ——
    /// <b>尤其不能顺手塞进正文</b>（那正是 GTK4 / GTK3 两桥核实过的坑：
    /// 会与 <see cref="IMessageBox.Message"/> 抢同一个槽位、并让正文多出一行）。
    /// </para>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box) { }

    /// <summary>
    /// <see cref="IMessageBox.Icon"/>：<b>本平台如实无落地位，空映射</b>。
    /// 图标由浏览器按它自己的设计画（通常是纯文字框，没有图标），
    /// 而且不同浏览器画法还不一样 —— 网页没有入口。
    /// 契约对 <c>Icon</c> 的口径就是"4/8 有落地位，其余如实忽略、<b>不在代码里做兜底</b>"
    /// （不自绘一个图标贴上去），这里是那 4/8 之外的一档。
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box) { }

    /// <summary>
    /// <see cref="IMessageBox.DefaultResult"/>：<b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// <c>confirm</c> 的默认键（按回车时算哪个）由<b>浏览器</b>定，网页没有入口可设；
    /// <c>alert</c> 只有一个键，更无从谈起。契约对此的写法就是
    /// "<b>Android 与 Wasm 没有『默认按钮』这个概念</b>，如实忽略"。
    /// </para>
    /// </summary>
    private static void MapDefaultResult(IMessageBoxHandler handler, IMessageBox box) { }

    /// <summary>
    /// 四个文案属性（<c>OkText</c> / <c>CancelText</c> / <c>YesText</c> / <c>NoText</c>）：
    /// <b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// <b>这是预期，不是漏了</b>：按钮上的字由浏览器按<b>用户当前的语言</b>自绘
    /// （中文浏览器上就是"确定 / 取消"），网页碰不到它 —— 这正是
    /// <b>只有 WinForms 与 Wasm 是"系统给文案"</b>的原因。
    /// 于是调用方给的文案在本平台<b>给不出去</b>：按钮照常出现、语义照常正确，
    /// 只是字是系统的。失败模式良性，与 <c>IsMessageMarkup</c> 那种"显示错误内容"完全不同。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 四个键<b>共用这一个空函数</b>（而不是各写一个）：它们无落地位的理由
    /// <b>是同一条</b>。与 <c>FileDialogHandler</c> 里那五个各写一个的情况不同 ——
    /// 那边的五个是五条不同的理由（标题 / 起始目录 / 起点抽象 / 呈现方式 / 确认按钮字），
    /// 逐个写下来才有信息量。
    /// </para>
    /// </summary>
    private static void MapButtonText(IMessageBoxHandler handler, IMessageBox box) { }
}
