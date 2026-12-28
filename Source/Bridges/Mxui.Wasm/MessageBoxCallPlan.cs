namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 「<see cref="MessageBoxButtons"/> → <b>调哪一个浏览器原语</b> + <b>每个答案翻成什么结果</b>」
/// 的映射表。本桥<b>唯一一处"错了不报错"</b>的逻辑。
///
/// <para>
/// <b>为什么把它抽成只碰 BCL / Core 类型的纯函数</b>（与 GTK4 的
/// <c>MessageBoxButtonLayout</c>、GTK3 的 <c>MessageBoxButtonPlan</c> 同一姿态）：
/// 它错了的<b>症状是"用户点了「否」却报「取消」"</b> —— 不抛异常、不留日志，
/// 只在真机上按一下才看得见。抽出来之后可以在没有浏览器、没有 DOM 的机器上
/// 把整张表逐格钉住（<c>Source/Tests/Wasm.ContractTests</c>）。
/// </para>
///
/// <para>
/// ⚠️ <b>名字刻意与两个 GTK 桥都不同</b>：GTK4 的 <c>MessageBoxButtonLayout</c> 映射的是
/// <b>组内索引</b>（同一个索引在不同组里含义不同，所以必须带着 <c>_kind</c>），
/// GTK3 的 <c>MessageBoxButtonPlan</c> 映射的是<b>全局唯一的 response id</b>
/// （所以反查是一张平表）。本桥映射的是<b>"调哪个 JS 函数"</b> ——
/// 三者的形状两两不同，起同一个名字会让人以为可以照抄。
/// </para>
///
/// <para>
/// <b>★ 这张表的四行直接来自契约文档</b>（<see cref="MessageBoxButtons"/> 与
/// <see cref="MessageBoxResult"/> 的 XML 注释）：
/// </para>
/// <list type="table">
/// <item><term><see cref="MessageBoxButtons.Ok"/></term>
/// <description>走 <c>window.alert</c>（<b>一个</b>确定键），结果恒为
/// <see cref="MessageBoxResult.Ok"/>。</description></item>
/// <item><term><see cref="MessageBoxButtons.OkCancel"/></term>
/// <description>走 <c>window.confirm</c>：<c>true</c> → <see cref="MessageBoxResult.Ok"/>、
/// <c>false</c> → <see cref="MessageBoxResult.Cancel"/>。</description></item>
/// <item><term><see cref="MessageBoxButtons.YesNo"/></term>
/// <description>走 <c>window.confirm</c>：<c>true</c> → <see cref="MessageBoxResult.Yes"/>、
/// <c>false</c> → <see cref="MessageBoxResult.No"/>。⚠️ 浏览器画的两个键写的是
/// "确定 / 取消"，我们<b>按槽位语义</b>读成"是 / 否" —— 这是"近似"，
/// <b>不是</b>按按钮上的字去猜（那正是契约禁止的）。</description></item>
/// <item><term><see cref="MessageBoxButtons.YesNoCancel"/></term>
/// <description><b>★ 降级成 <see cref="MessageBoxButtons.YesNo"/></b>（
/// 属于近似映射）。<c>confirm</c> 只有两个键，第三个键表达不了，于是
/// <see cref="MessageBoxResult.Cancel"/> 在本平台<b>永远返回不了</b>。
/// 与文件对话框 Wasm 桥"Save 降级成触发下载"同一姿态：
/// <b>能力最少的平台如实少给能力</b>。</description></item>
/// </list>
///
/// <para>
/// ⚠️ <b>最容易写错的一格是 <see cref="MessageBoxButtons.YesNo"/> 的 <c>false</c></b>：
/// 顺手写成"<c>false</c> 一律是 <see cref="MessageBoxResult.Cancel"/>"（因为
/// <see cref="MessageBoxButtons.OkCancel"/> 那行就是这样）会让"否"被报成"取消"。
/// 两行的 <c>false</c> 落点<b>不同</b>，这正是这张表值得被逐格钉住的原因。
/// </para>
///
/// <para>
/// <b>将来给 <see cref="MessageBoxButtons"/> 加值时</b>（本设计已论证不该加）：
/// <c>switch</c> 的兜底分支会把它落成<b>"一键确定"</b> —— 最保守的组合，
/// 而不是崩溃或给出空结果。这与 GTK3 桥那条"枚举加值必须降级成一键确定"同款。
/// </para>
/// </summary>
internal readonly struct MessageBoxCallPlan
{
    /// <summary>
    /// <c>true</c> = 走 <c>window.confirm</c>（两个键，有 <c>true</c> / <c>false</c> 两个答案）；
    /// <c>false</c> = 走 <c>window.alert</c>（一个确定键，<b>没有第二个答案</b>）。
    /// </summary>
    internal bool IsConfirm { get; }

    /// <summary>
    /// <c>confirm</c> 返回 <c>true</c> 时翻成的结果；
    /// <b>在 <c>alert</c> 档下它就是本次呈现的结果</b>（那边没有第二个答案，
    /// 所以它并不"对应 true"，只是唯一那个答案）。
    /// </summary>
    internal MessageBoxResult TrueResult { get; }

    /// <summary>
    /// <c>confirm</c> 返回 <c>false</c> 时翻成的结果。
    ///
    /// <para>
    /// ⚠️ <b><c>alert</c> 档下本字段无意义，恒为 <see cref="MessageBoxResult.None"/></b> ——
    /// 那是一个<b>刻意的占位</b>：<c>alert</c> 根本没有"另一个答案"，
    /// 填一个看起来像答案的值（比如 <see cref="MessageBoxResult.Ok"/>）会让人以为
    /// "点取消会得到确定"，填 <see cref="MessageBoxResult.None"/> 至少让"这里没有答案"
    /// 一眼可见（<c>None</c> 的契约语义就是"没有按钮语义与之对应"）。
    /// 呈现路径<b>不会</b>读它（见 <c>MessageBoxHandler.ShowCore</c>）。
    /// </para>
    /// </summary>
    internal MessageBoxResult FalseResult { get; }

    private MessageBoxCallPlan(bool isConfirm, MessageBoxResult trueResult, MessageBoxResult falseResult)
    {
        IsConfirm = isConfirm;
        TrueResult = trueResult;
        FalseResult = falseResult;
    }

    /// <summary>
    /// 按 <see cref="IMessageBox.Buttons"/> 算出本次呈现要调哪一个原语、以及两个答案各翻成什么。
    ///
    /// <para>
    /// <b>只读 <see cref="IMessageBox.Buttons"/>，不读任何文案</b> ——
    /// 文案在浏览器上<b>本来就给不出去</b>（<c>alert</c> / <c>confirm</c> 由浏览器自绘），
    /// 而且契约明确禁止拿文案反推语义（文案可被调用方任意改写）。
    /// </para>
    /// </summary>
    internal static MessageBoxCallPlan Create(IMessageBox box) => box.Buttons switch
    {
        MessageBoxButtons.OkCancel => new MessageBoxCallPlan(
            isConfirm: true,
            trueResult: MessageBoxResult.Ok,
            falseResult: MessageBoxResult.Cancel),

        MessageBoxButtons.YesNo => new MessageBoxCallPlan(
            isConfirm: true,
            trueResult: MessageBoxResult.Yes,
            falseResult: MessageBoxResult.No),

        // ★ 降级：YesNoCancel 与 YesNo 逐格相同。
        // 刻意不写成"false → Cancel"：那样同一个原生对话框在两组 Buttons 下会得到
        // 两套结果语义（第二个键时而"否"时而"取消"），比"少一个键"更难解释。
        MessageBoxButtons.YesNoCancel => new MessageBoxCallPlan(
            isConfirm: true,
            trueResult: MessageBoxResult.Yes,
            falseResult: MessageBoxResult.No),

        // Ok 以及一切将来的新值（兜底）：一键确定。见类型注释最后一段。
        _ => new MessageBoxCallPlan(
            isConfirm: false,
            trueResult: MessageBoxResult.Ok,
            falseResult: MessageBoxResult.None),
    };
}
