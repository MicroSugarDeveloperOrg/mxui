namespace MicroSugar.Mxui.GTK;

/// <summary>
/// 把契约的按钮配置（<see cref="IMessageBox.Buttons"/> + 四个文案属性 +
/// <see cref="IMessageBox.DefaultResult"/>）翻成 GTK3 要的三件东西 ——
/// <b>每个按钮的文案</b> / <b>每个按钮的 response id</b> / <b>默认按钮的 response id</b> ——
/// 并负责回来那一步（<b>response id → <see cref="MessageBoxResult"/></b>）。
///
/// <para>
/// <b>★ 为什么单独成一个类型，而不是写成 Handler 里的私有方法</b>：
/// 这是本桥<b>最容易错、而且错了不报错</b>的地方 —— 把某个 response id 挂到错误的按钮上
/// （例如「是」挂成 <c>ResponseNo</c>），GTK 不会抛异常、不会给警告，
/// 只会<b>在用户点「是」的时候回报「否」</b>。所以要让它能<b>脱离 GTK 运行时被单元测试</b>：
/// 本类型的全部成员只碰 BCL 类型（<c>string[]</c> / <c>int</c>）与契约枚举，
/// <b>不出现任何 <c>Gtk.*</c> 类型</b>。
/// </para>
///
/// <para>
/// ⚠️ <b>因此不许往这里加任何需要 <c>Gtk.*</c> 类型的成员</b>（哪怕只是参数类型）：
/// 那会把"能脱机测试"这条性质毁掉，而它正是本类型存在的理由。
/// Handler 那一侧负责把这里算出的 id 写进 <c>Gtk.Dialog</c>。
/// </para>
///
/// <para>
/// <b>与 GTK4 桥的 <c>MessageBoxButtonLayout</c> 是同一档东西但不是同一个类型</b>，
/// 所以刻意不同名：GTK4 的按钮是"<c>string[]</c> + 两个<b>索引</b>"，
/// 而 GTK3 是"<c>AddButton(text, response)</c> 一对一对地加"——
/// 那边要算的是<b>索引</b>，这边要算的是<b>response id</b>。
/// 两边唯一的共同点是"文案数组必须与语义数组平行"这条不变量。
/// </para>
/// </summary>
internal readonly struct MessageBoxButtonPlan
{
    // ==================== response id ====================
    //
    // ⚠️ 这五个常量是 Gtk.ResponseType 里对应成员的值，**不是随便挑的编号**。
    //    用 GTK 自己的标准 id 而不是自造 1/2/3，有两个实际好处：
    //    ① GtkDialog 内部会按 id 做惯用处理（例如 apply_response_for_header_bar
    //       会把 GTK_RESPONSE_CANCEL / _CLOSE 放到头部栏起始位置并隐藏关闭按钮）；
    //    ② 真机上用 GTK 检查器/日志看时，看到的是可读的 GTK_RESPONSE_OK 而不是一个裸数字。
    //
    // ⚠️ 既然它们是"与 Gtk.ResponseType 逐值相同"，就必须有人把这条断言钉住 ——
    //    单元测试里有一条专门做这件事（本类型自己不能引 Gtk.*，所以只能由测试来钉）。
    //    改这里的数字会让那条测试红，这正是它存在的意义。

    /// <summary>
    /// <c>Gtk.ResponseType.None</c>。两处用途：
    /// <list type="bullet">
    /// <item>对话框<b>消失但没有按钮语义</b>（按 Esc / 点窗口关闭按钮）时 <c>Run()</c> 回报的值 ——
    /// 也覆盖 GTK 在"没等到 response 就被销毁"时回报的同一个值。</item>
    /// <item>作为 <see cref="DefaultResponseId"/> 的取值表示"<b>不指定默认按钮</b>"——
    /// 这恰好也是 <c>gtk_dialog_set_default_response</c> 收到一个没有对应按钮的 id 时的行为，
    /// 与契约的"<c>DefaultResult = None</c> = 不干预"严丝合缝。</item>
    /// </list>
    /// </summary>
    internal const int ResponseNone = -1;

    /// <summary><c>Gtk.ResponseType.Ok</c> —— 「确定」按钮。</summary>
    internal const int ResponseOk = -5;

    /// <summary><c>Gtk.ResponseType.Cancel</c> —— 「取消」按钮。</summary>
    internal const int ResponseCancel = -6;

    /// <summary><c>Gtk.ResponseType.Yes</c> —— 「是」按钮。</summary>
    internal const int ResponseYes = -8;

    /// <summary><c>Gtk.ResponseType.No</c> —— 「否」按钮。</summary>
    internal const int ResponseNo = -9;

    // —— 兜底文案：与 WinUI / WinForms / GTK4 三桥逐字相同 ——
    //
    // ⚠️ 它们解决的是"应用**能不能改**文案"，**不是**"框架自己会不会说八国语言"。
    //    本地化缺口仍然存在。
    private static string FallbackOk => Localization.ControlTextResources.GetForCurrentApplication("Common.Ok","确定");
    private static string FallbackCancel => Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel","取消");
    private static string FallbackYes => Localization.ControlTextResources.GetForCurrentApplication("Common.Yes","是");
    private static string FallbackNo => Localization.ControlTextResources.GetForCurrentApplication("Common.No","否");

    /// <summary>按钮文案，<b>顺序即按钮在动作区里的添加顺序</b>。</summary>
    internal string[] Labels { get; }

    /// <summary>
    /// 每个按钮的 response id，<b>与 <see cref="Labels"/> 逐位平行</b>
    /// （<c>Labels[i]</c> 就是 <c>ResponseIds[i]</c> 那个按钮）。
    /// 这两条数组平行是本类型唯一的不变量，由单元测试钉住。
    /// </summary>
    internal int[] ResponseIds { get; }

    /// <summary>
    /// 按回车时算点了哪个按钮；<see cref="ResponseNone"/> = <b>不指定</b>（平台默认，回车什么都不做）。
    ///
    /// <para>
    /// ⚠️ <b>本平台能如实表达"不干预"</b>：<c>gtk_dialog_set_default_response</c> 是"在动作区里
    /// 找 response id 相符的那个按钮并 <c>grab_default</c>"，找不到就<b>谁都不是默认</b>。
    /// 这与 WinForms <b>相反</b> —— 那边 Win32 只有 <c>MB_DEFBUTTON1/2/3</c>，没有"我不指定"这一档，
    /// 只能落成 <c>Button1</c>。（GTK4 的 <c>default-button = -1</c> 与 WinUI 的
    /// <c>ContentDialogButton.None</c> 属同一档。）
    /// </para>
    /// </summary>
    internal int DefaultResponseId { get; }

    private MessageBoxButtonPlan(string[] labels, int[] responseIds, int defaultResponseId)
    {
        Labels = labels;
        ResponseIds = responseIds;
        DefaultResponseId = defaultResponseId;
    }

    /// <summary>
    /// 从契约对象算出三条数组。<b>纯函数</b>：只读虚拟视图的属性，不碰原生对象、不碰线程。
    ///
    /// <para>
    /// <b>槽位表</b>（由 <see cref="IMessageBox.Buttons"/> 唯一决定，与文案内容无关）：
    /// </para>
    /// <list type="table">
    /// <item><term><c>Ok</c></term><description>[确定]</description></item>
    /// <item><term><c>OkCancel</c></term><description>[确定, 取消]</description></item>
    /// <item><term><c>YesNo</c></term><description>[是, 否]</description></item>
    /// <item><term><c>YesNoCancel</c></term><description>[是, 否, 取消]</description></item>
    /// </list>
    ///
    /// <para>
    /// <b>★ 四组全部原生支持，没有降级</b>：GTK3 的 <c>Gtk.ButtonsType</c>
    /// <b>只有六个值</b>（<c>None</c>/<c>Ok</c>/<c>OkCancel</c>/<c>Cancel</c>/<c>Close</c>/<c>YesNo</c>），
    /// <b>没有 <c>YesNoCancel</c></b> —— 所以本桥<b>不用</b>那个枚举来表达按钮组合，
    /// 而是一律用 <c>Gtk.Dialog.AddButton(text, response)</c> 自己组（构造时给 <c>ButtonsType.None</c>）。
    /// 那个枚举在 GTK3 上是个"看名字会以为有"的坑。
    /// </para>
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
    /// GTK3 本身对空串没意见（只会画一个空按钮），但八桥统一按同一条规矩办 ——
    /// 一处例外迟早会被当成"另一处是不是也这样"。
    /// </para>
    /// </summary>
    internal static MessageBoxButtonPlan Create(IMessageBox box)
    {
        // 先归一组合：枚举将来若加了值，"没覆盖到"不该变成崩溃或空数组，
        // 按最保守的一组（一个确定键）降级。
        var kind = box.Buttons is MessageBoxButtons.OkCancel
                or MessageBoxButtons.YesNo
                or MessageBoxButtons.YesNoCancel
            ? box.Buttons
            : MessageBoxButtons.Ok;

        var ok = Pick(box.OkText, FallbackOk);
        var cancel = Pick(box.CancelText, FallbackCancel);
        var yes = Pick(box.YesText, FallbackYes);
        var no = Pick(box.NoText, FallbackNo);

        var (labels, ids) = kind switch
        {
            MessageBoxButtons.OkCancel => (new[] { ok, cancel }, new[] { ResponseOk, ResponseCancel }),
            MessageBoxButtons.YesNo => (new[] { yes, no }, new[] { ResponseYes, ResponseNo }),
            MessageBoxButtons.YesNoCancel => (new[] { yes, no, cancel }, new[] { ResponseYes, ResponseNo, ResponseCancel }),
            _ => (new[] { ok }, new[] { ResponseOk }),
        };

        return new MessageBoxButtonPlan(labels, ids, ResolveDefaultResponse(box, kind));
    }

    /// <summary>
    /// <c>Run()</c> 回来的 response id → 契约结果。
    ///
    /// <para>
    /// <b>★ 与 GTK4 桥那处的一个本质差别</b>：GTK4 的返回值是<b>按钮索引</b>，
    /// 同一个索引在不同按钮组合下是不同语义，所以那边必须带着"这是哪一组"才能翻；
    /// 而 GTK3 回来的是<b>我们自己挂上去的 response id</b>，语义<b>全局唯一</b> ——
    /// 于是这里是一张四行的平表，<b>不需要知道按钮组合</b>。
    /// </para>
    ///
    /// <para>
    /// <b>默认分支给 <see cref="MessageBoxResult.None"/></b>（"对话框消失但没有按钮语义"），
    /// <b>不硬塞一个近似值</b> —— 与 WinForms / GTK4 两桥的兜底姿态一致。
    /// 落进这一支的实际取值有两个来源：
    /// </para>
    /// <list type="number">
    /// <item><see cref="ResponseNone"/>：按 Esc 或点窗口关闭按钮。
    /// GTK3 的 Esc 绑在 <c>GtkDialog</c> 的 <c>close</c> 动作信号上
    /// （<c>gtk_binding_entry_add_signal(binding_set, GDK_KEY_Escape, 0, "close", 0)</c>），
    /// 它会调 <c>gtk_window_close()</c>，<b>而不会去激活那个「取消」按钮</b>
    /// （<c>[文档]</c> GTK3 源码 <c>gtk/gtkdialog.c</c>）。
    /// ⇒ <b>本平台能把"按了 Esc"与"点了取消"分开，方向与 WinForms 相反</b> ——
    /// 那边 Win32 把两者合并成 <c>IDCANCEL</c> 且没有第二个信号，<c>None</c> 基本不可达。
    /// </item>
    /// <item><c>Gtk.ResponseType.DeleteEvent</c>（<c>-4</c>）：窗口关闭事件那条路
    /// 若走了 <c>gtk_dialog_delete_event_handler</c> 就会回报它。它<b>同样不是按钮语义</b>，
    /// 所以与 <see cref="ResponseNone"/> 落在同一支里 ——
    /// 这也正是本桥对"具体是 -1 还是 -4"不必下断言的原因（两者行为一致）。
    /// </item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>绝不拿按钮上的文案反推</b>：文案是本地化的、
    /// 可被调用方任意改写的，只有 response id 是可靠信息。
    /// </para>
    /// </summary>
    internal static MessageBoxResult Translate(int responseId) => responseId switch
    {
        ResponseOk => MessageBoxResult.Ok,
        ResponseCancel => MessageBoxResult.Cancel,
        ResponseYes => MessageBoxResult.Yes,
        ResponseNo => MessageBoxResult.No,

        // ResponseNone / DeleteEvent / 以及任何我们没挂上去的 id。
        _ => MessageBoxResult.None,
    };

    /// <summary>
    /// 默认按钮槽位（按回车时算点了哪个按钮）。
    ///
    /// <para>
    /// <b>只接受与当前 <see cref="IMessageBox.Buttons"/> 相符的取值</b>（契约上写着这条要求）：
    /// 不相符时<b>静默退回平台默认</b>（<see cref="ResponseNone"/> = 不指定），而不是抛 ——
    /// 契约接口"绝不抛"的硬约束在这里同样成立。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"（<see cref="MessageBoxResult.None"/>）在本平台有一个如实的表达</b>：
    /// <see cref="ResponseNone"/>，它会让 <c>gtk_dialog_set_default_response</c>
    /// 在动作区里找不到任何相符的按钮，于是<b>谁都不是默认</b> —— 按回车什么都不做。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>槽位在不同组合下语义不同，必须分开判</b>：「取消」在 <c>OkCancel</c> 与
    /// <c>YesNoCancel</c> 下都是 <see cref="ResponseCancel"/>，但「否」只在前者有…
    /// 反过来 —— <c>OkCancel</c> 里<b>没有</b>「否」、<c>YesNo</c> 里<b>没有</b>「取消」。
    /// 合成一个条件就会让某一组命中它根本没有的按钮
    /// （与 WinForms 桥 <c>ResolveDefaultButton</c> 记的是同一个坑）。
    /// 本平台因为 id 全局唯一，写错的表现是"默认落在了一个不存在的按钮上"＝回车无反应，
    /// <b>不报错</b> —— 所以这条由单元测试逐格钉住。
    /// </para>
    /// </summary>
    private static int ResolveDefaultResponse(IMessageBox box, MessageBoxButtons kind)
    {
        var wanted = box.DefaultResult;

        // 主槽位：四组都有，Ok / OkCancel 下是「确定」，另两组是「是」。
        var primary = kind is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel
            ? MessageBoxResult.Ok
            : MessageBoxResult.Yes;

        if (wanted == primary) return kind is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel
            ? ResponseOk
            : ResponseYes;

        // 「取消」：OkCancel 与 YesNoCancel 两组有（不是同一个槽位序号，但 id 相同）。
        if (wanted == MessageBoxResult.Cancel
            && kind is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel)
        {
            return ResponseCancel;
        }

        // 「否」：YesNo 与 YesNoCancel 两组有。
        if (wanted == MessageBoxResult.No && kind is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel)
            return ResponseNo;

        // 包括 DefaultResult == None（= 不干预，正是本平台的默认值），
        // 以及"与按钮集合不符"的各种组合（契约要求静默按平台默认处理）。
        return ResponseNone;
    }

    /// <summary>
    /// 调用方给的文案优先，<c>null</c> / 空串都退回兜底。
    /// <b>与 WinUI / GTK4 两桥的 <c>Pick</c> 逐字同款</b>
    /// （WinUI 那里的空串是"隐藏按钮"，所以这条规矩是硬要求）。
    ///
    /// <para>
    /// ⚠️ <b>纯空白不归一</b>：那是一个应用<b>有意</b>选择的标签（例如只想画一条空白分隔），
    /// 与"没想清楚"的空串是两件事。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>写成 <c>text is null || text.Length == 0</c>，不要写成 <c>string.IsNullOrEmpty(text)</c></b>：
    /// 本工程（GTK3 主桥）引用的是 <b>netstandard2.0</b> 的 BCL 引用程序集，
    /// 它<b>没有可空性标注</b>，编译器收窄不了 —— 之后 <c>return text</c> 会得到
    /// <c>CS8603: Possible null reference return</c>，而 <c>Directory.build.common.props</c>
    /// 在 Debug 下就把这条警告升级成错误。
    /// （GTK4 桥的 <c>Pick</c> 能写 <c>IsNullOrEmpty</c>，是因为那个工程是 <c>net10.0</c>、
    /// 引用的是带标注的 BCL —— 同一个写法在两个 TFM 下结论不同，别照抄。）
    /// </para>
    /// </summary>
    private static string Pick(string? text, string fallback)
        => text is null || text.Length == 0 ? fallback : text;
}
