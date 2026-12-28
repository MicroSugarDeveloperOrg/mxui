using Android.App;
using Android.Content;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析。类声明处的 `ViewHandler<...>` 能写短名，
// 是因为 namespace 嵌套在那儿生效；文件级 using 不在其中。所以这里与其余各桥一样写全限定名。
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Android.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="IMessageBox"/> 的 Android 实现：落到 <c>AlertDialog.Builder</c> + <c>AlertDialog</c> 上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>Android.App</c> 与
/// <c>Android.Content</c> 随本工程的目标框架（<c>net10.0-android</c>）一起到手，没有额外的包。
/// </para>
///
/// <para>
/// <b>★ 平台元素是一个"持有物"，不是原生 <c>AlertDialog</c></b> —— 理由与
/// WinForms / GTK3 / Wasm / iOS / macOS 五桥同源但机制不同：Android 的
/// <c>AlertDialog.Builder</c> <b>是一次性的</b>（配置只在 <c>Create()</c> 之前有效），
/// 而建出来的 <c>AlertDialog</c> <b>只有 <c>SetButton*</c>，没有 <c>SetMessage</c>/<c>SetTitle</c></b>
/// （<c>[实测]</c>：那两个方法在 <c>Builder</c> 上）。⇒ 每次呈现现建一个 Builder，
/// 配置先存在持有物里。完整说明见 <see cref="MessageBoxPlatform"/>。
/// </para>
///
/// <para>
/// <b>★ 本桥的"按钮"分三个<b>有名字的</b>槽位</b>（Positive / Negative / Neutral），
/// 而不是"一串顺序"（macOS）也不是"索引"（GTK4）——
/// 语义 → 槽位的指派与反查全在 <see cref="MessageBoxButtonAssignment"/> 上，
/// 那里同时钉住了<b>三个原生按钮 id 是负数</b>这件最容易错的事。
/// </para>
///
/// <para>
/// <b>★★ 本桥最容易漏的一条：<c>CancelEvent</c> / <c>DismissEvent</c></b>。用户按<b>返回键</b>或<b>点对话框外部</b>时，
/// 对话框会关掉而<b>没有任何按钮被按下</b> —— 如果只监听按钮，那个
/// <c>TaskCompletionSource</c> 就<b>永远不会被设值</b>，调用方的 <c>await</c>
/// <b>永久挂起</b>（不是抛异常，是静默地再也不返回）。
/// ⇒ 必须同时监听这两个事件，把"没走按钮路径的关闭"报成 <see cref="MessageBoxResult.None"/>
/// （契约里它正是一个明确、正常的答案）。
/// </para>
///
/// <para>
/// ⚠️ <b>去重：按钮点击也会触发 <c>DismissEvent</c></b>（对话框关掉就会触发），
/// 所以两个事件的处理里必须判"按钮是否已经给过答案"——
/// 否则一次点击会被<b>两个答案抢着写</b>，而谁赢取决于触发顺序。
/// 这里的做法是：按钮回调先置一个标志，事件回调只在标志为假时才报 <c>None</c>。
/// （<c>TaskCompletionSource.TrySetResult</c> 本身也是"第一个赢"的，两道保险。）
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（每一档都在下面的映射函数上点名）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Title</c> → <c>SetTitle</c>、<c>Message</c> + <c>Detail</c> →
/// <c>SetMessage</c>（合成一段，见 <see cref="MessageBoxText"/>）、
/// <c>Icon</c> → <c>SetIconAttribute(AlertDialogIcon)</c>（<b>主题图标</b>）、
/// 五个按钮相关的键 → 三个槽位</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>DefaultResult</c> —— Android <b>没有"默认按钮"这个概念</b>
/// （<c>[实测]</c>：<c>Builder</c> 与 <c>AlertDialog</c> 的成员里都没有与之对应的东西）。
/// 用空映射登记，让"本桥考虑过这个键"在代码里可查。</description></item>
/// </list>
///
/// <para>
/// ⚠️ <b>本机（Windows）只能做到"编译级 + 单元测试"验证</b> ——
/// 本机没有 Android 设备/模拟器，所以"按钮真的排成什么样"、"返回键报不报 <c>None</c>"、
/// "主题图标在 Material3 主题下画不画得出来"三者都<b>未经实机验收</b>。
/// </para>
/// </summary>
public sealed class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<MessageBoxPlatform>>, IMessageBoxHandler, IMessageBoxPresenter
{
    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    /// <summary>
    /// 配置 → 持有物。
    ///
    /// <para>
    /// ⚠️ <b>五个按钮相关的键指向同一个函数</b>：<c>Buttons</c> 与四个 <c>*Text</c>
    /// 描述的是<b>同一件事</b>（有哪几个按钮、每个写什么），而本平台它们最终都落在
    /// <b>同一张指派表</b>上。拆开写就会得到"先设哪个属性决定最终结果"的隐蔽缺陷 ——
    /// 一个只在特定赋值顺序下复现的 bug。那个函数每次都从虚拟视图<b>整套重算</b>，
    /// 于是顺序无关。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>而 <c>DefaultResult</c> 不在这五个里</b>：它在 Android 上<b>没有任何落地位</b>
    /// （没有"默认按钮"概念），所以单独登记成空映射 —— 不是漏了，也不是跟着按钮一起算。
    /// 这与 macOS 恰好相反（那边 <c>DefaultResult</c> 靠<b>重排按钮</b>落地，所以必须并进
    /// 那个函数）。<b>同一个键在两个平台上属于不同的档，别照抄姊妹篇。</b>
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IMessageBox.Title)] = MapTitle,
            // 这两个是同一件事（本平台只有一个文本槽位，要合成），必须指向同一个函数。
            [nameof(IMessageBox.Message)] = MapText,
            [nameof(IMessageBox.Detail)] = MapText,
            [nameof(IMessageBox.Icon)] = MapIcon,
            // ★ 这五个是同一件事（有哪几个按钮、每个写什么），必须指向同一个函数。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.OkText)] = MapButtons,
            [nameof(IMessageBox.CancelText)] = MapButtons,
            [nameof(IMessageBox.YesText)] = MapButtons,
            [nameof(IMessageBox.NoText)] = MapButtons,

            // —— 如实无落地位的一处（登记空映射 + 说明，不是"忘了写"）——
            [nameof(IMessageBox.DefaultResult)] = MapDefaultResult,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>重入护栏：同一实例同时只允许一次呈现（见 <see cref="ShowCoreAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 建立平台元素 —— 一个不持有原生对象的持有物（每次呈现现建 <c>Builder</c> 与
    /// <c>AlertDialog</c>，所以本桥<b>不需要重建、也就不需要重放配置键</b>，
    /// 与 WinForms / GTK3 / Wasm / iOS / macOS 五桥同构）。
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
    /// 弹一次，等用户点一个按钮（或没点按钮就关掉）。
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

        // `AlertDialog.Show()` 必须在 UI 线程上调用，所以不在 UI 线程时经
        // `IMxuiDispatcher.InvokeAsync` 把**整段**操作封送过去 ——
        // 用的是收 `Func<Task<T>>` 的那个重载，于是"等用户"这段时间仍然**不占用** UI 线程。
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

        var assignment = platform.Buttons;

        // ⚠️ 映射还没跑过时 Buttons 是 default，三个槽位全空 —— 那意味着"一个按钮都放不出来"。
        // 而 Android 上一个没有按钮的对话框**只能靠返回键关掉**，用户会以为程序卡住了。
        // 所以按"这次呈现起不来"收场，不去赌它。
        // （正常路径下 SetVirtualView 一定跑过全部映射。）
        if (!assignment.HasAny) return null;

        // ★ 宿主解析：Android 的 owner 是**归属提示**，退路是全局的 `AndroidContext.CurrentActivity`
        // （由宿主的 MainActivity.OnCreate 设置）。所以"没给 owner"不等于起不来 ——
        // 只有连全局 Activity 都没有（应用还没起来）时才真的没有 Context 可用。
        // ⚠️ 与 WinUI 那一家的"硬要求"不同：那边没有 XamlRoot 就<b>一定</b>起不来，
        // 这边还有一条全局退路。而 Wasm 是整体忽略 —— 三种语义，别混。
        var activity = AndroidOwnerActivityResolver.Resolve(owner);
        if (activity is null) return null;

        _isShowing = true;
        try
        {
            var completion = new TaskCompletionSource<MessageBoxResult>();

            // ★ 去重的那个标志：按钮已经给过答案之后，"关闭"类事件就不许再报 None。
            // 理由见类型注释那条 ⚠️ —— 一次点击会同时触发按钮回调和 DismissEvent。
            var answered = false;

            // ⚠️⚠️ 这两个局部函数会被 Android 的**事件回调**调用，也就是在
            // `await` 让出线程**之后**、在本方法的 try 块**之外**执行。
            // ⇒ 它们内部若抛出，异常会直接落到 Android 的消息循环上 ——
            // 那是**进程级崩溃**，不是"这次呈现失败"。所以必须自己兜住。
            void ReportFromButton(int which)
            {
                try
                {
                    answered = true;
                    completion.TrySetResult(assignment.ResultAt(which));
                }
                catch (Exception)
                {
                    completion.TrySetResult(MessageBoxResult.None);
                }
            }

            void ReportDismissed()
            {
                try
                {
                    if (answered) return;
                    completion.TrySetResult(MessageBoxResult.None);
                }
                catch (Exception)
                {
                    completion.TrySetResult(MessageBoxResult.None);
                }
            }

            var builder = new AlertDialog.Builder(activity);

            // 没给标题就不调 SetTitle —— 让平台用自己的默认（而不是被我们写成空串）。
            if (!string.IsNullOrEmpty(platform.Title)) builder.SetTitle(platform.Title);

            // 没给正文就不调 SetMessage（一个只有标题的对话框在 Android 上是合法的）。
            if (!string.IsNullOrEmpty(platform.Message)) builder.SetMessage(platform.Message);

            // ★ 图标走**主题**：非 None 就请主题给出它的对话框图标。
            // ⚠️ 用 `NAndroid` 这个全局别名而不是裸写 `Android.` —— 在本 namespace 里
            // 裸写的 `Android` 会先解析到 `MicroSugar.Mxui.Android`（同名嵌套命名空间），
            // 于是 `Android.Resource` 找不到。别名在全局命名空间里解析，没有这个问题。
            // （同一个坑在 FileDialogActivityResults.cs 顶部有更详细的记录。）
            if (platform.Icon != MessageBoxIcon.None)
                builder.SetIconAttribute(NAndroid.Resource.Attribute.AlertDialogIcon);

            // 三个槽位：**只用有内容的那些**。未用到的槽位不调 Set*Button ——
            // 调了会得到一个空按钮（Android 不会因为文案为空而隐藏它）。
            if (assignment.Positive is { } positive)
                builder.SetPositiveButton(positive.Text, (_, e) => ReportFromButton(e.Which));

            if (assignment.Negative is { } negative)
                builder.SetNegativeButton(negative.Text, (_, e) => ReportFromButton(e.Which));

            if (assignment.Neutral is { } neutral)
                builder.SetNeutralButton(neutral.Text, (_, e) => ReportFromButton(e.Which));

            // ★ 让"没走按钮路径的关闭"成为**可能**：可取消 + 点外部也取消。
            // 不设这两项的话，用户按返回键的行为会随主题/版本漂移，而那条路正是 None 的来源。
            // ⚠️ 显式设成 true 而不是"靠默认值"——默认值是实现细节，这里是一个**语义选择**。
            builder.SetCancelable(true);

            var dialog = builder.Create();

            // 绑定的可空标注里 Create() 可能给 null（理论上：主题/上下文已失效）。
            // 拿不到就不弹 —— 与"这次呈现起不来"同一处置，不去赌它。
            if (dialog is null) return null;

            // ⚠️ SetCanceledOnTouchOutside 在 `Dialog` 上，**不在 `Builder` 上**（[实测]）——
            // 所以只能在 Create() 之后、Show() 之前调。
            dialog.SetCanceledOnTouchOutside(true);

            // ★★ 本桥最容易漏的两行。见类型注释：漏了会让 Task 永久挂起。
            dialog.CancelEvent += (_, _) => ReportDismissed();
            dialog.DismissEvent += (_, _) => ReportDismissed();

            dialog.Show();

            return await completion.Task.ConfigureAwait(true);
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。
            // 这里兜住的是"Activity 正在销毁 / WindowManager 拒绝这次呈现"之类的意外
            // （典型：`BadTokenException`，宿主在弹之前就 finish 了）。
            return null;
        }
        finally
        {
            _isShowing = false;

            // ⚠️ 刻意**不** Dispose 那个 AlertDialog：它可能正在被系统拆卸（关闭动画还在跑），
            // 而它是每次呈现现造的短命对象，交给 GC 回收即可
            // —— 与 macOS 对 NSAlert、iOS 对 UIAlertController、FileDialogHandler 对面板同款。
            // ⚠️ 与那三家的**一处差别**：AlertDialog 持有 Activity 引用，所以"交给 GC"意味着
            // Activity 会多活一个 GC 周期。这在单 Activity 的应用里无所谓（那个 Activity
            // 本来就是全应用最长的命），仍需验证。
        }
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IMessageBox.Title"/> → <c>AlertDialog.Builder.SetTitle(string)</c>。
    ///
    /// <para>
    /// <b>本平台有标题落地位</b>（<c>[实测]</c>：<c>Builder</c> 上
    /// <c>SetTitle(string)</c> / <c>SetTitle(int)</c> / <c>SetTitle(ICharSequence)</c>
    /// 三个重载都在，用 <c>string</c> 那个）。
    /// ⇒ 它是 <c>Title</c> 落地位 <b>5/8</b> 里的一员，与 macOS 恰好相反
    /// （那边 <c>NSAlert</c> 根本没有标题槽位）。
    /// </para>
    ///
    /// <para>
    /// <c>null</c> 原样存进持有物（不去归一成空串）：呈现时<b>判空就整个跳过</b>
    /// <c>SetTitle</c>，让平台用自己的默认标题 —— 而写一个空串进去是"明确要求一个空标题"，
    /// 两者不是一回事。
    /// </para>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Title = box.Title;
    }

    /// <summary>
    /// 主文本 + 次级文本 → <c>SetMessage</c> 的<b>那一段</b>。
    ///
    /// <para>
    /// ★ <b>本平台只有一个文本槽位</b>，所以这里要合成 —— 与 WinForms / WinUI / Wasm / iOS
    /// 四桥同族，与 GTK3 / GTK4 / macOS 三家（有原生次级槽位）<b>相反</b>。
    /// 合成规则全在 <see cref="MessageBoxText.Compose"/> 上，本函数只负责搬运。
    /// </para>
    /// </summary>
    private static void MapText(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Message = MicroSugar.Mxui.MessageBoxText.Compose(box.Message, box.Detail);
    }

    /// <summary>
    /// <see cref="IMessageBox.Icon"/> → <c>SetIconAttribute(AlertDialogIcon)</c>
    /// —— <b>主题图标</b>。
    ///
    /// <para>
    /// <b>五档语义在本平台塌成一档</b>：<c>Information</c> / <c>Warning</c> /
    /// <c>Error</c> / <c>Question</c> 得到的是<b>同一个</b>由主题画出来的图标。
    /// 这是如实降级 —— 平台没有语义档位，框架就不去自造一个。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>为什么不是 <c>SetIcon(int)</c> + 自己挑 <c>android.R.drawable.*</c></b>
    /// （本桥最需要写清楚的一处取舍）：
    /// 那是"框架替应用选图标"，而且各 ROM 的观感不一致。原先认为
    /// <b>"可以如实不落，不要硬挑一个"</b> —— 那个结论针对的是
    /// "<c>SetIcon</c> 只收资源 id / Drawable、都不是语义枚举"这件事。
    /// 而 <c>SetIconAttribute</c> 提供了<b>第三条路</b>：它收的是<b>主题属性的 id</b>，
    /// 于是"画成什么样"由<b>应用自己的主题</b>决定 —— 正好实现了
    /// "图标本来该由应用/主题决定"那句话。
    /// ⇒ <c>Icon</c> 的落地位从 <b>4/8 升到 5/8</b>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b><c>None</c> 不调这个方法</b>（而不是"调一个表示没有图标的属性"）：
    /// 不调 = 用平台默认（没有图标），这与"撤掉图标"在观感上一致，
    /// 而且不依赖"主题把 <c>alertDialogIcon</c> 设成了什么"。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        // 原样存下契约值，呈现时才判 None（持有物只做搬运，不做决定）。
        platform.Icon = box.Icon;
    }

    /// <summary>
    /// 按钮组合 + 四个文案 → <b>三个原生槽位的指派表</b>。
    ///
    /// <para>
    /// 五个键共用这一个函数（理由见 <see cref="MessageBoxMapper"/>）。
    /// 算法、"语义 → 槽位"的对应、以及三个负数 id 全在
    /// <see cref="MessageBoxButtonAssignment.Create"/> 上，本函数只负责搬运。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Buttons = MessageBoxButtonAssignment.Create(box);
    }

    /// <summary>
    /// <see cref="IMessageBox.DefaultResult"/> —— <b>如实无落地位</b>，空映射。
    ///
    /// <para>
    /// ⚠️ <b>这是预期，不是漏了。</b> Android <b>没有"默认按钮"这个概念</b>：
    /// <c>AlertDialog.Builder</c> 与 <c>AlertDialog</c> 的公开成员里
    /// <b>没有任何一个与"默认/聚焦哪个按钮"有关</b>（<c>[实测]</c>），
    /// 也没有"第一个按钮就是默认键"这类约定可借（那是 macOS 的约定）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不许"顺手"把它变成重排按钮</b>：重排会让 Positive 槽位不再固定是"肯定"那个，
    /// 而 Android 的槽位<b>是有名字、有固定观感位置的</b>（Positive 在右、Neutral 在最左），
    /// 重排等于把平台的语义约定拆掉。契约对这一格的口径本来就是
    /// "6/8 有落地位，Android 与 Wasm 如实忽略"。
    /// </para>
    /// </summary>
    private static void MapDefaultResult(IMessageBoxHandler handler, IMessageBox box)
    {
        // 故意空着：本平台没有默认按钮（理由见上，已核实，不是遗漏）。
    }
}
