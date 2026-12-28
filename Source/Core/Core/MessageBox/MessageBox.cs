using System.Threading.Tasks;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>
/// 系统消息框的 Controls 侧实现：<b>一次配置 + 一次呈现</b>，
/// 按钮组合由 <see cref="Buttons"/> 选择。
///
/// <para>
/// ⚠️ <b>已知问题：本类名与 <c>System.Windows.Forms.MessageBox</c> 重名</b>
/// （与 <see cref="OpenFileDialog"/> 的先例一致）。
/// 一个同时写了 <c>using System.Windows.Forms;</c> 与 <c>using MicroSugar.Mxui;</c> 的应用
/// 在不带限定名地写 <c>MessageBox.Show("x")</c> 时会得到
/// <c>error CS0104: "MessageBox" 是"System.Windows.Forms.MessageBox"和"MicroSugar.Mxui.MessageBox"之间的不明确的引用</c>。
/// </para>
///
/// <para>
/// <b>★ 这次撞车面比 <see cref="OpenFileDialog"/> 那次大，必须知道</b>：
/// <c>OpenFileDialog</c> 在 WinForms 应用里是"偶尔 new 一下"，
/// 而 <c>MessageBox.Show(...)</c> 是<b>随处可见</b>的写法。所以从 WinForms 迁移过来的代码
/// <b>大概率</b>会撞上，而不是偶尔。
/// </para>
///
/// <para>
/// <b>解法（应用侧一行）</b>：
/// </para>
///
/// <code>
/// using Mxui = MicroSugar.Mxui;            // 与 System.Windows.Forms 并存时的隔离手法
///
/// var result = await Mxui.MessageBox.ShowAsync("保存成功");   // 本框架的（实例类型 + 静态糖）
/// System.Windows.Forms.MessageBox.Show("旧的写法");           // WinForms 的（静态方法）
/// </code>
///
/// <para>
/// <b>为什么改名不划算</b>：八个平台原生都叫 message box / alert，
/// 改名（<c>MessageDialog</c> / <c>Alert</c>）反而不直观，也与
/// <c>OpenFileDialog</c> 已拍板的口径不一致。
/// 而且两者的<b>使用形态本来就不同</b> —— 本类是<b>实例类型</b>（可以 new 出来配好再呈现），
/// WinForms 那个是<b>静态方法</b>。真正的撞车只发生在"静态式写法"这一种，
/// 而本类的静态糖叫 <see cref="ShowAsync(string, IVirtualView?)"/>，
/// 与 <c>Show</c> 也不同名 —— 冲突只落在 <c>Show("x")</c> 这一句上。
/// </para>
///
/// <para>
/// <b>它是"虚拟对象"档，不是控件</b>：继承 <see cref="MxObject"/> 而不是 <c>View</c>，
/// 所以没有 <c>Width</c> / <c>Height</c> / <c>Margin</c> / <c>Background</c> 那一整批
/// 布局成员，也<b>不进视觉树</b>。完整判据见 <see cref="IMessageBox"/>。
/// </para>
///
/// <para>
/// <b>呈现走 handler 侧的能力接口</b>（照抄 <see cref="OpenFileDialog"/> 的范式）：
/// 本类只做两件事 —— 把"平台支不支持"如实公开出来（<see cref="IsSupported"/>）；
/// 不支持时返回<b>中性值</b>（<see cref="ShowAsync(IVirtualView?)"/> 返回 <c>null</c>，<b>绝不抛</b>）。
/// </para>
///
/// <example>
/// <code>
/// // 对象式：需要标题 / 图标 / 按钮组合时用它
/// var box = new MessageBox
/// {
///     Title = "未保存的更改",
///     Message = "要保存对「文档1」的更改吗？",
///     Detail = "如果不保存，更改将丢失。",
///     Buttons = MessageBoxButtons.YesNoCancel,
///     Icon = MessageBoxIcon.Warning,
///     DefaultResult = MessageBoxResult.Yes,
///
///     // 按钮文案：不给（null）就用桥的兜底文案；⚠️ 空串同样按"没给"处理
///     //（WinUI 上空串 = 隐藏按钮，桥必须归一，见 IMessageBox 的类注释）。
///     YesText = "保存",
///     NoText = "不保存",
///     CancelText = "再想想",
/// };
///
/// var result = await box.ShowAsync(owner);
/// if (result is null) return;                        // 平台不支持 / 这次起不来
/// if (result == MessageBoxResult.None) return;       // 用户按 Esc / 点外部关了
/// if (result == MessageBoxResult.Yes) Save();
/// </code>
/// </example>
/// </summary>
public sealed class MessageBox : MxObject, IMessageBox
{
    /// <summary>Creates a message box using the current application's handler.</summary>
    public MessageBox() => BindButtonText(MxuiApplication.SharedApplication);

