namespace MicroSugar.Mxui.Android;

/// <summary>
/// 一个已经"定好文案与语义"的按钮槽位。
///
/// <para>
/// <b>文案与结果刻意绑在同一个类型里</b>（与 macOS 的 <c>MessageBoxButtonSlot</c> 同款）：
/// 指派过程中"哪个语义去哪个原生槽位"和"那个槽位写什么字"是<b>同一件事</b>，
/// 拆成两个平行数组就会给"改了一处忘另一处"留口子，而那种错<b>不抛不报错</b>，
/// 只表现为"点了是，回来却是否"。
/// </para>
/// </summary>
internal readonly struct MessageBoxButtonSlot
{
    internal MessageBoxButtonSlot(string text, MessageBoxResult result)
    {
        Text = text;
        Result = result;
    }

    /// <summary>按钮上写的字（已经过兜底归一，非空）。</summary>
    internal string Text { get; }

    /// <summary>这个按钮被按下时应当回报的契约结果。</summary>
    internal MessageBoxResult Result { get; }
}

/// <summary>
/// <b>「按钮组合 + 四个文案」→「Android 三个原生按钮槽位各放什么」的指派表</b>，
/// 以及反查（原生按钮 id → 契约结果）。
///
/// <para>
/// <b>为什么它单独成一个类型</b>（而不是塞进 Handler 的私有方法）：本桥有两处
/// "<b>错了不会抛、也不会报错</b>"的逻辑，只能靠断言钉住：
/// </para>
/// <list type="number">
/// <item><b>语义 → 槽位的指派</b>：把「否」放进 Positive 会得到一个"两个确定"的对话框
/// —— 编译得过、运行也不抛，用户点了才发现。</item>
/// <item><b>三个原生按钮 id 是负数</b>（<c>-1</c> / <c>-2</c> / <c>-3</c>，见下）。
/// 按 <c>0/1/2</c> 去比会<b>永远匹配不上</b>，于是每次点击都落到"认不出的 id"那条路。</item>
/// </list>
///
/// <para>
/// 它<b>只碰 BCL 与 Core 类型</b>（不引用任何 <c>Android.*</c>）⇒
/// 没有 Android 运行时的机器上也能跑单元测试 —— 这是本工程"把最危险的逻辑抽成纯函数"
/// 那条口径的又一次应用（GTK4 的 <c>MessageBoxButtonLayout</c>、
/// GTK3 的 <c>MessageBoxButtonPlan</c>、Wasm 的 <c>MessageBoxCallPlan</c>、
/// iOS 的 <c>MessageBoxActionPlan</c>、macOS 的 <c>MessageBoxButtonOrder</c> 同款）。
/// </para>
///
/// <para>
/// <b>★ 名字为什么与前五个都不同</b>：本平台要算的不是"顺序"也不是"索引"，
/// 而是"<b>哪个语义指派给哪个原生槽位</b>"（Positive / Negative / Neutral 是三个
/// <b>有名字的</b>槽位，不是三个位置），所以叫 Assignment。
/// 各桥的名字刻意不同，别互相抄。
/// </para>
///
/// <para>
/// <b>★ 三个原生 id 为什么是写死的字面量</b>：它们本来是
/// <c>Android.Content.DialogInterface.ButtonPositive</c> 等常量，但<b>引用它们就得把
/// <c>Android.Content</c> 拖进本文件</b>，而那样一来本文件就不能在纯 <c>net10.0</c>
/// 测试工程里编译了（会连带要求 Android 的目标框架）。
/// ⇒ 折中：这里写字面量，<b>由测试从 <c>Mono.Android.dll</c> 参考程序集读元数据把
/// 它们钉住</b>（见 <c>Source/Tests/Android.ContractTests</c>）——
/// 常量变了测试就红，而不是静默错位。
/// </para>
/// </summary>
internal readonly struct MessageBoxButtonAssignment
{
    // ★ 这三个值**不是** 0/1/2。Android 的约定是负数，而且每个都有别名
    // （ButtonPositive = Button1 = -1、ButtonNegative = Button2 = -2、ButtonNeutral = Button3 = -3）。
    // ⚠️ 按 0/1/2 传进 SetButton 或拿来比 Which，**编译得过、也不抛**，
    // 结果是"按钮点了没反应"或"每次都是 None"。这就是本文件存在的理由。

    /// <summary><c>DialogInterface.ButtonPositive</c> 的值。</summary>
    internal const int PositiveId = -1;

    /// <summary><c>DialogInterface.ButtonNegative</c> 的值。</summary>
    internal const int NegativeId = -2;

    /// <summary><c>DialogInterface.ButtonNeutral</c> 的值。</summary>
    internal const int NeutralId = -3;

    /// <summary>「确定」的兜底文案（与其余各桥同一组，框架仍无本地化机制）。</summary>
    private static string FallbackOk => Localization.ControlTextResources.GetForCurrentApplication("Common.Ok","确定");

    /// <summary>「取消」的兜底文案。</summary>
    private static string FallbackCancel => Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel","取消");

    /// <summary>「是」的兜底文案。</summary>
    private static string FallbackYes => Localization.ControlTextResources.GetForCurrentApplication("Common.Yes","是");

    /// <summary>「否」的兜底文案。</summary>
    private static string FallbackNo => Localization.ControlTextResources.GetForCurrentApplication("Common.No","否");

    private readonly MessageBoxButtonSlot? _positive;
    private readonly MessageBoxButtonSlot? _negative;
    private readonly MessageBoxButtonSlot? _neutral;

    private MessageBoxButtonAssignment(
        MessageBoxButtonSlot? positive,
        MessageBoxButtonSlot? negative,
        MessageBoxButtonSlot? neutral)
    {
        _positive = positive;
        _negative = negative;
        _neutral = neutral;
    }

    /// <summary>Positive 槽（"肯定"那一侧）。<c>null</c> = 本组合不用这个槽位。</summary>
    internal MessageBoxButtonSlot? Positive => _positive;

    /// <summary>Negative 槽（"否定 / 取消"那一侧）。</summary>
    internal MessageBoxButtonSlot? Negative => _negative;

    /// <summary>Neutral 槽（既非肯定也非否定，只有三键组合才用得上）。</summary>
    internal MessageBoxButtonSlot? Neutral => _neutral;

    /// <summary>
    /// 至少有一个槽位有按钮。
    /// <b>一个都没有就不该弹</b> —— Android 上弹一个没有按钮的对话框，用户只能靠返回键关掉，
    /// 而那会走"没走按钮路径"那条路（见 Handler）。所以 Handler 拿它当"这次呈现起不来"的判据。
    /// </summary>
    internal bool HasAny => _positive is not null || _negative is not null || _neutral is not null;

    /// <summary>
    /// 按契约的按钮组合算出三个槽位的指派。
    ///
    /// <para>
    /// <b>语义 → 槽位的对应</b>：
    /// </para>
    /// <list type="table">
    /// <item><term><c>Ok</c></term><description>Positive = 确定</description></item>
    /// <item><term><c>OkCancel</c></term><description>Positive = 确定、Negative = 取消</description></item>
    /// <item><term><c>YesNo</c></term><description>Positive = 是、Negative = 否</description></item>
    /// <item><term><c>YesNoCancel</c></term><description>Positive = 是、Negative = 否、Neutral = 取消</description></item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>三键组合里"取消"落在 Neutral 而不是 Negative</b>，这不是笔误：
    /// Negative 是 Android 给"否定回答"（否）的槽位，Neutral 才是"不想表态"（取消）的。
    /// 两者的<b>回报值都由本类型的反查表决定</b>，所以放错也不会"串味"到别的结果上 ——
    /// 但观感会错（Android 会把 Negative 排在 Positive 左边、Neutral 在最左），
    /// 所以这一格由测试逐格钉住。
    /// </para>
    ///
    /// <para>
    /// <b>降级与归一</b>（与其余七桥同一口径）：
    /// 组合值越界 → 降级成单键「确定」；文案为 <c>null</c> <b>或空串</b> → 用兜底
    /// （空串必须归一，理由见 <see cref="IMessageBox"/> 的类注释）；
    /// <b>纯空白不归一</b>（那是调用方明确写下的内容）。
    /// </para>
    /// </summary>
    internal static MessageBoxButtonAssignment Create(IMessageBox box)
    {
        // 越界的组合值降级成单键「确定」—— 不去猜"调用方大概想要三键"。
        var kind = box.Buttons is MessageBoxButtons.OkCancel
                or MessageBoxButtons.YesNo
                or MessageBoxButtons.YesNoCancel
            ? box.Buttons
            : MessageBoxButtons.Ok;

        var ok = Pick(box.OkText, FallbackOk);
        var cancel = Pick(box.CancelText, FallbackCancel);
        var yes = Pick(box.YesText, FallbackYes);
        var no = Pick(box.NoText, FallbackNo);

        return kind switch
        {
            MessageBoxButtons.OkCancel => new MessageBoxButtonAssignment(
                new MessageBoxButtonSlot(ok, MessageBoxResult.Ok),
                new MessageBoxButtonSlot(cancel, MessageBoxResult.Cancel),
                null),

            MessageBoxButtons.YesNo => new MessageBoxButtonAssignment(
                new MessageBoxButtonSlot(yes, MessageBoxResult.Yes),
                new MessageBoxButtonSlot(no, MessageBoxResult.No),
                null),

            MessageBoxButtons.YesNoCancel => new MessageBoxButtonAssignment(
                new MessageBoxButtonSlot(yes, MessageBoxResult.Yes),
                new MessageBoxButtonSlot(no, MessageBoxResult.No),
                new MessageBoxButtonSlot(cancel, MessageBoxResult.Cancel)),

            // Ok（含所有越界降级）—— 只有 Positive 一个槽位。
            _ => new MessageBoxButtonAssignment(
                new MessageBoxButtonSlot(ok, MessageBoxResult.Ok),
                null,
                null),
        };
    }

    /// <summary>
    /// 反查：原生按钮 id → 契约结果。
    ///
    /// <para>
    /// <b>认不出的 id 一律 <see cref="MessageBoxResult.None"/></b>。
    /// 这里有一条真实来源：<c>DismissEvent</c> / <c>CancelEvent</c> 那条路
    /// （用户按了返回键、或点了对话框外部）<b>根本不经过按钮</b>，
    /// 它没有 id 可传 —— Handler 那边直接报 <c>None</c>。
    /// 而万一有个 id 落到这里却没匹配上，报 <c>None</c> 也是唯一诚实的答案：
    /// "对话框消失了，但没有任何按钮的语义与之对应"。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>反过来不许做</b>：不能拿按钮上的字去反推用户点了哪个 ——
    /// 文案是本地化的、可被调用方任意改写的。
    /// 所以本函数<b>只认 id</b>，一个字都不看。
    /// </para>
    /// </summary>
    internal MessageBoxResult ResultAt(int nativeId) => nativeId switch
    {
        PositiveId => _positive?.Result ?? MessageBoxResult.None,
        NegativeId => _negative?.Result ?? MessageBoxResult.None,
        NeutralId => _neutral?.Result ?? MessageBoxResult.None,
        _ => MessageBoxResult.None,
    };

    /// <summary>
    /// 文案归一：<c>null</c> <b>与空串</b>都用兜底，纯空白原样保留。
    /// （与其余七桥逐字同一口径。）
    /// </summary>
    private static string Pick(string? text, string fallback)
        => string.IsNullOrEmpty(text) ? fallback : text;
}
