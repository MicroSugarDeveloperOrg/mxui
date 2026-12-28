using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名
// （类声明处的 `ViewHandler<...>` 能写短名，是因为 namespace 嵌套在那儿生效；文件级 using 不在其中）。
// 所以这里与 TrayIconHandler / FileDialogHandler 一样写全限定名。
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.WinUI.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="IMessageBox"/> 的 WinUI 实现：承载对象是
/// <c>Microsoft.UI.Xaml.Controls.ContentDialog</c>。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>ContentDialog</c> 就在
/// <c>Microsoft.UI.Xaml.Controls</c> 里，随本工程的目标框架一起到手，没有额外的包要拖进来。
/// 所以 <c>ViewHandlerProvider</c> 直接登记它。
/// </para>
///
/// <para>
/// <b>★ 本桥的第一风险：<c>ContentDialog</c> 要求 <c>XamlRoot</c></b>。
/// 没有它就起不来 —— 这与 <c>Popup</c> 的 <c>0x8000FFFF</c> 是<b>同一族问题</b>。
/// 桥的第一行就是"取不到 <c>XamlRoot</c> 就不打开"（与 Popup 的锚点守卫同款），
/// 而<b>不是</b>"试一下看看崩不崩"。见 <see cref="ResolveXamlRoot"/>。
/// </para>
///
/// <para>
/// <b>★ 第二个坑：返回值分不出"按了取消"与"按了 Esc"</b>。
/// <c>ContentDialogResult</c> 只有三个值，包自带 XML 对 <c>None</c> 的原文是
/// <c>"No button was tapped."</c> —— 它把两种情形合并了。
/// 本桥靠 <c>CloseButtonClick</c> 事件把它们分开，完整规则见
/// <see cref="MessageBoxPlatform.CloseButtonPressed"/> 与 <see cref="Translate"/>。
/// </para>
///
/// <para>
/// <b>配置键的处理分三类</b>：
/// </para>
/// <list type="table">
/// <item><term>真的落下去（在映射里）</term>
/// <description><c>Title</c>（<c>object</c>，赋 <c>string</c> 成立）/
/// <c>Message</c> 与 <c>Detail</c>（<b>同一个函数</b>，因为两者合成一个 <c>Content</c>）/
/// <c>Buttons</c> + <c>DefaultResult</c> + 四个文案属性
/// <c>OkText</c> / <c>CancelText</c> / <c>YesText</c> / <c>NoText</c>
/// （<b>全部同一个函数</b>，因为写的是同一批 <c>*ButtonText</c>）</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>Icon</c> —— <c>ContentDialog</c> <b>没有图标属性</b>（<c>[实测]</c>）。
/// <b>刻意不兜底</b>（不往 <c>Content</c> 里塞 <c>FontIcon</c>）：
/// 那会让同一份代码在 WinUI 上多出一个别人没有的图标，破坏语义一致。</description></item>
/// </list>
///
/// <para>
/// <b>★ 按钮文案：调用方给的优先，桥只兜底</b>（2026-09-21 加）。
/// 本桥是"<b>必须自己给按钮文案</b>"的六个平台之一（<c>ContentDialog</c> 不给文案就是没有按钮），
/// 但文案<b>不该由桥独占</b> —— 所以契约上开了 <c>*Text</c> 四个成员，
/// 桥这边把原来的四个常量降级成兜底常量。见 <see cref="Pick"/>。
/// </para>
///
/// <para>
/// </para>
/// </summary>
public sealed class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<MessageBoxPlatform>>, IMessageBoxHandler, IMessageBoxPresenter
{
    /// <summary>
    /// 四个按钮的<b>兜底</b>文案。仅在调用方<b>没给</b>对应文案时使用
    /// （<see cref="IMessageBox.OkText"/> / <c>CancelText</c> / <c>YesText</c> / <c>NoText</c>
    /// 为 <c>null</c> 或空串）。
    ///
    /// <para>
    /// <b>为什么必须由桥自己给</b>：<c>ContentDialog</c> <b>没有</b>"确定 / 取消"这种内置文案，
    /// 三个 <c>*ButtonText</c> 不设就是<b>没有按钮</b>。
    /// </para>
    ///
    /// <para>
    /// <b>★ 2026-09-21 起它们从"唯一来源"降级为"兜底"</b>：契约新增了那四个文案属性，
    /// 调用方可以自己给。原因是八平台里<b>六个必须由桥写按钮文案</b>
    /// （WinUI / GTK3 / GTK4 / iOS / macOS / Android），WinUI 只是其中之一 ——
    /// 只给 WinUI 开特例是错的，所以口子开在契约上。
    /// 这里保留中文兜底，是为了让"不给文案"的应用仍有一个能用的对话框。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>仍然是硬编码，本地化缺口并没有被这次改动填上</b>：兜底文案依旧写死中文。
    /// 这次解决的是"<b>应用能不能改</b>"，不是"框架自己会不会说八国语言"。
    /// 将来接本地化，要改的仍然只有这一处。
    /// </para>
    /// </summary>
    private static string FallbackOk => Localization.ControlTextResources.GetForCurrentApplication("Common.Ok","确定");
    private static string FallbackCancel => Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel","取消");
    private static string FallbackYes => Localization.ControlTextResources.GetForCurrentApplication("Common.Yes","是");
    private static string FallbackNo => Localization.ControlTextResources.GetForCurrentApplication("Common.No","否");

    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘、文件对话框等非布局对象同一处理）。
    ///
    /// <para>
    /// ⚠️ <b>两对键故意指向同一个函数</b>，因为它们在原生侧是<b>同一个属性</b>：
    /// <c>Message</c> 与 <c>Detail</c> 合起来写 <c>Content</c>；
    /// <c>Buttons</c> 与 <c>DefaultResult</c> 合起来决定三个按钮文案 + 默认按钮。
    /// 这样<b>先后顺序不影响结果</b> —— 映射只在属性<b>变化</b>时跑，
    /// 若两对键各写一半，先设哪个就会决定最终状态（一个只在特定赋值顺序下复现的 bug）。
    /// </para>
    ///
    /// <para>
    /// <b>★ 四个文案键也指向 <see cref="MapButtons"/></b>（2026-09-21 加）：它们与
    /// <c>Buttons</c> 写的是<b>同一批原生属性</b>（三个 <c>*ButtonText</c>）。
    /// 单独为一个文案开一个映射函数，就会出现"<c>OkText</c> 与 <c>Buttons</c> 谁后设谁赢"
    /// 的顺序依赖 —— 而且这个 bug 只在特定赋值顺序下复现。
    /// <b>判据是"写的是不是同一个原生属性"，不是"名字像不像一类"。</b>
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IMessageBox.Title)] = MapTitle,
            // 这两个是同一件事（合起来写 Content），必须指向同一个函数。
            [nameof(IMessageBox.Message)] = MapText,
            [nameof(IMessageBox.Detail)] = MapText,
            // 这六个也是同一件事（一起决定三个按钮槽的文案 + 默认按钮）。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.DefaultResult)] = MapButtons,
            [nameof(IMessageBox.OkText)] = MapButtons,
            [nameof(IMessageBox.CancelText)] = MapButtons,
            [nameof(IMessageBox.YesText)] = MapButtons,
            [nameof(IMessageBox.NoText)] = MapButtons,

            // —— 如实无落地位的那个（登记为空映射 + 说明，不是"忘了写"） ——
            [nameof(IMessageBox.Icon)] = MapIcon,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素。<see cref="MessageBoxPlatform"/> 此时<b>不建 <c>ContentDialog</c></b> ——
    /// 它按需创建（理由见该类型的 <c>Native</c> 属性注释：创建要跑在 UI 线程上）。
    /// </summary>
    protected override PlatformView<MessageBoxPlatform> CreatePlatformElement()
    {
        var platform = new MessageBoxPlatform();
        return new PlatformView<MessageBoxPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：对话框建好即用，<c>XamlRoot</c> 绑定在 <see cref="ShowCoreAsync"/> 里完成。</summary>
    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：断开时由 <c>PlatformView</c> 的释放动作通知持有物（理由见该类型注释）。
    /// </summary>
    protected override void DisconnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的消息框。用来挡掉重入（见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现消息框并等用户点按钮，返回结果。三条出路的语义写在
    /// <see cref="IMessageBoxPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：<c>ContentDialog</c> 是 XAML 对象、有线程亲和，
    /// 且它要挂到一个具体的 <c>XamlRoot</c> 上，所以
    /// <list type="bullet">
    /// <item><b>调用方已在 UI 线程 / 没接调度器</b>：直接开始，返回那条 <c>Task</c>。</item>
    /// <item><b>调用方不在 UI 线程</b>：走 <c>IMxuiDispatcher.InvokeAsync</c> 把<b>整段</b>操作
    /// 封送过去 —— 用的是收 <c>Func&lt;Task&lt;T&gt;&gt;</c> 的那个重载，
    /// 于是"等用户"这段时间仍然<b>不占用</b> UI 线程（<c>await</c> 会把线程还回去）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 这个位不能靠"用户点不到"来省 —— <c>await</c> 期间线程是活的，
    /// 定时器 / 续体完全可能再调进来（而且 WinUI 对"同时打开两个 <c>ContentDialog</c>"
    /// 会直接抛异常）。返回值是 <c>null</c>（"这次呈现起不来"），不是 <c>None</c> ——
    /// 后者会被当成"用户关掉了"，那是个假话。
    /// </para>
    /// </summary>
    public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<MessageBoxResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        if (dispatcher is null || !dispatcher.IsInvokeRequired)
            return ShowCoreAsync(owner);

        return dispatcher.InvokeAsync<MessageBoxResult?>(() => ShowCoreAsync(owner));
    }

    /// <summary>
    /// 真正弹一次。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<MessageBoxResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null) return null;

        var dialog = platform.Native;
        if (dialog is null) return null;

        // ★★ 本桥的第一风险：取不到 XamlRoot 就**不打开**。
        //    处理方式是"守卫 + 取不到就不打开"，
        //    而不是"先试一下，崩了再说" —— 与 Popup 的锚点守卫同款。
        var root = ResolveXamlRoot(owner);
        if (root is null) return null;

        _isShowing = true;
        try
        {
            // 每次呈现都绑一次：宿主窗口可能在两次呈现之间换过（多窗口应用）。
            dialog.XamlRoot = root;

            // ★ 必须在 ShowAsync **之前**清零：上一次呈现可能按过 Close 按钮，
            //   而那个标志是"本次"的事实。不清的话，第二次呈现按 Esc 会被误报成 Cancel。
            platform.ResetForShow();

            var result = await dialog.ShowAsync();

            return Translate(result, platform.CloseButtonPressed, VirtualView.Buttons);
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。
            // 起不来（宿主已销毁、XAML 树还没就绪、已有另一个对话框开着…）属于"这次没拿到结果"。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 把 WinUI 的三值结果翻译成本契约的五值结果。<b>★ 本桥最容易写错的一处。</b>
    ///
    /// <para>
    /// <b>为什么不能只看返回值</b>：包自带 XML 对 <c>ContentDialogResult.None</c> 的原文是
    /// <c>"No button was tapped."</c> —— 它<b>同时覆盖</b>"按了 Close 按钮"与
    /// "按了 Esc / 点了对话框外部"。而契约把这两件事分得很开：
    /// 前者是 <see cref="MessageBoxResult.Cancel"/>（用户明确拒绝），
    /// 后者是 <see cref="MessageBoxResult.None"/>（用户没有做出选择）。
    /// </para>
    ///
    /// <para>
    /// <b>区分手段</b>：<paramref name="closeButtonPressed"/> 来自
    /// <c>ContentDialog.CloseButtonClick</c> 事件（见 <see cref="MessageBoxPlatform"/>）。
    /// 于是规则是<b>确定的、可测的</b>一条，不是"看情况"。
    /// </para>
    ///
    /// <para>
    /// <b>主按钮的语义按 <paramref name="buttons"/> 反推</b>：
    /// 同一个 <c>Primary</c> 槽在 <c>Ok</c>/<c>OkCancel</c> 下是「确定」，
    /// 在 <c>YesNo</c>/<c>YesNoCancel</c> 下是「是」——
    /// <b>不能靠文案匹配</b>（文案是本地化的），只能靠我们自己设的那一组按钮。
    /// </para>
    /// </summary>
    private static MessageBoxResult Translate(
        ContentDialogResult result, bool closeButtonPressed, MessageBoxButtons buttons)
    {
        switch (result)
        {
            case ContentDialogResult.Primary:
                // 「确定」组 → Ok；「是」组 → Yes。
                return buttons is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel
                    ? MessageBoxResult.Ok
                    : MessageBoxResult.Yes;

            case ContentDialogResult.Secondary:
                // 次按钮只在 YesNo / YesNoCancel 下存在，语义恒为「否」。
                return MessageBoxResult.No;

            default:
                // ContentDialogResult.None = "No button was tapped."
                // ⇒ 必须靠事件把"按了取消按钮"与"Esc / 点外部"分开。
                return closeButtonPressed ? MessageBoxResult.Cancel : MessageBoxResult.None;
        }
    }

    // ======================= 宿主（XamlRoot）解析 =======================

    /// <summary>
    /// 从 owner 解析出这次呈现要挂到哪个 <c>XamlRoot</c>。
    ///
    /// <para>
    /// <b>★ 本平台是八桥里唯一"宿主是硬要求"的</b>：契约允许的
    /// "给不出宿主就退回无宿主的模态呈现"这条路，在 WinUI 上<b>客观不存在</b> ——
    /// <c>ContentDialog</c> 没有 <c>XamlRoot</c> 就起不来。
    /// 所以拿不到就返回 <c>null</c>，由调用方按"这次呈现起不来"收场。
    /// </para>
    ///
    /// <para>
    /// <b>三步</b>（与 <c>FileDialogHandler.ResolveHostWindow</c> 同一份思路）：
    /// </para>
    /// <list type="number">
    /// <item><b>owner 本身是 <c>UIElement</c></b> → 直接读它的 <c>XamlRoot</c>。</item>
    /// <item><b>owner 是窗口</b> → 读 <c>Window.Content</c> 的 <c>XamlRoot</c>。
    /// （<c>Microsoft.UI.Xaml.Window</c> <b>不是</b> <c>UIElement</c>，所以这两步顺序不能反。）</item>
    /// <item><b>退到活动窗口</b>。⚠️ 这一步<b>只为满足"平台强制要一个 <c>XamlRoot</c>"这条硬要求</b>，
    /// 不是用它去决定"这次模态归属哪个窗口"（契约明确反对拿"只当参考"的活动窗口判归属）。
    /// 前两步都落空时，退到它比"根本起不来"有用；而调用方本来就能通过传对 owner 来避免它。</item>
    /// </list>
    /// </summary>
    private static XamlRoot? ResolveXamlRoot(IVirtualView? owner)
    {
        var ownView = owner?.Handler?.PlatformView?.View;

        // 1) owner 本身就是树里的元素（窗口内容、控件、容器都走这条）。
        if (ownView is UIElement element && SafeXamlRoot(element) is { } direct) return direct;

        // 2) owner 是窗口 → 用它的 Content。顺序必须在 UIElement 之后：
        //    Window 不是 UIElement，反过来写会让"owner 是窗口"这一档永远落空。
        if (ownView is Window window && SafeXamlRoot(window.Content) is { } fromContent) return fromContent;

        // 3) 退到活动窗口（理由见上面的 ⚠️）。
        if (MxuiApplication.SharedApplication?.Windows?.Active?.Handler?.PlatformView?.View is Window active)
            return SafeXamlRoot(active.Content);

        return null;
    }

    /// <summary>
    /// 取 <c>XamlRoot</c>，取不到就是 <c>null</c>。
    /// 还没上屏的元素它的 <c>XamlRoot</c> 本来就是 <c>null</c>，属正常情况而非故障
    /// （与 <c>PopupHandler</c> / <c>FileDialogHandler</c> 同一条判据）。
    /// </summary>
    private static XamlRoot? SafeXamlRoot(UIElement? element)
    {
        try
        {
            return element?.XamlRoot;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// 标题。<c>ContentDialog.Title</c> 的类型是 <c>object</c>（可以放 <c>UIElement</c>），
    /// 我们只放 <c>string</c>（排除了自定义内容）。<b>已过编译级检查。</b>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box)
    {
        var dialog = handler.PlatformView?.View?.Native;
        if (dialog is null) return;

        dialog.Title = box.Title;
    }

    /// <summary>
    /// 正文：把 <c>Message</c> 与 <c>Detail</c> 合成一个 <c>Content</c>。
    ///
    /// <para>
    /// <b>为什么 Detail 是"追加"而不是"映射到某个属性"</b>：<c>ContentDialog</c>
    /// <b>没有次级文本槽位</b>（<c>[实测]</c>）。按契约，
    /// 没有槽位的平台把 <c>Detail</c> 追加到 <c>Message</c> 之后 ——
    /// 这是"降级但仍可见"，不是"空操作"，所以 <c>Detail</c> 才留在了契约里。
    /// </para>
    ///
    /// <para>
    /// <b>为什么两个键指向本函数</b>：两者写的是同一个 <c>Content</c>。
    /// 若各写一半，先设 <c>Message</c> 再设 <c>Detail</c> 与反过来会得到不同结果 ——
    /// 一个只在特定赋值顺序下复现的 bug。指向同一个函数就与顺序无关。
    /// </para>
    /// </summary>
    private static void MapText(IMessageBoxHandler handler, IMessageBox box)
    {
        var dialog = handler.PlatformView?.View?.Native;
        if (dialog is null) return;

        var text = MicroSugar.Mxui.MessageBoxText.Compose(box.Message, box.Detail);
        dialog.Content = text.Length == 0 ? null : text;
    }

    /// <summary>
    /// 按钮集合 + 四个文案属性 → 三个按钮槽的文案 + 默认按钮。
    ///
    /// <para>
    /// <b>★ 为什么六个键指向本函数</b>（<c>Buttons</c> / <c>DefaultResult</c> /
    /// <c>OkText</c> / <c>CancelText</c> / <c>YesText</c> / <c>NoText</c>）：
    /// 它们写的是<b>同一批原生属性</b>。尤其是默认按钮（<c>DefaultButton</c>）的合法取值
    /// <b>依赖当前是哪一组按钮</b> —— <c>Buttons = Ok</c> 时「否」不存在，
    /// 把默认按钮设成 Secondary 没有意义。所以按钮集合一变，默认按钮必须跟着重算；
    /// 拆成两个函数就会出现"只在特定赋值顺序下复现"的顺序依赖 bug。
    /// </para>
    ///
    /// <para>
    /// <b>槽位怎么定</b>（由 <c>Buttons</c> 决定用哪几个文案属性，<b>与文案内容无关</b>）：
    /// </para>
    /// <list type="table">
    /// <item><term><c>Ok</c></term>
    /// <description>Primary = <c>OkText</c>，另两槽空</description></item>
    /// <item><term><c>OkCancel</c></term>
    /// <description>Primary = <c>OkText</c>，Close = <c>CancelText</c></description></item>
    /// <item><term><c>YesNo</c></term>
    /// <description>Primary = <c>YesText</c>，Secondary = <c>NoText</c></description></item>
    /// <item><term><c>YesNoCancel</c></term>
    /// <description>Primary = <c>YesText</c>，Secondary = <c>NoText</c>，Close = <c>CancelText</c></description></item>
    /// </list>
    ///
    /// <para>
    /// <b>未被本组用到的文案属性如实忽略</b>：例如 <c>Buttons = Ok</c> 时
    /// <c>CancelText</c> / <c>YesText</c> / <c>NoText</c> 一个都不读。
    /// 这是契约里写明的（见 <see cref="IMessageBox.OkText"/>），不是本桥的选择。
    /// </para>
    ///
    /// <para>
    /// <b>★ 隐藏按钮的官方手段是"把文案设成 null 或空串"</b> ——
    /// 包自带 XML 对 <c>CloseButtonText</c> 的原文是
    /// <c>"To hide this button, set the text to null or an empty string."</c>（<c>[实测]</c>）。
    /// 所以这里对用不到的两个槽<b>显式写空串</b>，而不是"不管它" ——
    /// <c>ContentDialog</c> 会被复用，上一次呈现的文案会留在上面。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>正因为空串在这边等于"隐藏"，调用方给的空串必须先被 <see cref="Pick"/> 归一</b> ——
    /// 否则"本桥有意留空的那个槽"与"调用方写了空串的槽"会得到同一个结果，
    /// 而后者会让对话框少掉一个 <c>Buttons</c> 声明过的按钮。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        var dialog = handler.PlatformView?.View?.Native;
        if (dialog is null) return;

        // ★ 文案一律先经 Pick 归一：null 与**空串**都走兜底（理由见 Pick）。
        var ok = Pick(box.OkText, FallbackOk);
        var cancel = Pick(box.CancelText, FallbackCancel);
        var yes = Pick(box.YesText, FallbackYes);
        var no = Pick(box.NoText, FallbackNo);

        string primary, secondary, close;

        switch (box.Buttons)
        {
            case MessageBoxButtons.OkCancel:
                primary = ok; secondary = string.Empty; close = cancel;
                break;

            case MessageBoxButtons.YesNo:
                primary = yes; secondary = no; close = string.Empty;
                break;

            case MessageBoxButtons.YesNoCancel:
                // ★ WinUI 恰好有三个按钮槽，正好装得下三键组合（不是宽裕，是刚好）。
                primary = yes; secondary = no; close = cancel;
                break;

            default:
                // MessageBoxButtons.Ok（以及枚举将来若加了值 —— "没覆盖到"不该变成崩溃，
                // 按"最保守的一组"降级）。
                primary = ok; secondary = string.Empty; close = string.Empty;
                break;
        }

        dialog.PrimaryButtonText = primary;
        dialog.SecondaryButtonText = secondary;
        dialog.CloseButtonText = close;

        dialog.DefaultButton = ResolveDefaultButton(box);
    }

    /// <summary>
    /// 取文案：调用方给了就用，<b>没给（<c>null</c>）或给了空串</b>就用兜底。
    ///
    /// <para>
    /// <b>★ 空串为什么必须归一、不能透传</b>：包自带 XML 对 <c>CloseButtonText</c> 的原文是
    /// <c>"To hide this button, set the text to null or an empty string."</c> ——
    /// 空串在 <c>ContentDialog</c> 上就是<b>隐藏按钮</b>。若透传，调用方写
    /// <c>OkText = ""</c> 会得到一个<b>没有按钮</b>的对话框，
    /// 与 <see cref="IMessageBox.Buttons"/> 声明的组合直接矛盾。
    /// 而"隐藏某个按钮"在本契约里<b>不是可表达的语义</b>（组合由 <c>Buttons</c> 唯一决定），
    /// 所以空串只可能是"没想清楚"，按"没给"处理是唯一安全的选择。
    /// </para>
    ///
    /// <para>
    /// 这条约定写在契约层（<see cref="IMessageBox"/> 的类注释），
    /// <b>八个桥都要照做</b> —— 不是 WinUI 一家的补救。
    /// </para>
    /// </summary>
    private static string Pick(string? text, string fallback)
        => string.IsNullOrEmpty(text) ? fallback : text;

    /// <summary>
    /// <c>DefaultResult</c> → <c>ContentDialogButton</c>。
    ///
    /// <para>
    /// <b>只接受与当前 <see cref="IMessageBox.Buttons"/> 相符的取值</b>
    /// （契约 <see cref="IMessageBox.DefaultResult"/> 上写着这条要求）：
    /// 不相符时<b>静默退回平台默认</b>（<c>ContentDialogButton.None</c>），
    /// 而不是抛 —— 契约接口"绝不抛"的硬约束在这里同样成立。
    /// </para>
    ///
    /// <para>
    /// 包自带 XML 对 <c>DefaultButton</c> 的原文是
    /// <c>"A value of the enumeration. The default is None."</c>（<c>[实测]</c>），
    /// 所以 <see cref="MessageBoxResult.None"/> → <c>ContentDialogButton.None</c>
    /// 正好就是"不干预、用平台默认"。
    /// </para>
    /// </summary>
    private static ContentDialogButton ResolveDefaultButton(IMessageBox box)
    {
        var buttons = box.Buttons;

        // 主按钮槽（确定 / 是）—— 四组都有。
        var primaryResult = buttons is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel
            ? MessageBoxResult.Ok
            : MessageBoxResult.Yes;

        if (box.DefaultResult == primaryResult) return ContentDialogButton.Primary;

        // 次按钮槽（否）—— 只有 YesNo / YesNoCancel 有。
        if (buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel
            && box.DefaultResult == MessageBoxResult.No)
        {
            return ContentDialogButton.Secondary;
        }

        // 关闭按钮槽（取消）—— 只有 OkCancel / YesNoCancel 有。
        if (buttons is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel
            && box.DefaultResult == MessageBoxResult.Cancel)
        {
            return ContentDialogButton.Close;
        }

        // 包括 DefaultResult == None（= 不干预），以及"与按钮集合不符"的各种组合。
        return ContentDialogButton.None;
    }

    /// <summary>
    /// <b>空映射 —— <c>ContentDialog</c> 没有图标属性</b>（<c>[实测]</c>）。
    ///
    /// <para>
    /// <b>刻意不兜底</b>（不往 <c>Content</c> 里塞一个 <c>FontIcon</c>）：
    /// 那会让同一份代码在 WinUI 上多出一个其余平台没有的图标，
    /// 破坏"外观统一不重要、但语义要一致"这条原则。
    /// 明确反对这种"补一个"的做法。
    /// </para>
    ///
    /// <para>
    /// 登记成空映射而不是不登记：<b>这是有意的"如实无落地位"</b>，
    /// 与"忘了写"在代码上长得一样，所以必须有这条注释把它区分开。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box) { }
}