    internal MessageBox(MxuiApplication app) : base(app, allowMissingHandler: true)
        => BindButtonText(app);

    private void BindButtonText(IMxuiApplication app)
    {
        if (Localization.ControlTextResources.For(app) is not { } text) return;
        _ = new Localization.ControlTextBinding(text,this,OkTextProperty,"Common.Ok");
        _ = new Localization.ControlTextBinding(text,this,CancelTextProperty,"Common.Cancel");
        _ = new Localization.ControlTextBinding(text,this,YesTextProperty,"Common.Yes");
        _ = new Localization.ControlTextBinding(text,this,NoTextProperty,"Common.No");
    }

    /// <summary>对话框标题。默认 <c>null</c>。语义（含部分平台无此概念）见 <see cref="IMessageBox.Title"/>。</summary>
    public static readonly BindableProperty<MessageBox, string?> TitleProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(Title),
            defaultValue: null);

    /// <inheritdoc cref="TitleProperty" />
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>主体文本。<b>八平台都有落地位</b>。语义见 <see cref="IMessageBox.Message"/>。</summary>
    public static readonly BindableProperty<MessageBox, string?> MessageProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(Message),
            defaultValue: null);

    /// <inheritdoc cref="MessageProperty" />
    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>
    /// 次级文本。默认 <c>null</c>。
    /// 原生 3/8，其余五桥追加到 <see cref="Message"/> 之后 —— 见 <see cref="IMessageBox.Detail"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, string?> DetailProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(Detail),
            defaultValue: null);

    /// <inheritdoc cref="DetailProperty" />
    public string? Detail
    {
        get => GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    /// <summary>按钮组合。默认 <see cref="MessageBoxButtons.Ok"/>。逐平台落地位见 <see cref="MessageBoxButtons"/>。</summary>
    public static readonly BindableProperty<MessageBox, MessageBoxButtons> ButtonsProperty =
        BindableProperty<MessageBox, MessageBoxButtons>.Create(
            nameof(Buttons),
            defaultValue: MessageBoxButtons.Ok);

    /// <inheritdoc cref="ButtonsProperty" />
    public MessageBoxButtons Buttons
    {
        get => GetValue(ButtonsProperty);
        set => SetValue(ButtonsProperty, value);
    }

    /// <summary>
    /// 「确定」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「确定」键时被读，完整理由见 <see cref="IMessageBox.OkText"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, string?> OkTextProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(OkText),
            defaultValue: null);

    /// <inheritdoc cref="OkTextProperty" />
    public string? OkText
    {
        get => GetValue(OkTextProperty);
        set => SetValue(OkTextProperty, value);
    }

    /// <summary>
    /// 「取消」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// ⚠️ 改它<b>不会</b>改变语义：它永远报 <see cref="MessageBoxResult.Cancel"/>，
    /// 与 <see cref="MessageBoxResult.None"/>（Esc / 点外部）是两件事，见 <see cref="IMessageBox.CancelText"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, string?> CancelTextProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(CancelText),
            defaultValue: null);

    /// <inheritdoc cref="CancelTextProperty" />
    public string? CancelText
    {
        get => GetValue(CancelTextProperty);
        set => SetValue(CancelTextProperty, value);
    }

    /// <summary>
    /// 「是」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「是」键时被读，见 <see cref="IMessageBox.YesText"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, string?> YesTextProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(YesText),
            defaultValue: null);

    /// <inheritdoc cref="YesTextProperty" />
    public string? YesText
    {
        get => GetValue(YesTextProperty);
        set => SetValue(YesTextProperty, value);
    }

    /// <summary>
    /// 「否」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「否」键时被读，见 <see cref="IMessageBox.NoText"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, string?> NoTextProperty =
        BindableProperty<MessageBox, string?>.Create(
            nameof(NoText),
            defaultValue: null);

    /// <inheritdoc cref="NoTextProperty" />
    public string? NoText
    {
        get => GetValue(NoTextProperty);
        set => SetValue(NoTextProperty, value);
    }

    /// <summary>
    /// 图标。默认 <see cref="MessageBoxIcon.None"/>。
    /// ⚠️ <b>原生只有 4/8 有落地位</b>，见 <see cref="IMessageBox.Icon"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, MessageBoxIcon> IconProperty =
        BindableProperty<MessageBox, MessageBoxIcon>.Create(
            nameof(Icon),
            defaultValue: MessageBoxIcon.None);

    /// <inheritdoc cref="IconProperty" />
    public MessageBoxIcon Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>
    /// 默认聚焦哪个按钮。默认 <see cref="MessageBoxResult.None"/>（= 平台默认）。
    /// 取值须落在 <see cref="Buttons"/> 给定的集合里，见 <see cref="IMessageBox.DefaultResult"/>。
    /// </summary>
    public static readonly BindableProperty<MessageBox, MessageBoxResult> DefaultResultProperty =
        BindableProperty<MessageBox, MessageBoxResult>.Create(
            nameof(DefaultResult),
            defaultValue: MessageBoxResult.None);

    /// <inheritdoc cref="DefaultResultProperty" />
    public MessageBoxResult DefaultResult
    {
        get => GetValue(DefaultResultProperty);
        set => SetValue(DefaultResultProperty, value);
    }

    /// <summary>
    /// 本平台能否真的弹出消息框
    /// （即 Handler 是否实现了 <see cref="IMessageBoxPresenter"/>）。
    ///
    /// <para>
    /// <b>为什么这个位必须存在</b>：<see cref="ShowAsync(IVirtualView?)"/> 在不支持时返回 <c>null</c>，
    /// 而 <c>null</c> 同时也可以是"这次呈现起不来"。
    /// 两种处境的表现一模一样，只有本属性能把它们分开 ——
    /// 而使用方对这两件事的处理通常不同（前者要给替代路径，后者多半只是安静收场）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么留在控件上而不进虚拟视图契约</b>（与 <see cref="OpenFileDialog.IsSupported"/> 同一姿态）：
    /// 它承载的是"<b>某个桥做不了某个按钮集合</b>"这一天的表达能力
    /// （Wasm 的 <see cref="MessageBoxButtons.YesNoCancel"/> 就是这种情形）。
    /// 一个恒为 <c>true</c> 的能力位<b>没有害处</b>，而事后补一个能力位是<b>破坏性变更</b>。
    /// </para>
    /// </summary>
    public bool IsSupported => Handler is IMessageBoxPresenter;

    /// <summary>
    /// 呈现消息框并等用户点按钮，返回结果。完整语义（含三条出路、以及
    /// <paramref name="owner"/> 为什么是 <see cref="IVirtualView"/>）写在
    /// <see cref="IMessageBoxPresenter.ShowAsync"/> 上。
    ///
    /// <para>
    /// <b>不支持时返回 <c>null</c>，不抛</b>：这是本框架契约接口的硬约束。
    /// 用 <see cref="IsSupported"/> 区分"平台不支持"与"这次没起来"。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 必须在 UI 线程上调用</b>：八平台的原生消息框都要在持有 UI 线程上下文的地方弹出
    /// （WinForms 要 STA 线程跑消息循环、macOS 要 sheet 依附、Android 要 <c>AlertDialog.Show()</c>
    /// 在 <c>Activity</c> 上）。与 <c>ApplicationBuilder.Build()</c> 的落点要求是同一个道理 ——
    /// 时序框架不做跨线程编排，那属于调用方的意图。
    /// </para>
    /// </summary>
    public Task<MessageBoxResult?> ShowAsync(IVirtualView? owner)
        => Handler is IMessageBoxPresenter presenter
            ? presenter.ShowAsync(owner)
            : Task.FromResult<MessageBoxResult?>(null);

    /// <summary>
    /// <b>静态糖</b>：一条文案弹一个「确定」，省掉 new 与 Dispose。
    ///
    /// <para>
    /// 消息框是<b>一次性</b>的 —— <c>new MessageBox { Message = "保存成功" }.ShowAsync(o)</c>
    /// 连续写两次很笨重，而 <c>MessageBox.ShowAsync("保存成功")</c> 才是这类 API 的惯用形态。
    /// 需要标题 / 图标 / 按钮组合时用<b>对象式</b>。
    /// </para>
    ///
    /// <para>
    /// <b>它内部会正确地创建并释放那个临时对象</b>（在 <c>Task</c> 完成之后才释放，
    /// 见 <see cref="ShowAndReleaseAsync"/>），所以调用方<b>不会</b>踩到
    /// "在 <c>Task</c> 完成前就把对象释放掉"这个坑。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>为什么只有这一个重载、没有"带标题"的重载</b>：
    /// 若再加一个 <c>ShowAsync(string, string?, IVirtualView? = null)</c>，
    /// 那么 <c>ShowAsync("a", null)</c> 会在两个候选之间<b>歧义</b>（CS0121）——
    /// 第二个参数既可解释成本重载的 <c>owner</c>，也可解释成那个重载的标题。
    /// 带标题的写法请用对象式，那里没有歧义。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>参数非法与"平台做不到"一律返回 <c>null</c>，不抛</b>：
    /// <paramref name="message"/> 为 <c>null</c> 时直接返回 <c>null</c>。
    /// 这样做的理由是<b>与实例路径保持一致</b> ——
    /// <c>new MessageBox { Message = null }.ShowAsync(o)</c> 同样不可能抛
    /// （属性 setter 必须同步、不做校验），同一个输入在两条路径上不该有两种行为。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>但"应用没装配好"是同步抛出的</b>：没调
    /// <c>ApplicationBuilder...Build()</c>、或该桥没登记 <see cref="IMessageBox"/> 时，
    /// <see cref="MxObject"/> 的构造函数会抛<b>带根因</b>的 <see cref="InvalidOperationException"/>。
    /// 这个异常是<b>同步</b>冒出来的，不会被包进一条 faulted <c>Task</c> 里 ——
    /// 那正是 <see cref="ShowAndReleaseAsync"/> 把构造留在外面的原因
    /// （包进去的话，不 <c>await</c> 就看不见了）。
    /// </para>
    /// </summary>
    /// <param name="message">主体文本，见 <see cref="IMessageBox.Message"/>。</param>
    /// <param name="owner">宿主（归属提示），见 <see cref="IMessageBoxPresenter.ShowAsync"/>。</param>
    public static Task<MessageBoxResult?> ShowAsync(string message, IVirtualView? owner = null)
    {
        if (message is null) return Task.FromResult<MessageBoxResult?>(null);

        // ★ 构造刻意留在 async 方法之外：这样"应用没 Build / 该桥没登记 IMessageBox"
        //   这两个配置错误是同步抛出的（带根因），而不是被包进一条 faulted Task。
        var box = new MessageBox { Message = message };

        return ShowAndReleaseAsync(box, owner);
    }

    /// <summary>
    /// 呈现一次然后释放那个临时对象。与 <see cref="ShowAsync(string, IVirtualView?)"/> 配对，
    /// 不对外公开 —— 调用方手里没有可释放的对象。
    ///
    /// <para>
    /// <b>释放必须在 <c>await</c> 之后</b>：原生对话框在 <c>Task</c> 完成时已经关闭，
    /// 此时断开 Handler 才是安全的。这就是<a href="#ShowAsync(string, IVirtualView?)">静态糖</a>
    /// 要解决的那个坑 —— 调用方若自己写 <c>using var box = ...; return box.ShowAsync(o);</c>
    /// 会在 <c>Task</c> 完成<b>之前</b>就释放掉。
    /// </para>
    ///
    /// <para>
    /// <c>ConfigureAwait(true)</c> 是<b>显式</b>写的（与 <c>MxuiDispatcherBase</c> 同一姿态）：
    /// 释放要在调用方原来的线程上做，而各平台的原生对象普遍有线程亲和。
    /// </para>
    /// </summary>
    private static async Task<MessageBoxResult?> ShowAndReleaseAsync(MessageBox box, IVirtualView? owner)
    {
        try
        {
            return await box.ShowAsync(owner).ConfigureAwait(true);
        }
        finally
        {
            box.Dispose();
        }
    }

    /// <summary>
    /// 本对象不持有平台侧的资源句柄 —— 原生对话框对象归桥的
    /// <c>PlatformView&lt;T&gt;</c> 所有，随 <c>DisconnectHandler</c> 一同释放，
    /// 所以这里无需额外收尾（与 <see cref="OpenFileDialog"/> 一致）。
    /// </summary>
    protected override void OnDispose(bool disposing) { }
}
