using System.Windows.Forms;

// WinForms 侧的同名类型一律走别名（与 FileDialogHandler 同一姿态），
// 而且这里同样是**必需**的：Core 的 MicroSugar.Mxui 命名空间里就有
// MessageBoxButtons / MessageBoxIcon / MessageBoxResult 三个同名枚举，
// 不写别名的话裸名会解析到契约那三个上（理由见 MessageBoxPlatform.cs 顶部）。
using WinFormsMessageBox = System.Windows.Forms.MessageBox;
using WinFormsMessageBoxButtons = System.Windows.Forms.MessageBoxButtons;
using WinFormsMessageBoxDefaultButton = System.Windows.Forms.MessageBoxDefaultButton;
using WinFormsMessageBoxIcon = System.Windows.Forms.MessageBoxIcon;
using IMessageBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IMessageBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.WinForms.MessageBoxPlatform>>;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="IMessageBox"/> 的 WinForms 实现：落到
/// <c>System.Windows.Forms.MessageBox</c> 上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>MessageBox</c> 就在
/// <c>System.Windows.Forms</c> 这个主场 TFM 内，没有额外的包要拖进来。
/// 所以 <c>ViewHandlerProvider</c> 直接登记它。
/// </para>
///
/// <para>
/// <b>★ 本桥的平台元素是一个"持有物"，不是原生对话框对象</b> ——
/// <c>MessageBox.Show</c> 是<b>静态方法</b>，没有可持有的实例。
/// 该持有物存的是"将要传给 <c>Show</c> 的那一组实参"，
/// 完整说明见 <see cref="MessageBoxPlatform"/>。
/// </para>
///
/// <para>
/// <b>★ 本桥最重要的平台事实：WinForms <u>分不出"点了取消"与"按了 Esc"</u>。</b>
/// 这与 WinUI 那个坑<b>同源但方向相反</b>（见 <see cref="Translate"/>）：
/// <list type="bullet">
/// <item>WinUI：<c>ContentDialogResult.None</c> 把两者合并成 <c>None</c>，
/// 靠 <c>CloseButtonClick</c> 事件才拆开；</item>
/// <item><b>WinForms：Win32 把它们合并成 <c>IDCANCEL</c>，而且没有第二个信号可用</b>
/// —— 所以本桥上 <see cref="MessageBoxResult.None"/> <b>基本不可达</b>。</item>
/// </list>
/// 这不是漏实现，是<b>平台没有提供区分手段</b>：契约允许"部分平台降级"，
/// 而本桥的降级形态就是"<c>Cancel</c> 把 Esc 也算进去"。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>：
/// </para>
/// <list type="table">
/// <item><term>真的落下去（写进持有物）</term>
/// <description><c>Title</c> / <c>Message</c> 与 <c>Detail</c>（<b>同一个函数</b>，合成一段正文）/
/// <c>Buttons</c> 与 <c>DefaultResult</c>（<b>同一个函数</b>，因为默认按钮依赖按钮集合）/
/// <c>Icon</c></description></item>
/// <item><term>如实无落地位</term>
/// <description>四个文案属性 <c>OkText</c> / <c>CancelText</c> / <c>YesText</c> / <c>NoText</c>
/// —— Win32 的 <c>MessageBox</c> 按钮文案<b>由系统按当前语言自绘</b>，没有入口可设。
/// 登记成空映射 + 说明，见 <see cref="MapButtonText"/></description></item>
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
    /// （与托盘、文件对话框等非布局对象同一处理）。
    ///
    /// <para>
    /// ⚠️ <b>两对键故意指向同一个函数</b>，因为它们在原生侧是<b>同一个实参</b>：
    /// <c>Message</c> 与 <c>Detail</c> 合起来写一段正文（Win32 只有一段文本）；
    /// <c>Buttons</c> 与 <c>DefaultResult</c> 合起来决定按钮组合 + 默认按钮。
    /// 这样<b>先后顺序不影响结果</b> —— 映射只在属性<b>变化</b>时跑，
    /// 若两对键各写一半，先设哪个就会决定最终状态
    /// （一个只在特定赋值顺序下复现的 bug）。
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IMessageBox, IMessageBoxHandler> MessageBoxMapper =
        new PropertyMapper<IMessageBox, IMessageBoxHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IMessageBox.Title)] = MapTitle,
            // 这两个是同一件事（合起来写一段正文），必须指向同一个函数。
            [nameof(IMessageBox.Message)] = MapText,
            [nameof(IMessageBox.Detail)] = MapText,
            // 这两个也是同一件事（默认按钮依赖按钮集合）。
            [nameof(IMessageBox.Buttons)] = MapButtons,
            [nameof(IMessageBox.DefaultResult)] = MapButtons,
            [nameof(IMessageBox.Icon)] = MapIcon,

            // —— 如实无落地位的那四个（登记空映射 + 说明，不是"忘了写"）——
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

    /// <summary>建立平台元素。<see cref="MessageBoxPlatform"/> 是持有物，建好即用。</summary>
    protected override PlatformView<MessageBoxPlatform> CreatePlatformElement()
    {
        var platform = new MessageBoxPlatform();
        return new PlatformView<MessageBoxPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：持有物不订阅任何事件。</summary>
    protected override void ConnectHandler(IMessageBox virtualView, PlatformView<MessageBoxPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：释放动作已经交给 <c>PlatformView</c>（见 <see cref="CreatePlatformElement"/>）。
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
    /// <b>线程</b>：<c>MessageBox.Show</c> 必须在 UI 线程上调用（它要跑 Win32 的模态消息循环），所以
    /// <list type="bullet">
    /// <item><b>调用方已在 UI 线程 / 没接调度器</b>：直接呈现，返回一条<b>已完成</b>的 <c>Task</c>。
    /// 这是 WinForms 模态的固有形态 —— <c>Show</c> <b>阻塞当前线程但持续泵消息</b>，
    /// 所以它并没有"卡死 UI"，只是"UI 线程此刻停在这一帧上"。
    /// 按框架的异步划线规则，这里<b>刻意不套 <c>TaskCompletionSource</c></b>：
    /// 结果在 <c>Show</c> 返回时就已拿到，套一层等于把一个"早就拿到"的结果
    /// 包装成一次假等待（见 <see cref="IMessageBoxPresenter"/> 的实现要求第 3 条）。</item>
    /// <item><b>调用方不在 UI 线程</b>：走 <c>IMxuiDispatcher</c> 封送 ——
    /// 那条路是真的异步（投递后立即返回未完成的任务），
    /// 于是"后台线程调 <see cref="ShowAsync"/> 不会把后台线程也钉死"这条成立。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 这个位不能靠"用户点不到"来省 —— <c>Show</c> 泵消息，
    /// 所以定时器 / 异步续体完全可能在对话框开着的时候再调进来，
    /// 而 Win32 的模态并<b>不</b>阻止第二个消息框弹出来（它会叠在上面）。
    /// 返回值是 <c>null</c>（"这次呈现起不来"），不是 <c>None</c> ——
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
            var host = ResolveHost(owner);

            // 宿主给不出来时退回"无宿主的模态呈现"，而不是失败 ——
            // owner 在契约里是"归属提示"而非必需输入（见 IMessageBoxPresenter.ShowAsync）。
            var answer = host is null
                ? WinFormsMessageBox.Show(
                    platform.Text, platform.Caption,
                    platform.Buttons, platform.Icon, platform.DefaultButton)
                : WinFormsMessageBox.Show(
                    host, platform.Text, platform.Caption,
                    platform.Buttons, platform.Icon, platform.DefaultButton);

            return Translate(answer);
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。原生对话框起不来
            // （宿主已销毁、会话被锁、没有交互式桌面…）属于"这次呈现没拿到结果"。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 把 Win32 的 <c>DialogResult</c> 翻译成本契约的五值结果。
    ///
    /// <para>
    /// <b>★★ 本桥最重要的一条平台事实：分不出"点了取消"与"按了 Esc"。</b>
    /// MSDN 对 <c>MessageBox</c> 的原文是
    /// <c>"If a message box has a Cancel button, the function returns the IDCANCEL value
    /// if either the ESC key is pressed or the Cancel button is selected. If the message box
    /// has no Cancel button, pressing ESC has no effect."</c>（<c>[文档]</c>）
    /// ⇒ <b>两种情形返回的是同一个值</b>，而且<b>没有第二个信号可用</b>
    /// （这与 WinUI 能靠 <c>CloseButtonClick</c> 事件拆开<b>形成对照</b>）。
    /// </para>
    ///
    /// <para>
    /// <b>⇒ 本桥上 <see cref="MessageBoxResult.None"/> 基本不可达</b>：
    /// </para>
    /// <list type="table">
    /// <item><term><c>Ok</c></term><description>没有取消按钮 ⇒ Esc <b>无效果</b>；关掉只有一个出路，报 <c>Ok</c></description></item>
    /// <item><term><c>OkCancel</c> / <c>YesNoCancel</c></term><description>Esc 与取消按钮<b>都报 <c>Cancel</c></b>（不可分）</description></item>
    /// <item><term><c>YesNo</c></term><description>没有取消按钮 ⇒ Esc <b>无效果</b></description></item>
    /// </list>
    ///
    /// <para>
    /// <b>这是"如实降级"而不是漏实现</b>：契约的原则是"部分平台才有的能力→只在该平台生效，
    /// 不做兜底；降级是正当结果"。桥<b>不</b>去猜（例如"返回值是 Cancel 且对话框存活时间很短
    /// 就当成 Esc"——那是在编造一个不可靠的启发式，比老实承认分不出更糟）。
    /// </para>
    ///
    /// <para>
    /// <b>默认分支为什么不硬塞一个近似值</b>：<c>Abort</c> / <c>Retry</c> / <c>Ignore</c> /
    /// <c>Continue</c> / <c>TryAgain</c> 这五个值<b>本契约的按钮组合产生不了</b>
    /// （它们来自 <c>AbortRetryIgnore</c> / <c>RetryCancel</c> 那三档，而契约里没有对应档位）。落 <see cref="MessageBoxResult.None"/>（"对话框消失但没有按钮语义"）
    /// 是唯一诚实的兜底 —— 也顺带覆盖了 <c>DialogResult.None</c> 本身。
    /// </para>
    /// </summary>
    private static MessageBoxResult Translate(DialogResult answer) => answer switch
    {
        DialogResult.OK => MessageBoxResult.Ok,
        DialogResult.Cancel => MessageBoxResult.Cancel,
        DialogResult.Yes => MessageBoxResult.Yes,
        DialogResult.No => MessageBoxResult.No,

        // DialogResult.None，以及本契约产生不了的那五个值。
        _ => MessageBoxResult.None,
    };

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 Win32 意义上的 owner 窗口。
    ///
    /// <para>
    /// <b>与 <c>FileDialogHandler.ResolveHost</c> 逐字同款</b>，包括多出来的一步
    /// <c>FindForm()</c>：Win32 的模态 owner 必须是<b>顶层窗口</b>。
    /// 调用方传进来的可能是窗口里的某个视图（其原生对象是子控件），直接把它当 owner
    /// 会让模态归属挂在一个子窗口上 —— 表现为对话框不跟随宿主窗口、宿主也不会被正确禁用。
    /// <c>FindForm()</c> 对本身就是 Form 的宿主返回它自己，所以这一条对两种情况都成立。
    /// </para>
    ///
    /// <para>宿主给不出时返回 <c>null</c>，由调用方退回无宿主模态。</para>
    /// </summary>
    private static IWin32Window? ResolveHost(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is Control control) return control.FindForm() ?? control;
        if (platformView is IWin32Window window) return window;
        return null;
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// 标题 → 原生 caption。<c>null</c> 如实落成空串
    /// （Win32 的 <c>MessageBox</c> 收的就是字符串，空串等价于平台默认标题）。
    /// </summary>
    private static void MapTitle(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Caption = box.Title ?? string.Empty;
    }

    /// <summary>
    /// 正文：把 <c>Message</c> 与 <c>Detail</c> 合成<b>一段</b>文本。
    ///
    /// <para>
    /// <b>为什么 Detail 是"追加"而不是"映射到某个属性"</b>：Win32 的 <c>MessageBox</c>
    /// <b>只有一段文本</b>，没有次级槽位。按契约，
    /// 没有槽位的平台把 <c>Detail</c> 追加到 <c>Message</c> 之后 ——
    /// 这是"降级但仍可见"，不是"空操作"，所以 <c>Detail</c> 才留在了契约里。
    /// （本平台与 WinUI 同属"追加"那一档；原生有次级槽位的是 GTK3 / GTK4 / macOS 三家。）
    /// </para>
    ///
    /// <para>
    /// <b>为什么两个键指向本函数</b>：两者写的是同一段文本。
    /// 若各写一半，先设 <c>Message</c> 再设 <c>Detail</c> 与反过来会得到不同结果 ——
    /// 一个只在特定赋值顺序下复现的 bug。指向同一个函数就与顺序无关。
    /// </para>
    /// </summary>
    private static void MapText(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Text = MicroSugar.Mxui.MessageBoxText.Compose(box.Message, box.Detail);
    }

    /// <summary>
    /// 按钮集合 → 原生按钮组合 + 默认按钮。
    ///
    /// <para>
    /// <b>★ 为什么两个键指向本函数</b>：默认按钮的合法取值
    /// <b>依赖当前是哪一组按钮</b> —— <c>Buttons = Ok</c> 时「否」不存在，
    /// 把默认按钮设成 <c>Button2</c> 是没有意义的。所以按钮集合一变，
    /// 默认按钮必须跟着重算；两者绑在一起才不会有"设了 Buttons 之后默认按钮指向不存在的按钮"
    /// 这种半死状态。
    /// </para>
    ///
    /// <para>
    /// <b>四档一一对应，没有降级</b>（本平台四档全 ✅）——
    /// 这是本桥比 WinUI 省事的地方：WinUI 要拿三个按钮槽去凑四个语义，
    /// 而 WinForms 的原生枚举本身就是那四档。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>契约枚举 → 原生枚举必须逐值写出，不能靠 <c>(int)</c> 强转</b>：
    /// 两边虽然<b>今天</b>名字与顺序碰巧一致，但它们是<b>两个独立演化的枚举</b> ——
    /// 强转等于把"对应关系"押在"数字恰好相同"上，将来任何一边插入一个值都会静默错位。
    /// （这与"<c>MessageBoxIcon</c> 有 9 个值、其中四个是别名"是同一类陷阱：
    /// 看名字以为能对应，实际不能。）
    /// </para>
    /// </summary>
    private static void MapButtons(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Buttons = box.Buttons switch
        {
            MessageBoxButtons.OkCancel => WinFormsMessageBoxButtons.OKCancel,
            MessageBoxButtons.YesNo => WinFormsMessageBoxButtons.YesNo,
            MessageBoxButtons.YesNoCancel => WinFormsMessageBoxButtons.YesNoCancel,

            // MessageBoxButtons.Ok（以及枚举将来若加了值 —— "没覆盖到"不该变成崩溃，
            // 按"最保守的一组"降级）。
            _ => WinFormsMessageBoxButtons.OK,
        };

        platform.DefaultButton = ResolveDefaultButton(box);
    }

    /// <summary>
    /// <c>DefaultResult</c> → <c>MessageBoxDefaultButton</c>。
    ///
    /// <para>
    /// <b>只接受与当前 <see cref="IMessageBox.Buttons"/> 相符的取值</b>
    /// （契约上写着这条要求）：不相符时<b>静默退回平台默认</b>，
    /// 而不是抛 —— 契约接口"绝不抛"的硬约束在这里同样成立。
    /// </para>
    ///
    /// <para>
    /// <b>槽位对应</b>（Win32 的 <c>Button1/2/3</c> 是"从左到右第几个"，不是语义名）：
    /// </para>
    /// <list type="table">
    /// <item><term><c>Ok</c></term><description>Button1 = 确定</description></item>
    /// <item><term><c>OkCancel</c></term><description>Button1 = 确定，Button2 = 取消</description></item>
    /// <item><term><c>YesNo</c></term><description>Button1 = 是，Button2 = 否</description></item>
    /// <item><term><c>YesNoCancel</c></term><description>Button1 = 是，Button2 = 否，Button3 = 取消</description></item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>"不干预"在本平台没有独立表达</b>：Win32 只有
    /// <c>MB_DEFBUTTON1/2/3</c>，<b>没有"我不指定"这一档</b>。
    /// 所以 <see cref="MessageBoxResult.None"/> 落成 <c>Button1</c> ——
    /// 而 <c>Button1</c> 恰好就是 Win32 的默认值，于是"不干预"与"平台默认"在这里
    /// 得到同一个结果。这是本平台与 WinUI 的一处差别（那边有 <c>ContentDialogButton.None</c>
    /// 可以如实表达"不干预"）。
    /// </para>
    /// </summary>
    private static WinFormsMessageBoxDefaultButton ResolveDefaultButton(IMessageBox box)
    {
        var buttons = box.Buttons;

        // 主按钮槽（确定 / 是）—— 四组都有，且都在 Button1。
        var primaryResult = buttons is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel
            ? MessageBoxResult.Ok
            : MessageBoxResult.Yes;

        if (box.DefaultResult == primaryResult) return WinFormsMessageBoxDefaultButton.Button1;

        // 次按钮槽（Button2）：OkCancel 下是「取消」，YesNo / YesNoCancel 下是「否」。
        // ⚠️ 这两种情况必须分开写：同一个 Button2 在两个按钮组合下是**两个不同的语义**，
        //    合成一个条件就会让 OkCancel 的「否」也命中（而那一组根本没有「否」）。
        if (buttons == MessageBoxButtons.OkCancel && box.DefaultResult == MessageBoxResult.Cancel)
            return WinFormsMessageBoxDefaultButton.Button2;

        if (buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel
            && box.DefaultResult == MessageBoxResult.No)
        {
            return WinFormsMessageBoxDefaultButton.Button2;
        }

        // 第三按钮槽（Button3 = 取消）—— 只有 YesNoCancel 有。
        if (buttons == MessageBoxButtons.YesNoCancel && box.DefaultResult == MessageBoxResult.Cancel)
            return WinFormsMessageBoxDefaultButton.Button3;

        // 包括 DefaultResult == None（= 不干预），以及"与按钮集合不符"的各种组合。
        return WinFormsMessageBoxDefaultButton.Button1;
    }

    /// <summary>
    /// 图标 → 原生 <c>MessageBoxIcon</c>。<b>本平台四档全有落地位</b>。
    ///
    /// <para>
    /// ⚠️ <b>刻意只写四个"正名"，不用别名</b>：原生的 <c>MessageBoxIcon</c> 有 9 个成员，
    /// 其中 <c>Hand</c>/<c>Stop</c>/<c>Exclamation</c>/<c>Asterisk</c> 是别名
    /// （<c>Hand == Stop</c>、<c>Exclamation == Warning</c>、<c>Asterisk == Information</c>）。
    /// 用别名不会报错、行为也一样，但会让"本契约的图标档位 ↔ 原生档位"的对应关系
    /// 在读代码时变得不可枚举。
    /// </para>
    /// </summary>
    private static void MapIcon(IMessageBoxHandler handler, IMessageBox box)
    {
        if (handler.PlatformView?.View is not { } platform) return;

        platform.Icon = box.Icon switch
        {
            MessageBoxIcon.Information => WinFormsMessageBoxIcon.Information,
            MessageBoxIcon.Warning => WinFormsMessageBoxIcon.Warning,
            MessageBoxIcon.Error => WinFormsMessageBoxIcon.Error,
            MessageBoxIcon.Question => WinFormsMessageBoxIcon.Question,

            // MessageBoxIcon.None（以及枚举将来若加了值）。
            _ => WinFormsMessageBoxIcon.None,
        };
    }

    /// <summary>
    /// <b>空映射 —— WinForms 上按钮文案给不出去</b>（2026-09-21，契约加了四个文案成员之后）。
    ///
    /// <para>
    /// <b>为什么给不出去（查清的，不是"没找到"）</b>：<c>MessageBox.Show</c> 是 Win32
    /// <c>MessageBox</c> API 的薄包装，按钮由<b>系统按当前语言自绘</b>
    /// （<c>MB_OK</c> 之类只是"要哪几个键"，没有"键上写什么"这个参数）。
    /// 想自定义文案只能自绘一个 <c>Form</c> —— 那等于放弃系统消息框
    /// （连带丢掉系统模态、DPI、无障碍、主题这一整套既有行为），
    /// 且违反"叶子控件原生优先、不自绘"的立项原则。代价与收益不成比例。
    /// </para>
    ///
    /// <para>
    /// <b>这是本契约里"部分平台忽略"的一档，且失败模式良性</b>：
    /// 应用设了文案，本平台<b>看不到</b>那两个自定义字，
    /// 但按钮<b>照常出现</b>、结果语义<b>照常正确</b> —— 只是字是系统的。
    /// 这与 <c>IsMessageMarkup</c> 那种"显示错误内容"的失败模式完全不同，
    /// 所以契约接受这种降级。
    /// </para>
    ///
    /// <para>
    /// <b>登记成空映射而不是不登记</b>：这是<b>有意的"如实无落地位"</b>，
    /// 与"忘了写"在代码上长得一样，所以必须有这条注释把它区分开 ——
    /// 遇到"设了没效果"时，先看这里有没有映射，比去猜"是不是漏了"高效得多。
    /// （与 <c>FileDialogHandler.MapViewMode</c> / <c>MapCommitButtonText</c> 同一姿态。）
    /// </para>
    /// </summary>
    private static void MapButtonText(IMessageBoxHandler handler, IMessageBox box) { }
}
