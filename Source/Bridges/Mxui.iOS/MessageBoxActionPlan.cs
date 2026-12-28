namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 一个按钮槽：<b>文案 + 它代表的结果 + 两个 iOS 特有的属性</b>。
///
/// <para>
/// <see cref="IsCancelStyle"/> 与 <see cref="IsDefault"/> 之所以放在这里（而不是让 Handler
/// 拿到槽之后自己算），是因为它们是<b>纯规则</b>：一个由 <see cref="MessageBoxResult"/> 决定，
/// 一个由 <see cref="IMessageBox.DefaultResult"/> 决定 —— 两者都与 UIKit 无关，
/// 所以可以脱离 iOS 运行时被逐格断言（见 <see cref="MessageBoxActionPlan"/> 的说明）。
/// </para>
/// </summary>
internal readonly struct MessageBoxActionSlot
{
    internal MessageBoxActionSlot(string text, MessageBoxResult result, bool isCancelStyle, bool isDefault)
    {
        Text = text;
        Result = result;
        IsCancelStyle = isCancelStyle;
        IsDefault = isDefault;
    }

    /// <summary>按钮上的文案（已归一，绝不是 <c>null</c> 或空串）。</summary>
    internal string Text { get; }

    /// <summary>点这个按钮要回报的结果。</summary>
    internal MessageBoxResult Result { get; }

    /// <summary>要不要用 <c>UIAlertActionStyle.Cancel</c>（决定 iOS 把它挪到最下面）。</summary>
    internal bool IsCancelStyle { get; }

    /// <summary>要不要把它设成 <c>UIAlertController.PreferredAction</c>（"回车键"落在这里）。</summary>
    internal bool IsDefault { get; }
}

