using Gtk;

// GTK4 侧的原生类型一律走别名（与 FileDialogHandler 同一姿态）。
//
// 本文件所在命名空间 MicroSugar.Mxui.GTK4 位于 MicroSugar.Mxui **之内**，
// 外层命名空间的类型会优先匹配到裸名 —— 而 Core 里就有 MessageBoxButtons /
// MessageBoxIcon / MessageBoxResult 三个枚举。GTK4 侧今天没有同名类型，
// 但写别名能让"将来有人给本工程加上 Controls 引用"时不会得到一片 CS0104 ——
// 与 WinForms 桥对 System.Windows.Forms.* 的处理同一个理由。
using GtkAlertDialog = Gtk.AlertDialog;
using GtkWindow = Gtk.Window;
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<Gtk.AlertDialog>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="IMessageBox"/> 的 GTK4 实现：落到 <c>Gtk.AlertDialog</c>（GTK 4.10+）上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>Gtk.AlertDialog</c>
/// 就在主桥自己的 <c>GirCore.Gtk-4.0</c> 里，没有额外的包要拖进来，
/// 所以 <c>ViewHandlerProvider</c> 直接登记它。
/// </para>
///
/// <para>
/// <b>平台元素就是那个原生对象本身</b>（<c>PlatformView&lt;Gtk.AlertDialog&gt;</c>）——
/// 这与 WinForms 桥不同（那边 <c>MessageBox.Show</c> 是静态方法，只能落成"持有物"），
/// 而与同工程的 <c>FileDialogHandler</c> 一致。一个 <c>Gtk.AlertDialog</c>
/// 就是"一次呈现所需的全部参数"，所以配置映射全部直接写进它，
/// <b>不需要重放机制</b>：<see cref="MapButtons"/> 每次都会把三个值
/// （文案数组 / 取消索引 / 默认索引）整套重算重写，不存在"上次留下的半个状态"。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Message</c>（主文本）/ <c>Detail</c>（<b>原生真有次级槽位</b>，
/// 不是追加）/ <c>Buttons</c> 与 <c>DefaultResult</c> 与四个文案属性
/// （<b>六个键指向同一个函数</b>，它们写的是同三件事）</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>Title</c> —— <c>Gtk.AlertDialog</c> <b>没有标题属性</b>
/// （实测属性表只有 <c>buttons</c> / <c>cancel-button</c> / <c>default-button</c> /
/// <c>detail</c> / <c>message</c> / <c>modal</c>）；<c>Icon</c> —— 也没有图标属性。
/// 两个都登记成空映射 + 说明，见 <see cref="MapTitle"/> 与 <see cref="MapIcon"/></description></item>
/// </list>
///
/// <para>
/// <b>★ 本桥最容易写错的地方是索引</b>：GTK4 的按钮组合不是枚举，而是一个
/// <c>string[]</c> 加两个 <c>int</c> 索引，<b>索引错一位不会报错、只会返回另一个按钮的索引</b>。
/// 所以那段逻辑单独放在 <see cref="MessageBoxButtonLayout"/> 里，
/// 只碰 BCL 类型，可以被单元测试逐格断言。
/// </para>
///
/// <para>
/// <b>★ 本桥能把"Esc 关掉"与"点了取消"分开</b>（GTK 会以
/// <c>GTK_DIALOG_ERROR_DISMISSED</c> 报后者之外的那种情况），
/// 这与 WinForms 桥<b>相反</b>——那边 Win32 把两者合并成 <c>IDCANCEL</c> 且没有第二个信号，
/// <c>None</c> 基本不可达。判据在 <see cref="GtkDialogError"/>。
/// </para>
///
/// <para>
/// <b>平台差异（要写进注释、但本轮不处理）</b>：<c>Gtk.AlertDialog</c> 是 GTK <b>4.10</b>
/// 起才有的类型（包自带的 <c>VersionAttribute</c> 实测写着 <c>4.10</c>）。
/// 运行时的 <c>libgtk-4</c> 低于 4.10 时这个对象根本建不出来 ——
/// 那属于"这次呈现起不来"，桥如实给 <c>null</c>（见 <see cref="ShowAsync"/>），
/// <b>不做</b>任何"退回 <c>Gtk.MessageDialog</c>"的兜底：那条路在 GTK4 上已被废弃，
/// 而且它没有异步入口（GTK4 的 <c>Gtk.Dialog</c> 没有 <c>Run()</c>）。
/// </para>
///
/// <para>
/// </para>
/// </summary>
public sealed class MessageBoxHandler : ViewHandler<IMessageBox, PlatformView<GtkAlertDialog>>, IMessageBoxHandler, IMessageBoxPresenter
{
    public MessageBoxHandler() : base(MessageBoxMapper, MessageBoxCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与文件对话框、托盘等非布局对象同一处理）。
    ///
    /// <para>
    /// ⚠️ <b>六个键故意指向同一个函数</b>，因为它们在原生侧是<b>同一组实参</b>：
    /// <c>Buttons</c> 决定"有哪几个按钮"，四个文案属性决定"每个按钮上写什么"，
    /// <c>DefaultResult</c> 决定"按回车算点了哪个"—— 三者合起来才是
    /// <c>Buttons</c> / <c>CancelButton</c> / <c>DefaultButton</c> 这三个原生属性的完整值。
    /// 这样<b>先后顺序不影响结果</b> —— 映射只在属性<b>变化</b>时跑，
    /// 若六个键各写一部分，先设哪个就会决定最终状态
    /// （一个只在特定赋值顺序下复现的 bug，WinUI 桥记过同一处）。
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IMessageBox.Message)] = MapMessage,
            // GTK4 的 AlertDialog **真有**次级文本槽位（Detail），所以这里是"映射到某个属性"，
            // 不是 WinForms / WinUI 那种"追加到正文之后"。全八平台里原生有次级槽位的只有三家。
            [nameof(IMessageBox.Detail)] = MapDetail,

            // 六个键 → 同一个函数（理由见本字段的注释）。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.DefaultResult)] = MapButtons,
            [nameof(IMessageBox.OkText)] = MapButtons,
            [nameof(IMessageBox.CancelText)] = MapButtons,
            [nameof(IMessageBox.YesText)] = MapButtons,
            [nameof(IMessageBox.NoText)] = MapButtons,

            // —— 如实无落地位的那两个（登记空映射 + 说明，不是"忘了写"）——
            [nameof(IMessageBox.Title)] = MapTitle,
            [nameof(IMessageBox.Icon)] = MapIcon,
        };

    /// <summary>
    /// 本桥没有命令（弹出不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// 空映射照旧链在全局上游之上，理由与 <see cref="MessageBoxMapper"/> 一致。
    /// </summary>
    public static readonly ICommandMapper<IMessageBox, IMessageBoxHandler> MessageBoxCommandMapper =
        new CommandMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素：一个空的 <c>Gtk.AlertDialog</c>，配置由映射写进去，呈现时才 <c>ChooseAsync</c>。
    ///
    /// <para>
    /// ⚠️ <b>用静态工厂 <c>NewWithProperties</c>，不用 <c>new Gtk.AlertDialog()</c></b> ——
    /// 后者在本仓库钉住的 GirCore 0.8.1 上会报 <c>GirCore1007</c>（"Regular C# constructors
    /// on native classes will be removed…"），而 <b>Release 下 <c>TreatWarningsAsErrors=True</c>
    /// 会把它变成错误</b>（Debug 下不是错误，所以这是个"只有 CI 的 Release 才红"的坑）。
    /// 这个类型<b>没有</b> <c>New()</c> 静态工厂（实测：<c>Gtk.Internal.AlertDialog</c> 里没有
    /// <c>New</c>，而 <c>Gtk.Internal.FileDialog</c> 有）—— 所以只有 <c>NewWithProperties</c> 这一条路，
    /// 参数传空数组（它不是 <c>params</c>）。
    /// </para>
    ///
    /// <para>
    /// <c>Modal</c> 显式写一次：本契约的消息框一律是模态的（见 <see cref="IMessageBox"/> 的类注释），
    /// GTK 的默认值恰好也是 <c>TRUE</c>，但"默认值"不是契约的一部分，写出来更稳。
    /// </para>
    /// </summary>
    protected override PlatformView<GtkAlertDialog> CreatePlatformElement()
    {
        var dialog = GtkAlertDialog.NewWithProperties(Array.Empty<GObject.ConstructArgument>());
        dialog.Modal = true;
        return new PlatformView<GtkAlertDialog>(dialog, nint.Zero, dialog.Dispose);
    }

    /// <summary>没有"接上"这一步：原生对话框对象建好即用，异步调用的接线在 <see cref="ShowCoreAsync"/> 内部完成。</summary>
    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<GtkAlertDialog> platformView) { }

    /// <summary>
    /// 没有额外收尾：原生对象的释放由 <see cref="CreatePlatformElement"/> 交给
    /// <c>PlatformView</c> 的释放动作（基类在断开时会调它）。
    /// </summary>
    protected override void DisconnectHandler(IMessageBox virtualView, PlatformView<GtkAlertDialog> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的消息框。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现消息框并等用户点按钮，返回结果。三条出路的语义写在
    /// <see cref="IMessageBoxPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：GTK 不是线程安全的，<c>ChooseAsync</c> 必须在 UI 线程（= 主循环线程）上发起。
    /// 调用方已在 UI 线程就直接发起；不在就经 <c>IMxuiDispatcher.InvokeAsync</c> 封送 ——
    /// 那条路返回的 <c>Task</c> 会由 UI 线程跑完后收官，调用方不被阻塞。
    /// 注意这里<b>不存在</b> WinForms 那种"UI 线程上阻塞但泵消息"的形态：
    /// GirCore 把 <c>ChooseAsync</c> 包装成了真 <c>Task</c>，所以两条路都是干净的异步。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 返回值是 <c>null</c>（"这次呈现起不来"）而不是 <see cref="MessageBoxResult.None"/> ——
    /// 后者会被当成"用户关掉了"，那是个假话。
    /// 这个位不能靠"用户点不到"来省：主循环里跑着别的续体，重入是可能发生的。
    /// </para>
    /// </summary>
    public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<MessageBoxResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        // 已在 UI 线程（或应用没接调度器）：直接发起。GTK 的主循环只由唯一线程驱动，
        // 没有调度器时"在哪个线程调"由调用方负责 —— 契约本来就写着必须在 UI 线程上调用。
        if (dispatcher is null || !dispatcher.IsInvokeRequired) return ShowCoreAsync(owner);

        // 跨线程：封送到 UI 线程再发起。用的是 Func<Task<T>> 那个重载，
        // 所以返回的已经是"摊平"过的任务（不是 Task<Task<T>>）。
        return dispatcher.InvokeAsync(() => ShowCoreAsync(owner));
    }

    /// <summary>
    /// 真正发起一次呈现。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<MessageBoxResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var native = PlatformView?.View;
        if (native is null) return null;

        _isShowing = true;
        try
        {
            // ⚠️ 布局必须在 await **之前**取定：它要和"此刻已经写进原生对象的按钮配置"配套。
            // 若放到 await 之后从虚拟视图重算，用户在对话框开着的期间改了 Buttons，
            // 就会用**新的**组合去解释**旧的**对话框返回的索引 —— 索引含义直接错位。
            var layout = MessageBoxButtonLayout.Create(VirtualView);

            // 宿主给不出来时传 null —— GTK 接受无父窗口的 alert（gtk_alert_dialog_choose 的
            // parent 标着 nullable，包自带的 XML 与官方文档都写明 "can be NULL"）。
            // owner 在契约里是"归属提示"而非必需输入，所以这不是失败。
            var host = ResolveHost(owner);

            var index = await native.ChooseAsync(host).ConfigureAwait(true);
            return layout.Translate(index);
        }
        catch (GLib.GException exception) when (GtkDialogError.IsDismissed(exception))
        {
            // 用户按 Esc 关掉了（cancel-button 为 -1 / 无效索引时 GTK 就是这么报的），
            // 或者点了窗口关闭按钮 —— 对话框消失了，但**没有任何按钮的语义**与之对应。
            // 这正是契约的 MessageBoxResult.None，
            // 与"点了取消"（Cancel）是两件事。
            return MessageBoxResult.None;
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。对话框起不来
            // （GTK 低于 4.10、没有可用显示、对象已释放…）属于"这次呈现没拿到结果"，
            // 不是"平台不支持" —— 两者都落在 null 上，调用方用 IsSupported 区分大类。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 GTK 意义上的父窗口。
    ///
    /// <para>
    /// <b>与 <c>FileDialogHandler.ResolveHost</c> 逐字同款</b>：调用方传进来的可能是
    /// 窗口里的某个视图，它的原生对象是 <c>Gtk.Widget</c> 而不是 <c>Gtk.Window</c>，
    /// 所以对 Widget 要顺着 <c>GetRoot()</c> 走到根再看它是不是窗口 ——
    /// 直接把它当 parent 会在 GTK 侧得到一个类型错误。宿主给不出时返回 <c>null</c>。
    /// </para>
    /// </summary>
    private static GtkWindow? ResolveHost(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is GtkWindow window) return window;
        if (platformView is Widget widget) return widget.GetRoot() as GtkWindow;
        return null;
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IMessageBox.Message"/> → <c>Gtk.AlertDialog.Message</c>（主文本）。
    ///
    /// <para>
    /// ⚠️ <b><c>null</c> 写成空串，而不是"不写"</b> —— 这一处<b>刻意与同工程的
    /// <c>FileDialogHandler.MapTitle</c> 不同</b>（那里 <c>null</c> = 不写，让原生保持
    /// <c>NULL</c> 的平台默认标题）。理由是这两个属性在原生侧的角色根本不同：
    /// 文件对话框的 <c>title</c> 有"平台默认标题"这个<b>有意义</b>的 NULL 状态，
    /// 而 alert 的 <c>message</c> <b>就是内容本身</b>，没有"默认内容"可言。
    /// 若照 Title 那样"<c>null</c> 就不写"，先设过正文、再置回 <c>null</c> 就会
    /// <b>把上一次的正文留在对话框上</b> —— 那是让应用显示它没要求过的内容，
    /// 比显示一段空正文糟得多（WinForms / WinUI 两桥也是"总是写、空就是空串"，
    /// 三桥在这一点上一致）。
    /// </para>
    ///
    /// <para>
    /// 由此留下一处如实的平台局限：GTK4 的 <c>set_message</c> 收不了 <c>NULL</c>，
    /// 所以"没有正文"在本平台落成<b>空串</b>而不是 <c>NULL</c>（两者在 GTK 里是两个不同的值）。
    /// 对"从没设过"这条最常见路径没有影响。
    /// </para>
    /// </summary>
    private static void MapMessage(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } native) return;

        native.Message = box.Message ?? string.Empty;
    }

    /// <summary>
    /// <see cref="IMessageBox.Detail"/> → <c>Gtk.AlertDialog.Detail</c>（次级文本）。
    ///
    /// <para>
    /// <b>本平台是"原生真有次级槽位"的 3/8 之一</b>（另两家是 GTK3 的 <c>SecondaryText</c>
    /// 与 macOS 的 <c>InformativeText</c>）：GTK 会把它画成小一号的补充文字，
    /// <b>不是</b>追加到正文后面。所以这里<b>不能</b>借用 WinForms / WinUI 那种
    /// <c>Compose(Message, Detail)</c> 的合成写法 —— 那会让正文里出现重复的 Detail。
    /// </para>
    ///
    /// <para><c>null</c> 写成空串的理由与 <see cref="MapMessage"/> 完全相同。</para>
    /// </summary>
    private static void MapDetail(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } native) return;

        native.Detail = box.Detail ?? string.Empty;
    }

    /// <summary>
    /// 按钮组合 + 四个文案 + 默认按钮 → <c>Buttons</c> / <c>CancelButton</c> / <c>DefaultButton</c>。
    ///
    /// <para>
    /// <b>★ 为什么六个键指向本函数</b>：这三个原生属性是<b>一起算出来</b>的
    /// （默认按钮的合法取值依赖当前是哪一组按钮；取消索引也依赖；文案数组的长度就是索引的上界）。
    /// 若拆开各写一部分，结果就取决于"哪个属性先被赋值"——一个只在特定赋值顺序下复现的 bug。
    /// 本函数每次都从虚拟视图<b>整套重算重写</b>，所以顺序无关，也没有"上次留下的半个状态"。
    /// </para>
    ///
    /// <para>
    /// <b>索引怎么算、为什么这么算</b>全部在 <see cref="MessageBoxButtonLayout"/> 里
    /// （那段是纯函数、可脱机单元测试），本函数只负责把三个值写下去。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这里也顺便处理了"空串"</b>：<see cref="MessageBoxButtonLayout.Create"/> 会把
    /// <c>null</c> 与空串都归一成兜底文案，
    /// 所以写进 <c>Buttons</c> 的数组里<b>不可能出现空串</b> —— 不会画出没有字的按钮。
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } native) return;

        var layout = MessageBoxButtonLayout.Create(box);

        native.Buttons = layout.Labels;
        native.CancelButton = layout.CancelIndex;
        native.DefaultButton = layout.DefaultIndex;
    }

    /// <summary>
    /// <b>空映射 —— GTK4 上标题给不出去</b>（2026-09-21，写本桥时核实）。
    ///
    /// <para>
    /// <b>为什么给不出去（查清的，不是"没找到"）</b>：<c>Gtk.AlertDialog</c>
    /// <b>没有标题属性</b> —— 实测它的属性表只有 <c>buttons</c> / <c>cancel-button</c> /
    /// <c>default-button</c> / <c>detail</c> / <c>message</c> / <c>modal</c> 六个。
    /// 这不是遗漏：它内部建的是一个 <c>Gtk.MessageDialog</c>，
    /// 而消息对话框在 GTK 里是"没有窗口标题"的东西 —— 它把 <c>message</c>
    /// 画成醒目的主文本（起"标题"的视觉作用），<c>detail</c> 画成小字补充。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不要"顺手"把 <c>Title</c> 塞进 <c>Message</c></b>：那会与
    /// <see cref="MapMessage"/> 抢同一个原生属性（两者都是"变化时跑"，
    /// 结果取决于赋值顺序），而且会让对话框正文里出现一行应用没打算显示成正文的字。
    /// 标题在 GTK4 上<b>如实丢掉</b>，这与 <c>Icon</c> 在 4/8 上丢掉是同一条原则
    /// （部分平台才有的能力只在部分平台生效，不兜底）。
    /// </para>
    ///
    /// <para>
    /// <b>登记成空映射而不是不登记</b>：这是<b>有意的"如实无落地位"</b>，
    /// 与"忘了写"在代码上长得一样，所以必须有这条注释把它区分开 ——
    /// 遇到"设了没反应"时，先看这里有没有映射，比去猜"是不是漏了"高效得多。
    /// </para>
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box) { }

    /// <summary>
    /// <b>空映射 —— GTK4 的 alert 没有图标</b>（与 WinUI / iOS 同属 4/8 那一档）。
    ///
    /// <para>
    /// <b>为什么给不出去</b>：<c>Gtk.AlertDialog</c> 的属性表里没有任何图标项（实测）。
    /// GTK3 的 <c>Gtk.MessageDialog</c> 有 <c>MessageType</c> 可以挑图标，
    /// 但那个类型在 GTK4 上已被废弃、<c>AlertDialog</c> 没有把它带过来。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不做兜底</b>：想补一个图标只能自己往对话框里塞 <c>Gtk.Image</c>，
    /// 而 <c>AlertDialog</c> 根本没有暴露内部控件树 —— 那等于放弃这个原生对象、
    /// 自绘一个对话框，违反"叶子控件原生优先、不自绘"的立项原则。
    /// 按"部分平台才有的属性只在部分平台生效"如实接受。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box) { }
}
