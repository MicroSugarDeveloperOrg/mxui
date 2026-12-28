namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// 把契约的按钮配置（<see cref="IMessageBox.Buttons"/> + 四个文案属性 +
/// <see cref="IMessageBox.DefaultResult"/>）翻成 <c>Gtk.AlertDialog</c> 要的三件东西 ——
/// <b>按钮文案数组</b> / <b>取消按钮索引</b> / <b>默认按钮索引</b> ——
/// 并负责回来那一步（<b>按钮索引 → <see cref="MessageBoxResult"/></b>）。
///
/// <para>
/// <b>★ 为什么单独成一个类型，而不是写成 Handler 里的私有方法</b>：
/// 这是本桥<b>最容易错、而且错了不报错</b>的地方——
/// 索引错一位，GTK 不会抛异常、不会给警告，只会<b>返回另一个按钮的索引</b>，
/// 表现成"点了取消却报确定"。所以要让它能<b>脱离 GTK 运行时被单元测试</b>：
/// 本类型的全部成员只碰 BCL 类型（<c>string[]</c> / <c>int</c>）与契约枚举，
/// <b>不出现任何 <c>Gtk.*</c> 类型</b> —— 于是测试工程在没有 GTK 原生库的机器上
/// 也能把 4 组 × 5 档默认按钮的对应表逐格断言一遍。
/// </para>
///
/// <para>
/// ⚠️ <b>因此不许往这里加任何需要 <c>Gtk.*</c> 类型的成员</b>（哪怕只是参数类型）：
/// 那会把"能脱机测试"这条性质毁掉，而它正是本类型存在的理由。
/// Handler 那一侧负责把这里算出的三个值写进 <c>Gtk.AlertDialog</c>。
/// </para>
///
/// <para>
/// <b>为什么"取消索引"和"默认索引"要分开算</b>：在 GTK4 上它们是<b>两个独立的原生属性</b>，
/// 而且语义比名字窄 —— <c>cancel-button</c> 管的是"<b>按 Esc 时算点了哪个按钮</b>"，
/// <c>default-button</c> 管的是"<b>按回车时算点了哪个按钮</b>"。
/// 两者都可以是 <c>-1</c>，含义见
/// <see cref="NoButton"/>。
/// </para>
/// </summary>
internal readonly struct MessageBoxButtonLayout
{
    /// <summary>
    /// "这个槽位没有按钮"。GTK4 的两个索引属性都以 <c>-1</c> 为默认值，
    /// 而且 <c>-1</c> 各自有明确含义：
    /// <list type="bullet">
    /// <item><c>cancel-button = -1</c> ⇒ 按 Esc <b>不算点了任何按钮</b>，
    /// GTK 会以 <c>GTK_DIALOG_ERROR_DISMISSED</c> 收场 —— 这正是契约要的
    /// <see cref="MessageBoxResult.None"/>（见 <see cref="GtkDialogError"/>）。</item>
    /// <item><c>default-button = -1</c> ⇒ 按回车<b>什么都不做</b>，
    /// 而这恰好就是 GTK 的默认值 ⇒ 契约的"<c>DefaultResult = None</c>（不干预）"
    /// 在本平台有一个<b>如实的</b>表达，不需要像 WinForms 那样落成"第一个按钮"。</item>
    /// </list>
    /// </summary>
    internal const int NoButton = -1;

    // —— 兜底文案：与 WinUI / WinForms 两桥逐字相同 ——
    //
    // ⚠️ 它们解决的是"应用**能不能改**文案"，**不是**"框架自己会不会说八国语言"。
    //    本地化缺口仍然存在。
    private static string FallbackOk => Localization.ControlTextResources.GetForCurrentApplication("Common.Ok","确定");
    private static string FallbackCancel => Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel","取消");
    private static string FallbackYes => Localization.ControlTextResources.GetForCurrentApplication("Common.Yes","是");
    private static string FallbackNo => Localization.ControlTextResources.GetForCurrentApplication("Common.No","否");

    /// <summary>按钮文案，顺序即 GTK 的按钮索引顺序（0 基）。</summary>
    internal string[] Labels { get; }

    /// <summary>
    /// 按 Esc 时算点了哪个按钮；<see cref="NoButton"/> = 按 Esc 不产生按钮结果
    /// （GTK 会以"被关掉"收场，桥翻成 <see cref="MessageBoxResult.None"/>）。
    /// </summary>
    internal int CancelIndex { get; }

    /// <summary>按回车时算点了哪个按钮；<see cref="NoButton"/> = 不干预（平台默认）。</summary>
    internal int DefaultIndex { get; }

    /// <summary>
    /// 已经<b>归一过</b>的按钮组合。<see cref="Translate"/> 靠它知道"索引 1 是取消还是否"——
    /// 同一个索引在不同组合下是<b>不同语义</b>，这一点与 WinForms 桥
    /// <c>ResolveDefaultButton</c> 里那条"必须分开写"是同一个坑。
    /// 枚举将来若加了值，这里存的是归一后的 <see cref="MessageBoxButtons.Ok"/>（见 <see cref="Create"/>）。
    /// </summary>
    private readonly MessageBoxButtons _kind;

    private MessageBoxButtonLayout(string[] labels, int cancelIndex, int defaultIndex, MessageBoxButtons kind)
    {
        Labels = labels;
        CancelIndex = cancelIndex;
        DefaultIndex = defaultIndex;
        _kind = kind;
    }

    /// <summary>
    /// 从契约对象算出三个值。<b>纯函数</b>：只读虚拟视图的属性，不碰原生对象、不碰线程。
    ///
    /// <para>
    /// <b>槽位表</b>（由 <see cref="IMessageBox.Buttons"/> 唯一决定，与文案内容无关）：
    /// </para>
    /// <list type="table">
    /// <item><term><c>Ok</c></term><description>[确定]，取消索引 -1</description></item>
    /// <item><term><c>OkCancel</c></term><description>[确定, 取消]，取消索引 1</description></item>
    /// <item><term><c>YesNo</c></term><description>[是, 否]，取消索引 -1</description></item>
    /// <item><term><c>YesNoCancel</c></term><description>[是, 否, 取消]，取消索引 2</description></item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>只读本组用得到的文案属性</b>（对七桥的统一要求）：
    /// <c>Ok</c> 只读 <c>OkText</c>，<c>YesNo</c> 只读 <c>YesText</c> / <c>NoText</c>，
    /// 以此类推。<b>没被用到的文案不参与</b> —— 不是因为省事，而是因为
    /// "按钮组合由 <see cref="IMessageBox.Buttons"/> 唯一决定"这条契约要求
    /// 文案<b>不能</b>反过来影响出现了哪几个按钮。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b><c>null</c> 与空串都归一成兜底</b>：
    /// 空串在 WinUI 上是"隐藏这个按钮"，原样透传会得到一个与 <c>Buttons</c> 矛盾的对话框。
    /// GTK4 本身对空串没意见（只会画一个空按钮），但八桥统一按同一条规矩办 ——
    /// 一处例外迟早会被当成"另一处是不是也这样"。
    /// </para>
    /// </summary>
    internal static MessageBoxButtonLayout Create(IMessageBox box)
    {
        // 先归一组合：枚举将来若加了值，"没覆盖到"不该变成崩溃或空数组，
        // 按最保守的一组（一个确定键）降级。Translate 也按这个归一后的值判，
        // 两边才不会出现"布局是一键、翻回来却是三键"的错位。
        var kind = box.Buttons is MessageBoxButtons.OkCancel
                or MessageBoxButtons.YesNo
                or MessageBoxButtons.YesNoCancel
            ? box.Buttons
            : MessageBoxButtons.Ok;

        var ok = Pick(box.OkText, FallbackOk);
        var cancel = Pick(box.CancelText, FallbackCancel);
        var yes = Pick(box.YesText, FallbackYes);
        var no = Pick(box.NoText, FallbackNo);

        var labels = kind switch
        {
            MessageBoxButtons.OkCancel => new[] { ok, cancel },
            MessageBoxButtons.YesNo => new[] { yes, no },
            MessageBoxButtons.YesNoCancel => new[] { yes, no, cancel },
            _ => new[] { ok },
        };

        return new MessageBoxButtonLayout(labels, ResolveCancelIndex(kind), ResolveDefaultIndex(box, kind), kind);
    }

    /// <summary>
    /// 原生返回的按钮索引 → 契约结果。落在有效索引之外的给
    /// <see cref="MessageBoxResult.None"/>（"对话框消失但没有按钮语义"），
    /// <b>不硬塞一个近似值</b> —— 与 WinForms 桥 <c>Translate</c> 的兜底姿态一致。
    ///
    /// <para>
    /// ⚠️ <b>绝不拿按钮上的文案反推</b>：文案是本地化的、
    /// 可被调用方任意改写的，只有 <see cref="_kind"/> + 索引是可靠信息。
    /// </para>
    /// </summary>
    internal MessageBoxResult Translate(int index) => _kind switch
    {
        MessageBoxButtons.Ok => index == 0 ? MessageBoxResult.Ok : MessageBoxResult.None,

        MessageBoxButtons.OkCancel => index switch
        {
            0 => MessageBoxResult.Ok,
            1 => MessageBoxResult.Cancel,
            _ => MessageBoxResult.None,
        },

        MessageBoxButtons.YesNo => index switch
        {
            0 => MessageBoxResult.Yes,
            1 => MessageBoxResult.No,
            _ => MessageBoxResult.None,
        },

        // YesNoCancel：0 是、1 否、2 取消。三个槽位一一对应（本平台四档全 ✅）。
        MessageBoxButtons.YesNoCancel => index switch
        {
            0 => MessageBoxResult.Yes,
            1 => MessageBoxResult.No,
            2 => MessageBoxResult.Cancel,
            _ => MessageBoxResult.None,
        },

        _ => MessageBoxResult.None,
    };

    /// <summary>
    /// 取消按钮槽位 —— 也就是"<b>按 Esc 时算点了哪个按钮</b>"。
    ///
    /// <para>
    /// ⚠️ <b>只有含「取消」键的两组才给索引</b>：<c>Ok</c> 与 <c>YesNo</c> 上给
    /// <see cref="NoButton"/>，于是按 Esc 会走到 GTK 的"被关掉"那条路，
    /// 桥如实报 <see cref="MessageBoxResult.None"/>。
    /// <b>不许</b>为了"让 Esc 有个结果"就把 Esc 指到「确定」或「否」上 ——
    /// 那是在编造用户没做的选择（这与 WinForms 桥"分不出 Esc 与取消"的
    /// <b>如实降级</b>是同一个原则的两面：那边是分不出所以合并，这边是分得出所以必须分开）。
    /// </para>
    /// </summary>
    private static int ResolveCancelIndex(MessageBoxButtons kind) => kind switch
    {
        MessageBoxButtons.OkCancel => 1,
        MessageBoxButtons.YesNoCancel => 2,
        _ => NoButton,
    };

    /// <summary>
    /// 默认按钮槽位（按回车时算点了哪个按钮）。
    ///
    /// <para>
    /// <b>只接受与当前 <see cref="IMessageBox.Buttons"/> 相符的取值</b>（契约上写着这条要求）：
    /// 不相符时<b>静默退回平台默认</b>，而不是抛 —— 契约接口"绝不抛"的硬约束在这里同样成立。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"（<see cref="MessageBoxResult.None"/>）在本平台有一个如实的表达</b>：
    /// <see cref="NoButton"/>，也就是 GTK 自己的默认值（按回车什么都不做）。
    /// 这是本桥与 WinForms 的一处差别 —— 那边 Win32 没有"我不指定"这一档，
    /// 只能落成 <c>Button1</c>。WinUI 的 <c>ContentDialogButton.None</c> 是同一档。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>槽位在不同组合下语义不同，必须分开判</b>：索引 1 在 <c>OkCancel</c> 下是「取消」、
    /// 在 <c>YesNo</c> / <c>YesNoCancel</c> 下是「否」。合成一个条件就会让
    /// <c>OkCancel</c> 的「否」也命中（而那一组根本没有「否」）——
    /// 与 WinForms 桥 <c>ResolveDefaultButton</c> 记的是同一个坑。
    /// </para>
    /// </summary>
    private static int ResolveDefaultIndex(IMessageBox box, MessageBoxButtons kind)
    {
        var wanted = box.DefaultResult;

        // 主槽位（索引 0）：四组都有，Ok / OkCancel 下是「确定」，另两组是「是」。
        var primary = kind is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel
            ? MessageBoxResult.Ok
            : MessageBoxResult.Yes;

        if (wanted == primary) return 0;

        // 次槽位（索引 1）：OkCancel 下是「取消」，YesNo / YesNoCancel 下是「否」。
        // ⚠️ 这两种情况必须分开写，理由见上面的注释。
        if (kind == MessageBoxButtons.OkCancel && wanted == MessageBoxResult.Cancel) return 1;
        if (kind is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel && wanted == MessageBoxResult.No) return 1;

        // 第三槽位（索引 2 = 取消）：只有 YesNoCancel 有。
        if (kind == MessageBoxButtons.YesNoCancel && wanted == MessageBoxResult.Cancel) return 2;

        // 包括 DefaultResult == None（= 不干预，正是本平台的默认值），
        // 以及"与按钮集合不符"的各种组合（契约要求静默按平台默认处理）。
        return NoButton;
    }

    /// <summary>
    /// 调用方给的文案优先，<c>null</c> / 空串都退回兜底。
    /// <b>与 WinUI 桥的 <c>Pick</c> 逐字同款</b>（那里的空串是"隐藏按钮"，所以这条规矩是硬要求）。
    /// </summary>
    private static string Pick(string? text, string fallback)
        => string.IsNullOrEmpty(text) ? fallback : text;
}