/// <summary>
/// 把契约的按钮配置翻成 <b>iOS 的动作序列</b>：<c>Buttons</c> + 四个 <c>*Text</c> +
/// <c>DefaultResult</c> → 有序的 <see cref="MessageBoxActionSlot"/> 数组。
///
/// <para>
/// <b>★ 它为什么单独成一个类型</b>（而不是塞进 Handler 的私有方法）：这段逻辑错了
/// <b>不抛、不报错</b>，只表现为"点了取消却报了否"或"某个按钮上写着别的按钮的字"，
/// 只能靠眼睛看。抽成只碰 BCL 与 Core 类型的纯函数之后，
/// 可以在<b>没有 Apple 运行时的机器上</b>把四组按钮逐格钉住（本机就是 Windows）。
/// 这与 GTK4 的 <c>MessageBoxButtonLayout</c>、GTK3 的 <c>MessageBoxButtonPlan</c> 是同一个姿态。
/// </para>
///
/// <para>
/// ⚠️ <b>三个类型刻意不同名，别互相照抄</b>：
/// GTK4 要算的是<b>索引</b>（同一索引在不同组合下语义不同）、
/// GTK3 要算的是 <b>response id</b>（语义全局唯一，一张平表就够）、
/// 而本桥要算的是 <b>"往 <c>AddAction</c> 里按什么顺序放哪些动作"</b>
/// （多出"取消样式"与"默认动作"两个 iOS 独有的标记）。
/// 同名会让人以为能互相复制。
/// </para>
///
/// <para>
/// <b>顺序</b>：按契约的槽位顺序 —— Primary、Secondary、Close。
/// iOS 会把 <c>Cancel</c> 样式的动作<b>自动挪到最下面</b>，所以"取消排在最后"这件事
/// 两头都成立，不必我们手工调整顺序。
/// </para>
///
/// <para>
/// ⚠️ <b>只读本组用得到的文案属性</b>（对七桥的统一要求）：
/// <c>Ok</c> 只读 <c>OkText</c>，<c>YesNo</c> 只读 <c>YesText</c> / <c>NoText</c>，以此类推。
/// 不是省事 —— 是"按钮组合由 <see cref="IMessageBox.Buttons"/> 唯一决定"这条契约要求
/// 文案<b>不能</b>反过来影响出现了哪几个按钮。
/// </para>
///
/// <para>
/// ⚠️ <b><c>null</c> 与空串都归一成兜底</b>。
/// 本桥是 <c>net10.0-ios</c>，BCL 带可空标注，所以这里能直接用
/// <c>string.IsNullOrEmpty</c>；GTK3 桥是 <c>netstandard2.0</c>，
/// 同样的写法在那里会报 <c>CS8603</c> —— <b>同一个写法、两个 TFM、不同判决</b>，别跨桥照抄。
/// </para>
/// </summary>
internal readonly struct MessageBoxActionPlan
{
    private MessageBoxActionPlan(MessageBoxActionSlot[] slots) => Slots = slots;

    /// <summary>按"要加到 <c>UIAlertController</c> 里的顺序"排好的动作槽。</summary>
    internal MessageBoxActionSlot[] Slots { get; }

    // ⚠️ 四个兜底文案与其余各桥逐字相同（GTK3 桥同名常量）。
    // 它们解决的是"应用**能不能改**文案"，**不是**"框架自己会不会说八国语言" ——
    // 本地化仍未覆盖。
    private static string FallbackOk => Localization.ControlTextResources.GetForCurrentApplication("Common.Ok","确定");
    private static string FallbackCancel => Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel","取消");
    private static string FallbackYes => Localization.ControlTextResources.GetForCurrentApplication("Common.Yes","是");
    private static string FallbackNo => Localization.ControlTextResources.GetForCurrentApplication("Common.No","否");

    /// <summary>
    /// 造一份动作计划。四组按钮逐格对应槽位表：
    /// <c>Ok</c> → [确定]、<c>OkCancel</c> → [确定, 取消]、
    /// <c>YesNo</c> → [是, 否]、<c>YesNoCancel</c> → [是, 否, 取消]。
    ///
    /// <para>
    /// <b>四档全 ✅，没有降级</b>（本平台的按钮数上限是"任意"，靠 <c>AddAction</c> 逐个加）
    /// —— 这是本桥比 Wasm 省事的地方（那边 `confirm` 只有两键，
    /// <c>YesNoCancel</c> 被拍板降级成 <c>YesNo</c>）。
    /// </para>
    /// </summary>
    internal static MessageBoxActionPlan Create(IMessageBox box)
    {
        // 先归一组合：枚举将来若加了值，"没覆盖到"不该变成崩溃或空数组，
        // 按最保守的一组（一个确定键）降级（与 GTK3 / Wasm 两桥同款兜底）。
        var kind = box.Buttons is MessageBoxButtons.OkCancel
                or MessageBoxButtons.YesNo
                or MessageBoxButtons.YesNoCancel
            ? box.Buttons
            : MessageBoxButtons.Ok;

        var ok = Pick(box.OkText, FallbackOk);
        var cancel = Pick(box.CancelText, FallbackCancel);
        var yes = Pick(box.YesText, FallbackYes);
        var no = Pick(box.NoText, FallbackNo);

        var slots = kind switch
        {
            MessageBoxButtons.OkCancel => new[]
            {
                Slot(ok, MessageBoxResult.Ok, box.DefaultResult),
                Slot(cancel, MessageBoxResult.Cancel, box.DefaultResult),
            },
            MessageBoxButtons.YesNo => new[]
            {
                Slot(yes, MessageBoxResult.Yes, box.DefaultResult),
                Slot(no, MessageBoxResult.No, box.DefaultResult),
            },
            MessageBoxButtons.YesNoCancel => new[]
            {
                Slot(yes, MessageBoxResult.Yes, box.DefaultResult),
                Slot(no, MessageBoxResult.No, box.DefaultResult),
                Slot(cancel, MessageBoxResult.Cancel, box.DefaultResult),
            },
            _ => new[] { Slot(ok, MessageBoxResult.Ok, box.DefaultResult) },
        };

        return new MessageBoxActionPlan(slots);
    }

    /// <summary>
    /// 造一个槽。<b>取消样式</b>由结果本身唯一决定（只有 <see cref="MessageBoxResult.Cancel"/>
    /// 用 <c>UIAlertActionStyle.Cancel</c>）。
    ///
    /// <para>
    /// ⚠️ <b>为什么 <see cref="MessageBoxResult.No"/> 不用 <c>Destructive</c></b>：
    /// 那是"这个操作会删东西"的<b>应用层语义</b>，而我们不知道调用方的上下文
    /// —— 一律 <c>Default</c>。
    /// </para>
    /// </summary>
    private static MessageBoxActionSlot Slot(string text, MessageBoxResult result, MessageBoxResult defaultResult)
    {
        var isCancelStyle = result == MessageBoxResult.Cancel;

        // ★ 取消槽永远不做 preferredAction（理由见 IsDefaultOf）。
        return new MessageBoxActionSlot(text, result, isCancelStyle, IsDefaultOf(result, defaultResult, isCancelStyle));
    }

    /// <summary>
    /// 这个槽要不要当 <c>UIAlertController.PreferredAction</c>。
    ///
    /// <para>
    /// <b>两条规则</b>：
    /// </para>
    /// <list type="number">
    /// <item><c>DefaultResult</c> 是 <see cref="MessageBoxResult.None"/>（"不干预"）或
    /// 压根不在本组里（例如 <c>Buttons = Ok</c> 却把默认结果设成 <c>No</c>）→
    /// <b>一个都不设</b>，由系统决定。这与 GTK4 的 <c>default-button = -1</c>、
    /// WinUI 的 <c>ContentDialogButton.None</c> 是同一档"不干预"。
    /// </item>
    /// <item><b>★ 取消槽例外：即使 <c>DefaultResult = Cancel</c> 也不设。</b>
    /// <c>preferredAction</c> 的语义是"<b>接收回车键</b>的动作"（Apple 的 API 名与
    /// <c>UIAlertActionStyle.Cancel</c> 这个专有样式的存在都指向"默认动作 ≠ 取消动作"）；
    /// 把取消设成它，等于让用户按回车<b>取消</b>，与平台惯例相悖。
    /// ⇒ 本平台<b>无法表达"回车落到取消上"</b>，如实降级成"不干预"。
    /// 这一条列为待验收项：真机上 <c>DefaultResult = Cancel</c> 时回车到底发生什么。
    /// </item>
    /// </list>
    /// </summary>
    private static bool IsDefaultOf(MessageBoxResult result, MessageBoxResult defaultResult, bool isCancelStyle)
    {
        if (defaultResult == MessageBoxResult.None) return false;
        if (result != defaultResult) return false;
        if (isCancelStyle) return false;
        return true;
    }

    /// <summary>
    /// <c>null</c> 与<b>空串</b>都归一成兜底。<b>纯空白不归一</b>
    /// （<c>"   "</c> 是调用方明确写下的文案，八桥同一条口径）。
    /// </summary>
    private static string Pick(string? text, string fallback) =>
        string.IsNullOrEmpty(text) ? fallback : text;
}
