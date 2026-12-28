using MicroSugar.Mxui.GTK.Native.Gtk;

// GTK3 侧的原生类型一律走别名（与 FileDialogHandler 同一姿态）。
//
// 本文件所在命名空间 MicroSugar.Mxui.GTK 位于 MicroSugar.Mxui **之内**，
// 外层命名空间的类型会优先匹配到裸名 —— 而 Core 里就有 MessageBoxButtons /
// MessageBoxIcon / MessageBoxResult 三个枚举。GTK3 侧今天没有同名类型，
// 但写别名能让"将来有人给本工程加上 Controls 引用"时不会得到一片 CS0104 ——
// 与 WinForms 桥对 System.Windows.Forms.* 的处理同一个理由。
using GtkMessageDialog = MicroSugar.Mxui.GTK.Native.Gtk.MessageDialog;
using GtkMessageType = MicroSugar.Mxui.GTK.Native.Gtk.MessageType;
using GtkWindow = MicroSugar.Mxui.GTK.Native.Gtk.Window;
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="IMessageBox"/> 的 GTK3 实现：落到 <c>Gtk.MessageDialog</c> 上。
///
/// <para>
/// 主桥经 Mxui.GTK.Native 调用 GTK3 的消息框，由 <c>ViewHandlerProvider</c> 直接登记。
/// </para>
///
/// <para>
/// <b>平台元素是 <see cref="MessageBoxPlatform"/></b>（持有物）而不是
/// <c>PlatformView&lt;Gtk.MessageDialog&gt;</c> —— 理由见该类型的注释
/// （构造期要宿主、<c>AddButton</c> 只追加不清空、<c>Run()</c> 之后必须销毁）。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Title</c>（→ 继承来的 <c>Gtk.Window.Title</c>）/
/// <c>Message</c>（→ <c>Text</c>）/ <c>Detail</c>（→ <c>SecondaryText</c>，<b>原生真有次级槽位</b>）/
/// <c>Icon</c>（→ <c>MessageType</c>）/
/// <c>Buttons</c> 与 <c>DefaultResult</c> 与四个文案属性
/// （<b>六个键指向同一个函数</b>，它们写的是同一件事：那一组按钮）</description></item>
/// </list>
///
/// <para>
/// <b>★ 本桥最容易写错的地方是"哪个按钮挂哪个 response id"</b>：挂错了不会报错，
/// 只会<b>在用户点「是」的时候回报「否」</b>。所以那段逻辑单独放在
/// <see cref="MessageBoxButtonPlan"/> 里，只碰 BCL 类型，可以被单元测试逐格断言。
/// </para>
///
/// <para>
/// <b>★★ 本桥最危险的一处是构造函数的 <c>format</c> 参数 —— 它是个 printf 格式串。</b>
/// 原 GtkSharp 的 <c>Gtk.MessageDialog</c> 六参构造是
/// <c>(Gtk.Window, DialogFlags, MessageType, ButtonsType, string format, params object[] args)</c>，
/// 而 GTK 源码里那个 <c>message_format</c> 会直接进 <c>g_strdup_vprintf(message_format, args)</c>
/// （<c>[文档]</c> <c>gtk/gtkmessagedialog.c</c> 的 <c>gtk_message_dialog_new</c>）。
/// ⇒ <b>把应用给的正文塞进那个参数是一个真实的崩溃风险</b>：
/// 正文里出现 <c>%s</c> / <c>%d</c> 就会去读一个不存在的可变参数（悬垂指针），
/// 而不是显示那几个字符。
/// 本桥的做法是：经 GObject 非变参接口创建，正文一律走 <c>Text</c> <b>属性</b> ——
/// 属性那条路是 <c>gtk_label_set_text</c>，<b>不做任何格式化</b>（同一份源码实测）。
/// 这一条与 <c>Gtk.Dialog</c> 的 <c>AddButton(text, response)</c> 不同：那里收的是<b>字面文案</b>，没有格式化。
/// </para>
///
/// <para>
/// <b>★★ 本桥能把"按了 Esc"与"点了取消"分开，方向与 WinForms 相反</b>：
/// GTK3 把 Esc 绑在 <c>GtkDialog</c> 的 <c>close</c> 动作信号上
/// （<c>gtk_binding_entry_add_signal(binding_set, GDK_KEY_Escape, 0, "close", 0)</c>），
/// 它调的是 <c>gtk_window_close()</c>，<b>不会去激活那个「取消」按钮</b>
/// （<c>[文档]</c> <c>gtk/gtkdialog.c</c>）。
/// ⇒ Esc / 窗口关闭按钮报 <see cref="MessageBoxResult.None"/>，点「取消」报
/// <see cref="MessageBoxResult.Cancel"/>，契约的三分在本平台<b>完整成立</b>。
/// 对照 WinForms 桥：那边 Win32 把两者合并成 <c>IDCANCEL</c> 且没有第二个信号，
/// <c>None</c> 基本不可达。
/// </para>
///
/// <para>
/// </para>
/// </summary>
public sealed class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<MessageBoxPlatform>>, IMessageBoxHandler, IMessageBoxPresenter
{
    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    /// <summary>
    /// 配置 → 持有物。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与文件对话框、托盘等非布局对象同一处理）。
    ///
    /// <para>
    /// ⚠️ <b>六个键故意指向同一个函数</b>，因为它们在原生侧是<b>同一件事</b>：
    /// <c>Buttons</c> 决定"有哪几个按钮"，四个文案属性决定"每个按钮上写什么"，
    /// <c>DefaultResult</c> 决定"按回车算点了哪个"—— 三者合起来才是
    /// "往动作区里加哪几个按钮"这一个动作。
    /// 这样<b>先后顺序不影响结果</b> —— 映射只在属性<b>变化</b>时跑，
    /// 若六个键各写一部分，先设哪个就会决定最终状态
    /// （一个只在特定赋值顺序下复现的 bug，WinUI 桥记过同一处）。
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IMessageBox.Title)] = MapTitle,
            [nameof(IMessageBox.Message)] = MapMessage,
            // GTK3 的 MessageDialog **真有**次级文本槽位（SecondaryText），所以这里是
            // "映射到某个属性"，不是 WinForms / WinUI 那种"追加到正文之后"。
            // 全八平台里原生有次级槽位的只有三家（GTK3 / GTK4 / macOS）。
            [nameof(IMessageBox.Detail)] = MapDetail,
            [nameof(IMessageBox.Icon)] = MapIcon,

            // 六个键 → 同一个函数（理由见本字段的注释）。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.DefaultResult)] = MapButtons,
            [nameof(IMessageBox.OkText)] = MapButtons,
            [nameof(IMessageBox.CancelText)] = MapButtons,
            [nameof(IMessageBox.YesText)] = MapButtons,
            [nameof(IMessageBox.NoText)] = MapButtons,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// 空映射照旧链在全局上游之上，理由与 <see cref="MessageBoxMapper"/> 一致。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素。<see cref="MessageBoxPlatform"/> 是持有物，建好即用 ——
    /// <b>此时不建原生对话框</b>，因为它的构造函数要宿主，而宿主在呈现时才知道。
    /// </summary>
    protected override PlatformView<MessageBoxPlatform> CreatePlatformElement()
    {
        var platform = new MessageBoxPlatform();
        return new PlatformView<MessageBoxPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：持有物不订阅任何事件，原生对话框在 <see cref="Show"/> 里现建。</summary>
    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：释放动作已经交给 <c>PlatformView</c>（见 <see cref="CreatePlatformElement"/>）。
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
    /// <b>线程</b>：<c>Run()</c> 必须在主循环线程（= 创建 <c>Gtk.Application</c> 的那个线程）上调用，
    /// 所以
    /// <list type="bullet">
    /// <item><b>调用方已在 UI 线程 / 没接调度器</b>：直接呈现，返回一条<b>已完成</b>的 <c>Task</c>。
    /// 这是 GTK3 模态对话框的固有形态 —— <c>Run()</c> <b>阻塞当前线程但跑内层主循环</b>，
    /// 所以它并没有"卡死 UI"，只是"UI 线程此刻停留在这一帧上"。
    /// 按框架的异步划线规则，这里<b>刻意不套 <c>TaskCompletionSource</c></b>：
    /// 结果在 <c>Run()</c> 返回时就已拿到，套一层等于把一个"早就拿到"的结果
    /// 包装成一次假等待（见 <c>IFileDialogPresenter</c> 的实现要求第 3 条）。</item>
    /// <item><b>调用方不在 UI 线程</b>：走 <c>IMxuiDispatcher.InvokeAsync</c> 封送 ——
    /// 那条路是真的异步（投递后立即返回未完成的任务），
    /// 于是"后台线程调 <see cref="ShowAsync"/> 不会把后台线程也钉死"这条成立。
    /// 这一条在本平台比在 WinForms 上<b>更要紧</b>：GTK 不是线程安全的，
    /// 从别的线程碰 <c>Run()</c> 不是"行为未定义"，是<b>会坏</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 原因是平台层面的 —— <c>Run()</c> 跑内层主循环，所以定时器 / 其它窗口的事件 /
    /// 异步续体完全可能在对话框开着的时候再调进来，而"对同一个实例嵌套呈现"
    /// 会得到两个各跑各的内层主循环，谁先返回都不对。
    /// 返回值是 <c>null</c>（"这次呈现起不来"），不是 <see cref="MessageBoxResult.None"/> ——
    /// 后者会被当成"用户关掉了"，那是个假话。
    /// </para>
    /// </summary>
    public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<MessageBoxResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        // 已在 UI 线程（或应用没接调度器 —— 那种情况下"在哪个线程调"由调用方负责，
        // 契约本来就写着"必须在 UI 线程上调用"）：直接呈现，结果已经拿到。
        if (dispatcher is null || !dispatcher.IsInvokeRequired)
            return Task.FromResult(Show(owner));

        // 跨线程：封送到 UI 线程，调用方拿到一条未完成的任务 —— 不阻塞它。
        return dispatcher.InvokeAsync(() => Show(owner));
    }

    /// <summary>
    /// 真正弹一次。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private MessageBoxResult? Show(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null) return null;

        _isShowing = true;
        try
        {
            // 宿主给不出来时传 null —— Gtk.MessageDialog 的 parent 形参收 null
            // （= 无宿主的模态呈现），owner 在契约里是"归属提示"而非必需输入。
            var host = ResolveHost(owner);

            // Populate under the same lease as Run so a failed setup also destroys the toplevel.
            using var dialog = new GtkMessageDialog(host?.Handle ?? IntPtr.Zero, platform.MessageType);
            ConfigureDialog(dialog, platform);
            return MessageBoxButtonPlan.Translate(dialog.Run());
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。对话框起不来
            // （没有可用显示、GTK 初始化失败、宿主已销毁…）属于"这次呈现没拿到结果"，
            // 不是"平台不支持" —— 两者都落在 null 上，调用方用 IsSupported 区分大类。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 现建一个原生对话框，把持有物里的配置整套写进去。
    ///
    /// <para>
    /// <b>顺序是有讲究的</b>：按钮必须在设默认按钮<b>之前</b>加进去 ——
    /// <c>gtk_dialog_set_default_response</c> 的做法是"在动作区里找 response id 相符的按钮
    /// 并 <c>grab_default</c>"（<c>[文档]</c> <c>gtk/gtkdialog.c</c>），
    /// 按钮还没加时它谁也找不到，于是默认按钮会静默失效（不报错、只是回车没反应）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>创建窗口时不用变参，正文走属性</b> —— 理由见类注释里那段
    /// printf 说明。<b>不要</b>图省事把 <see cref="MessageBoxPlatform.Message"/> 传进去。
    /// </para>
    ///
    /// <para>
    /// <c>ButtonsType.None</c> 是必须的：那个枚举<b>没有 <c>YesNoCancel</c></b>
    /// （只有 <c>None</c>/<c>Ok</c>/<c>OkCancel</c>/<c>Cancel</c>/<c>Close</c>/<c>YesNo</c> 六个），
    /// 所以四组按钮一律由 <c>AddButton</c> 自己组。
    /// </para>
    /// </summary>
    private static void ConfigureDialog(GtkMessageDialog dialog, MessageBoxPlatform platform)
    {
        dialog.Title = platform.Title;

        // ⚠️ 正文**绝不能**写 null：gtk_label_set_text 收到 NULL 会走 g_return_if_fail ——
        // 既不生效、还往 stderr 刷一行 Gtk-CRITICAL（映射侧已归一成空串）。
        dialog.Text = platform.Message;

        // ⚠️ 次级文本**必须**原样传 null（与上面相反，理由见 MessageBoxPlatform.Detail）：
        // null 让 GTK 隐藏次级标签，空串会把它显示成一个空标签、并把正文放大成标题字号。
        dialog.SecondaryText = platform.Detail;

        var plan = platform.Plan;
        for (var i = 0; i < plan.Labels.Length; i++)
            dialog.AddButton(plan.Labels[i], plan.ResponseIds[i]);

        // 必须在按钮加完之后（见方法注释）。ResponseNone（-1）在这里是"不指定默认按钮"，
        // 也就是契约的 DefaultResult = None（不干预）—— 本平台能如实表达它，
        // 不需要像 WinForms 那样退化成"第一个按钮"。
        dialog.DefaultResponse = plan.DefaultResponseId;
    }

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 GTK 意义上的父窗口。
    ///
    /// <para>
    /// <b>与 <c>FileDialogHandler.ResolveHost</c> 逐字同款</b>：调用方传进来的可能是
    /// 窗口里的某个视图，它的原生对象是 <c>Gtk.Widget</c> 而不是 <c>Gtk.Window</c>，
    /// 所以对 Widget 要顺着 <c>Toplevel</c> 走到顶层再看它是不是窗口 ——
    /// 直接把它当 parent 会在 GTK 侧得到一个类型不合法的宿主。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>注意本平台与 GTK4 的 api 差异</b>：GTK4 那处用的是 <c>Widget.GetRoot()</c>，
    /// 而 GTK3 的绑定里<b>没有</b> <c>GetRoot</c> —— 对应物是 <c>Widget.Toplevel</c>
    /// （<c>[实测]</c>：<c>Gtk.Widget</c> 上有 <c>Toplevel</c> / <c>IsToplevel</c> /
    /// <c>GetAncestor(GType)</c>，没有 <c>GetRoot</c>）。
    /// 控件还没接进任何层级时 <c>Toplevel</c> 返回它自己，<c>as GtkWindow</c> 于是得到 <c>null</c>，
    /// 正好落回"无宿主模态"。
    /// </para>
    /// </summary>
    private static GtkWindow? ResolveHost(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is GtkWindow window) return window;
        if (platformView is Widget widget) return GtkPeers.TopLevel(widget);
        return null;
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IMessageBox.Title"/> → 持有物的 <see cref="MessageBoxPlatform.Title"/>，
    /// 呈现时落到<b>继承来的</b> <c>Gtk.Window.Title</c>。
    ///
    /// <para>
    /// <b>★ 这一格是需要特别注意的</b>（"标题"列原本对 GTK4 / GTK3 / macOS
    /// 三行同源存疑）。GTK4 那行实测是 <c>❌ 无此属性</c>，
    /// 但 <b>GTK3 这行是 ✅</b>：<c>Gtk.MessageDialog</c> 的继承链里有 <c>Gtk.Window</c>，
    /// 而窗口标题在 GTK 里本来就是窗口级的属性
    /// （<c>[实测]</c> <c>Gtk.Window</c> 属性表：<c>Title [get/set]</c>，setter 直调
    /// <c>gtk_window_set_title</c>）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不要把它塞进 <c>Text</c></b>：<c>Text</c> 是<b>主文本槽位</b>（对话框正文），
    /// 与 <c>Title</c> 是两件不同的事，而且两者会抢同一个原生属性
    /// （结果取决于赋值顺序）。这正是 GTK4 那行当初填错的地方 —— 填在那里的 <c>Message</c>
    /// 就是主文本槽位，不是标题。
    /// </para>
    ///
    /// <para>
    /// <c>null</c> 如实传下去（= 不设标题，平台默认行为）。本桥每次呈现都新建对象，
    /// 所以不存在"把上一次的标题留在上面"那种复用陷阱。
    /// </para>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Title = box.Title;
    }

    /// <summary>
    /// <see cref="IMessageBox.Message"/> → 持有物的 <see cref="MessageBoxPlatform.Message"/>，
    /// 呈现时落到 <c>Gtk.MessageDialog.Text</c>（主文本）。
    ///
    /// <para>
    /// ⚠️ <b><c>null</c> 归一成空串，而不是原样留着</b> —— 这一处<b>不是</b>风格选择，
    /// 是平台约束：<c>Text</c> 的 setter 最终调 <c>gtk_label_set_text</c>，
    /// 而它收到 <c>NULL</c> 会走 <c>g_return_if_fail</c>（<b>既不生效、还往 stderr 刷一行
    /// <c>Gtk-CRITICAL</c></b>）。本桥的验收口径是"stderr 必须为空"，所以这一格必须归一。
    /// （<c>[文档]</c> <c>gtkmessagedialog.c</c> 的 <c>PROP_TEXT</c> 分支：直接
    /// <c>g_value_get_string</c> 之后交给 <c>gtk_label_set_text</c> / <c>set_markup</c>，
    /// 中间没有任何空值保护。那个属性的默认值本身就是空串。）
    /// </para>
    ///
    /// <para>
    /// <b>为什么这里和 <see cref="MapDetail"/> 的处理不一样</b>：<c>secondary-text</c>
    /// 的 <c>NULL</c> 是一个<b>有意义</b>的值（隐藏次级标签），而 <c>text</c> 的 <c>NULL</c>
    /// 是<b>非法</b>值。两个属性名字长得像，脾气相反。
    /// </para>
    /// </summary>
    private static void MapMessage(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Message = box.Message ?? string.Empty;
    }

    /// <summary>
    /// <see cref="IMessageBox.Detail"/> → 持有物的 <see cref="MessageBoxPlatform.Detail"/>，
    /// 呈现时落到 <c>Gtk.MessageDialog.SecondaryText</c>。
    ///
    /// <para>
    /// <b>本平台是"原生真有次级槽位"的 3/8 之一</b>（另两家是 GTK4 的 <c>Detail</c>
    /// 与 macOS 的 <c>InformativeText</c>）：GTK 会把它画成小一号的补充文字，
    /// <b>不是</b>追加到正文后面。所以这里<b>不能</b>借用 WinForms / WinUI 那种
    /// <c>Compose(Message, Detail)</c> 的合成写法 —— 那会让正文里出现重复的 Detail。
    /// </para>
    ///
    /// <para>
    /// <b>★ <c>null</c> 与空串在这里都归一成 <c>null</c>，而且这是有意的</b>：
    /// <c>secondary-text</c> 的 setter 见到 <c>NULL</c> 会把次级标签<b>隐藏</b>，
    /// 见到空串会把它<b>显示成一个空标签</b>，并且顺带把正文放大成标题字号
    /// （<c>[文档]</c> <c>setup_primary_label_font</c>：有次级文本时主标签额外加
    /// <c>PANGO_SCALE_LARGE</c>）。⇒ 写空串不是"无害的等价写法"，它<b>会改变正文的观感</b>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 这一步能安全地把 <c>null</c> 交给 Gtk# 的属性 setter，是<b>实测过的</b>：
    /// <c>GLib.Value(string)</c> 的构造函数走
    /// <c>Marshaller.StringToPtrGStrdup</c>，而那个函数对 <c>null</c> 显式返回
    /// <c>IntPtr.Zero</c>（<c>[实测]</c> IL：<c>ldarg.0</c> / <c>brtrue.s</c> /
    /// <c>ldsfld IntPtr::Zero</c> / <c>ret</c>），于是 GValue 里就是标准的 <c>NULL</c> 字符串。
    /// </para>
    /// </summary>
    private static void MapDetail(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Detail = string.IsNullOrEmpty(box.Detail) ? null : box.Detail;
    }

    /// <summary>
    /// 按钮组合 + 四个文案 + 默认按钮 → 持有物的 <see cref="MessageBoxPlatform.Plan"/>。
    ///
    /// <para>
    /// <b>★ 为什么六个键指向本函数</b>：这三件事（哪几个按钮 / 每个按钮挂哪个 response id /
    /// 哪个是默认）是<b>一起算出来</b>的 —— 默认按钮的合法取值依赖当前是哪一组按钮，
    /// 而 response id 与文案数组必须逐位平行。
    /// 若拆开各写一部分，结果就取决于"哪个属性先被赋值"——一个只在特定赋值顺序下复现的 bug。
    /// 本函数每次都从虚拟视图<b>整套重算</b>，所以顺序无关。
    /// </para>
    ///
    /// <para>
    /// <b>怎么算、为什么这么算</b>全部在 <see cref="MessageBoxButtonPlan"/> 里
    /// （那段是纯函数、可脱机单元测试），本函数只负责把结果存下来。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这里也顺便处理了"空串"</b>：<see cref="MessageBoxButtonPlan.Create"/> 会把
    /// <c>null</c> 与空串都归一成兜底文案，
    /// 所以 <c>Labels</c> 里<b>不可能出现空串</b> —— 不会画出没有字的按钮。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Plan = MessageBoxButtonPlan.Create(box);
    }

    /// <summary>
    /// <see cref="IMessageBox.Icon"/> → 持有物的 <see cref="MessageBoxPlatform.MessageType"/>，
    /// 呈现时同时进构造函数与 <c>MessageType</c> 属性。
    ///
    /// <para>
    /// <b>本平台四档全有落地位</b>，逐值写出：
    /// <c>Information → Info</c>、<c>Warning → Warning</c>、<c>Error → Error</c>、
    /// <c>Question → Question</c>，而 <c>None → Other</c>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>契约枚举 → 原生枚举必须逐值写出，不能靠 <c>(int)</c> 强转</b>：
    /// 两边虽然<b>今天</b>数字碰巧一致，但它们是<b>两个独立演化的枚举</b> ——
    /// 强转等于把"对应关系"押在"数字恰好相同"上，将来任何一边插入一个值都会静默错位。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>"<c>None</c> 落到 <c>Other</c>"这一步留了一处待真机确认的疑问</b>：
    /// GTK3 的 <c>GtkMessageType</c> 官方文档对 <c>GTK_MESSAGE_OTHER</c> 只写
    /// "None of the above."，<b>没有</b>明说"不显示图标"；而 GTK <b>3.24</b> 把
    /// <c>GtkMessageDialog</c> 改成了模板 + CSS，图标不再由 <c>setup_type</c> 决定
    /// （<c>[文档]</c>：<c>setup_type</c> 现在只设 ATK role 并发 notify，完全不碰 image）。
    /// ⇒ "本平台 <c>Icon = None</c> 时确实没有图标"这句话本轮<b>未能从源码确证</b>，
    /// 列为人工验收项。<c>Other</c> 是唯一候选 —— 另外四档都被占用了。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.MessageType = box.Icon switch
        {
            MessageBoxIcon.Information => GtkMessageType.Info,
            MessageBoxIcon.Warning => GtkMessageType.Warning,
            MessageBoxIcon.Error => GtkMessageType.Error,
            MessageBoxIcon.Question => GtkMessageType.Question,

            // MessageBoxIcon.None（以及枚举将来若加了值 —— "没覆盖到"不该变成崩溃，
            // 按"没有图标"降级，这正是本档的语义）。
            _ => GtkMessageType.Other,
        };
    }
}
