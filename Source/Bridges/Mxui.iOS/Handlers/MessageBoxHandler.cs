// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名
// （类声明处的 `ViewHandler<...>` 能写短名，是因为 namespace 嵌套在那儿生效；文件级 using 不在其中）。
// 所以这里与其余各桥一样写全限定名。
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.iOS.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="IMessageBox"/> 的 iOS 实现：落到 <c>UIAlertController</c>
/// （<c>UIAlertControllerStyle.Alert</c>）上，按钮是逐个 <c>AddAction</c> 加进去的
/// <c>UIAlertAction</c>。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>UIAlertController</c>
/// 就在 <c>UIKit</c> 里，随本工程的目标框架（<c>net10.0-ios</c>）一起到手，没有额外的包。
/// </para>
///
/// <para>
/// <b>★ 平台元素是一个"持有物"，不是原生对话框对象</b>（与 WinForms / GTK3 / Wasm 三桥同因，
/// 但本桥的理由是两条：<c>AddAction</c> 只追加、<c>Actions</c> 只读，没有清空入口；
/// 而 <c>UIAlertAction.Title</c> 只读 ⇒ 文案一改就得整体重建动作）。
/// 完整说明见 <see cref="MessageBoxPlatform"/>。
/// </para>
///
/// <para>
/// <b>★★ 本桥最重要的平台事实：<see cref="MessageBoxResult.None"/> 在本平台不可达。</b>
/// 三条理由（前两条来自 API 形状、第三条来自本桥的显式守卫）：
/// </para>
/// <list type="number">
/// <item><b>结果只有一条通道</b>：<c>UIAlertController</c> <b>刻意没有</b>"被关掉"的回调
/// （对比 Android 的 <c>SetOnCancelListener</c> / <c>SetOnDismissListener</c>）——
/// 平台用 API 形状说明"<c>.Alert</c> 只能通过某个动作离开"。</item>
/// <item><b><c>.Alert</c> 样式没有"不点按钮就消失"的手段</b>：没有 Esc、点对话框外部不关闭、
/// 也没有下滑手势（那些是 <c>.ActionSheet</c> / popover / sheet 的行为，
/// 而本桥固定用 <c>.Alert</c>，见 <see cref="IMessageBox"/> 的语义）。
/// </item>
/// <item><b>本桥另外显式把 <c>ModalInPresentation</c> 设成 <c>true</c></b>，
/// 于是"交互式关闭"这条路<b>在结构上</b>被堵死 —— 把上面那条从"平台大概不会"
/// 变成"我们保证了不会"。</item>
/// </list>
/// <para>
/// ⇒ <b>与 WinForms / Wasm 同族</b>（那两家也报不出 <c>None</c>），
/// 只是成因不同：那两家是"两个信号被合并成一个"，本平台是"根本没有第二个信号"。
/// 处置同样是<b>如实降级，不编启发式</b>。
/// </para>
///
/// <para>
/// ⚠️ <b>残留风险（如实记下）</b>：若应用<b>程序化</b>地把这个 alert 关掉
/// （<c>DismissViewController</c>），那条 <c>Task</c> 会<b>永远挂着</b> ——
/// <c>ModalInPresentation</c> 拦不住程序化关闭，而本平台没有不侵入的侦测手段
/// （唯一的候选 <c>UIAdaptivePresentationControllerDelegate.DidDismiss</c>
/// 只对"用户交互式关闭"回调，且设它会<b>抢掉系统自己的自适应呈现代理</b>）。
/// 列为待验收项。
/// </para>
///
/// <para>
/// <b>配置键的处理分两档</b>（每一档都在下面的映射函数上点名）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Title</c>（<b>本平台真有标题槽位</b>，不像 GTK4 / macOS / Wasm）、
/// <c>Message</c> 与 <c>Detail</c>（<b>同一个函数</b>，合成一段正文，见 <see cref="MessageBoxText"/>）、
/// <c>Buttons</c> + <c>DefaultResult</c> + 四个 <c>*Text</c>
/// （<b>六个键指向同一个 <c>MapButtons</c></b>，见那个函数的说明）</description></item>
/// <item><term>如实无落地位（一处）</term>
/// <description><c>Icon</c> —— <c>UIAlertController</c> 的类型上<b>没有</b>图标属性
/// （<c>Severity</c> 是 iOS 16+ 的"关键警报"，需要额外授权，不是语义图标）。
/// 登记空映射 + 说明"这是预期，不是漏了"。</description></item>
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
            [nameof(IMessageBox.Title)] = MapTitle,
            // 这两个是同一件事（合起来写一段正文），必须指向同一个函数。
            [nameof(IMessageBox.Message)] = MapText,
            [nameof(IMessageBox.Detail)] = MapText,
            // ★ 这六个是同一件事（有哪些按钮 / 每个按钮写什么 / 默认哪个），必须指向同一个函数。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.DefaultResult)] = MapButtons,
            [nameof(IMessageBox.OkText)] = MapButtons,
            [nameof(IMessageBox.CancelText)] = MapButtons,
            [nameof(IMessageBox.YesText)] = MapButtons,
            [nameof(IMessageBox.NoText)] = MapButtons,

            // —— 如实无落地位的一处（登记空映射 + 说明，不是"忘了写"）——
            [nameof(IMessageBox.Icon)] = MapIcon,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素 —— 一个不持有原生对象的持有物（每次呈现现建一个 <c>UIAlertController</c>，
    /// 用完交给系统回收，所以本桥<b>不需要重建、也就不需要重放配置键</b>，
    /// 与 WinForms / GTK3 / Wasm 三桥同构）。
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

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的消息框。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现消息框并等用户点按钮，返回结果。三条出路的语义写在
    /// <see cref="IMessageBoxPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：UIKit 的一切都必须在 UI 线程上做，所以不在 UI 线程时经
    /// <c>IMxuiDispatcher.InvokeAsync</c> 把<b>整段</b>操作封送过去 ——
    /// 用的是收 <c>Func&lt;Task&lt;T&gt;&gt;</c> 的那个重载，于是"等用户点按钮"这段时间
    /// 仍然<b>不占用</b> UI 线程（与同工程的 <c>FileDialogHandler</c> 同款）。
    /// </para>
    ///
    /// <para>
    /// <b>本桥是真异步</b>：结果由 <c>UIAlertAction</c> 的回调送回来，
    /// 所以 <see cref="Task"/> 完成<b>依据的是"用户点了某个动作"这个事件</b>
    /// （框架异步划线的第三条判据），不是"包装了一个早就拿到的值"。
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

        var plan = platform.Plan;

        // ⚠️ 映射还没跑过时 Plan 是 default，Slots 为 null —— 那意味着"一个按钮都放不出来"，
        // 而一个没有按钮的 alert 在 iOS 上<b>没法离开</b>（Task 会永远挂着）。
        // 所以按"这次呈现起不来"收场，不去赌它。（正常路径下 SetVirtualView 一定跑过全部映射。）
        if (plan.Slots is null || plan.Slots.Length == 0) return null;

        // ★ 宿主是"必需"而不是"归属提示"：iOS 的一切呈现都要一个 UIViewController，
        // 契约允许的"退回无宿主的模态呈现"这条路在本平台客观不存在。
        var presenter = IOSPresenterResolver.Resolve(owner);
        if (presenter is null) return null;

        // ⚠️ 没上屏的 presenter 弹不出来，而且**是静默失败**（系统只往控制台刷一行
        // "whose view is not in the window hierarchy"），于是这次呈现会永远挂着 ——
        // 所以先判一次，判不过就按"起不来"收场。
        if (presenter.ViewIfLoaded?.Window is null) return null;

        _isShowing = true;
        try
        {
            var completion = new TaskCompletionSource<MessageBoxResult>();

            var alert = UIAlertController.Create(platform.Title, platform.Message, UIAlertControllerStyle.Alert);
            using var appearance = new AppleApplicationAppearance(dark => alert.OverrideUserInterfaceStyle = SafeAreaContentHost.StyleFor(dark));

            // ★ 把"只能靠某个动作离开"从"平台大概如此"变成"我们保证了如此"：
            // 设了它，交互式关闭（下滑）这条路在结构上不通 ⇒ 那条 Task 不可能因为
            // "用户没点按钮就消失了"而永远挂着。理由见类型注释第 3 条。
            alert.ModalInPresentation = true;

            // 哪个动作当 PreferredAction（"回车键"落在它上面）。
            // 规则与"取消槽永远不当默认"的理由都在 MessageBoxActionPlan.IsDefaultOf 上。
            UIAlertAction? preferred = null;

            foreach (var slot in plan.Slots)
            {
                // ⚠️ 闭包捕获的是**本轮**的 result（声明在循环体内，每轮一个新变量）——
                // 写成循环外的变量会让所有动作都回报最后一个按钮的结果。
                var result = slot.Result;

                var action = UIAlertAction.Create(
                    slot.Text,
                    slot.IsCancelStyle ? UIAlertActionStyle.Cancel : UIAlertActionStyle.Default,
                    _ => completion.TrySetResult(result));

                alert.AddAction(action);

                if (slot.IsDefault) preferred = action;
            }

            if (preferred is not null) alert.PreferredAction = preferred;

            presenter.PresentViewController(alert, animated: true, completionHandler: null);

            return await completion.Task.ConfigureAwait(true);
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。
            // 这里兜住的是"宿主没装配好 / UIKit 拒绝这次呈现"之类的意外。
            return null;
        }
        finally
        {
            _isShowing = false;

            // ⚠️ 刻意**不** Dispose 那个 alert：它可能正在被系统拆卸。
            // 它是每次呈现现造的短命对象，交给 GC 回收即可（与 FileDialogHandler 对选择器的处理同款）。
        }
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IMessageBox.Title"/> → 持有物上的标题。
    ///
    /// <para>
    /// <b>本平台真有标题槽位</b>：
    /// <c>UIAlertController.Title</c> 是可读写的，而且会显示成对话框顶部那行粗体字。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不要因为"别处都没有标题"就把这里也登记成空映射</b> ——
    /// 那会让 iOS 白白丢掉一个真有落地位的成员；反过来也<b>不要</b>把它写进
    /// <c>Message</c>（那是主文本槽位，两者会抢同一个原生属性）。
    /// </para>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        platform.Title = box.Title;
    }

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
    /// <c>Buttons</c> + <c>DefaultResult</c> + 四个 <c>*Text</c>
    /// → 持有物上的 <see cref="MessageBoxActionPlan"/>（有序的动作槽）。
    ///
    /// <para>
    /// <b>★ 为什么六个键指向本函数</b>：它们写的是同一件事的三面 ——
    /// "有哪些按钮"（<c>Buttons</c>）、"每个按钮写什么"（四个 <c>*Text</c>）、
    /// "默认哪个"（<c>DefaultResult</c>）。其中<b>默认动作的合法取值依赖当前是哪一组按钮</b>
    /// （<c>Buttons = Ok</c> 时「否」不存在，把默认结果设成 <c>No</c> 是没有意义的），
    /// 所以按钮集合一变，默认动作必须跟着重算。拆开写就会得到
    /// "先设哪个属性决定最终状态"的隐蔽缺陷 —— 一个只在特定赋值顺序下复现的 bug。
    /// </para>
    ///
    /// <para>
    /// <b>每次都从虚拟视图整套重算重写</b>，于是顺序无关、复用的持有物上也不会留下半个状态。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>只读本组用得到的文案属性</b>（对七桥的统一要求）；
    /// <c>null</c> 与空串都归一成兜底、纯空白不归一；<b>绝不拿文案反推结果语义</b>
    /// （文案可被应用任意改写）。三条都在 <see cref="MessageBoxActionPlan"/> 里落实。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        platform.Plan = MessageBoxActionPlan.Create(box);
    }

    /// <summary>
    /// <see cref="IMessageBox.Icon"/> → <b>没有落地位</b>。这是<b>预期，不是漏了</b>。
    ///
    /// <para>
    /// 这里把本契约的这一项单列成"唯一'设了没反应'的成员"，而 iOS 是
    /// <b>无此属性</b>的 4/8 之一：<c>UIAlertController</c> 的类型上没有任何图标属性
    /// （<c>[实测]</c> 属性表逐个看过）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 有一个容易误认的邻居：<c>UIAlertController.Severity</c>（<c>Default</c> / <c>Critical</c>）
    /// —— 那是 <b>iOS 16+ 的"关键警报"</b>，需要额外的 entitlement 授权，
    /// 语义是"这个警报很严重"而不是"画个警告图标"。<b>不拿它顶替 <c>Icon</c></b>。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box) { }
}
