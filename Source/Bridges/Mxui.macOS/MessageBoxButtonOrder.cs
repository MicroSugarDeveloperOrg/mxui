namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 一个按钮槽位：<b>文案 + 它报什么结果</b>，两者永远成对。
///
/// <para>
/// ⚠️ <b>它是"成对"的这件事本身就是本桥最容易错的地方</b>：macOS 的默认键靠
/// <b>按钮顺序</b>表达（见 <see cref="MessageBoxButtonOrder"/>），所以本桥会**重排**槽位数组。
/// 重排时必须把 <see cref="Text"/> 与 <see cref="Result"/> <b>一起</b>搬 ——
/// 只搬其中一个的后果是"按钮上写着「否」，点了却报「是」"，
/// <b>不抛、不报错，只有真机上按一下才看得见</b>。
/// 所以两者被放进同一个 <c>readonly struct</c>：结构上让"拆开搬"变得别扭。
/// </para>
/// </summary>
internal readonly struct MessageBoxButtonSlot
{
    internal MessageBoxButtonSlot(string text, MessageBoxResult result)
    {
        Text = text;
        Result = result;
    }

    /// <summary>按钮上显示的字。<b>永远是归一后的</b>（不可能是 <c>null</c> / 空串）。</summary>
    internal string Text { get; }

    /// <summary>点了这个按钮该报的结果。</summary>
    internal MessageBoxResult Result { get; }
}

/// <summary>
/// <see cref="IMessageBox"/> 的按钮配置 → <b>一串有顺序的按钮槽位</b>。
///
/// <para>
/// <b>★ 顺序在本平台是"有语义的"，不是排版细节。</b> <c>NSAlert</c> <b>没有</b>
/// <c>DefaultButton</c> 这类属性（<c>[实测]</c>：它的公开属性表里与"默认"有关的成员一个都没有），
/// macOS 的默认键是**约定** —— <b>第一个 <c>AddButton</c> 进去的那个按钮就是默认键</b>
/// （它排在最右、回车落在它上面）。
/// ⇒ 想表达 <see cref="IMessageBox.DefaultResult"/>，<b>只能靠重排</b>。
/// 这是"约定即落地位"的一档：没有可写的属性，但有一个能被**顺序**控制的结果。
/// </para>
///
/// <para>
/// <b>★★ 取消槽永不排到第一位</b>（与 iOS 桥"取消槽永远不设 <c>PreferredAction</c>"<b>同一条规则</b>）。
/// 理由是 Apple 在两个平台上给了同一个信号：<b>"默认"与"取消"是两件不同的事</b> ——
/// macOS 上默认键绑 <c>Return</c>、取消键绑 <c>Esc</c>，是两个键。
/// 把取消槽排到第一位等于让用户<b>按回车就取消</b>，那是应用多半没想要的语义。
/// ⇒ <c>DefaultResult = Cancel</c> 时本桥<b>如实退回"不干预"</b>（保持自然顺序），
/// 而不是照做。
/// </para>
///
/// <para>
/// <b>为什么抽成纯函数</b>：本机（Windows）没有 Apple 运行时，
/// 造不出 <c>NSAlert</c>、也跑不了"驱动映射读原生对象"的探针；
/// 而这段逻辑<b>本来就不需要原生对象</b>（只碰 BCL 与 Core 类型）。
/// 抽出来之后它反而变成比探针更硬的证据 —— 能锁住"四组 × 五档默认值"的<b>全表</b>
/// 外加若干条结构性不变量，见 <c>Source/Tests/macOS.ContractTests/</c>。
/// </para>
///
/// <para>
/// ⚠️ <b>刻意与兄弟桥不同名</b>：GTK4 是 <c>MessageBoxButtonLayout</c>（映射**组内索引**）、
/// GTK3 是 <c>MessageBoxButtonPlan</c>（映射**全局唯一的 response_id**）、
/// Wasm 是 <c>MessageBoxCallPlan</c>（映射**调哪个 JS 原语**）、
/// iOS 是 <c>MessageBoxActionPlan</c>（映射**有序 action 槽位 + 两个 iOS 专有标记**），
/// 而本桥映射的是"**顺序**"本身。同名会让人以为四份可以互相照抄。
/// </para>
/// </summary>
internal readonly struct MessageBoxButtonOrder
{
    // ================= 兜底文案 =================
    // ⚠️ 这四个是**桥的兜底**，不是"框架的文案"：调用方给了就用调用方的。
    // 框架自己仍然没有本地化机制，这里写死中文。

    private static string FallbackOk => Localization.ControlTextResources.GetForCurrentApplication("Common.Ok","确定");
    private static string FallbackCancel => Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel","取消");
    private static string FallbackYes => Localization.ControlTextResources.GetForCurrentApplication("Common.Yes","是");
    private static string FallbackNo => Localization.ControlTextResources.GetForCurrentApplication("Common.No","否");

    private MessageBoxButtonOrder(MessageBoxButtonSlot[] slots) => Slots = slots;

    /// <summary>
    /// 有序的按钮槽位。<b>下标 0 就是默认键</b>（macOS 的约定）。
    /// ⚠️ 未跑过 <see cref="Create"/> 时它是 <c>null</c>（<c>default</c> 结构体），
    /// 呈现前必须判一次 —— 一个没有按钮的 alert 是**走不掉**的。
    /// </summary>
    internal MessageBoxButtonSlot[] Slots { get; }

    /// <summary>
    /// 按契约算出这一组按钮的槽位序列。
    ///
    /// <para>
    /// 两步：① 按语义槽位表排出**自然顺序**；② 若 <see cref="IMessageBox.DefaultResult"/>
    /// 指着一个非取消槽，把那个槽<b>稳定地挪到最前</b>（其余槽保持相对顺序）。
    /// </para>
    /// </summary>
    internal static MessageBoxButtonOrder Create(IMessageBox box)
    {
        // 组合外的值（枚举将来加档、或调用方传了越界值）一律降级成"一键确定" ——
        // 与其余四桥同一处置：降级成一个最保守的组合，而不是崩、也不是给一个空数组
        // （空数组在 macOS 上等于"弹出一个走不掉的框"）。
        var kind = box.Buttons is MessageBoxButtons.OkCancel
                or MessageBoxButtons.YesNo
                or MessageBoxButtons.YesNoCancel
            ? box.Buttons
            : MessageBoxButtons.Ok;

        // 四个文案**先归一**再进槽位表：null 与空串都算"没给"。
        // ⚠️ 空串必须归一（WinUI 上空串是"隐藏这个按钮"，原样透传会得到一个与
        // Buttons 声明矛盾的对话框）；纯空白**不**归一（那是调用方明确想要的文案）。
        var ok = Pick(box.OkText, FallbackOk);
        var cancel = Pick(box.CancelText, FallbackCancel);
        var yes = Pick(box.YesText, FallbackYes);
        var no = Pick(box.NoText, FallbackNo);

        // 只读本组**用得到**的文案 —— 另外几个属性在这一组里如实不读（槽位表）。
        var natural = kind switch
        {
            MessageBoxButtons.OkCancel => new[]
            {
                new MessageBoxButtonSlot(ok, MessageBoxResult.Ok),
                new MessageBoxButtonSlot(cancel, MessageBoxResult.Cancel),
            },
            MessageBoxButtons.YesNo => new[]
            {
                new MessageBoxButtonSlot(yes, MessageBoxResult.Yes),
                new MessageBoxButtonSlot(no, MessageBoxResult.No),
            },
            MessageBoxButtons.YesNoCancel => new[]
            {
                new MessageBoxButtonSlot(yes, MessageBoxResult.Yes),
                new MessageBoxButtonSlot(no, MessageBoxResult.No),
                new MessageBoxButtonSlot(cancel, MessageBoxResult.Cancel),
            },
            _ => new[] { new MessageBoxButtonSlot(ok, MessageBoxResult.Ok) },
        };

        return new MessageBoxButtonOrder(Reorder(natural, box.DefaultResult));
    }

    /// <summary>
    /// 把 <paramref name="wanted"/> 指的那个槽挪到最前（其余槽保持相对顺序）。
    ///
    /// <para>
    /// <b>三种情况都不动</b>，每一种都是<b>刻意的</b>：
    /// </para>
    /// <list type="number">
    /// <item><c>None</c> —— "不干预"的语义就是"用平台默认"，而平台默认本来就是自然顺序的第一个。
    /// 这里若"顺手"挑一个，等于桥替应用做了一个它没做的决定。</item>
    /// <item><b>目标槽是取消槽</b> —— 见类型注释那条"取消槽永不排第一"。
    /// ⚠️ 这一条<b>没有运行期症状</b>（真机上只是回车落在别的键上），
    /// 所以单元测试里有一条专门钉它，防的是将来有人"顺手修好"。</item>
    /// <item><b>组合里没有这个结果</b>（例如 <c>Buttons = YesNo</c> 却设了 <c>Ok</c>）——
    /// 契约要求"不相符时静默按平台默认处理"（<see cref="IMessageBox.DefaultResult"/>）。</item>
    /// </list>
    /// </summary>
    private static MessageBoxButtonSlot[] Reorder(MessageBoxButtonSlot[] natural, MessageBoxResult wanted)
    {
        if (wanted == MessageBoxResult.None) return natural;

        var index = IndexOf(natural, wanted);

        // index == 0 是"本来就在第一位"，不需要搬（也省掉一次分配）。
        if (index <= 0) return natural;

        if (natural[index].Result == MessageBoxResult.Cancel) return natural;

        var ordered = new MessageBoxButtonSlot[natural.Length];
        ordered[0] = natural[index];

        var write = 1;
        for (var read = 0; read < natural.Length; read++)
        {
            if (read == index) continue;
            ordered[write++] = natural[read];
        }

        return ordered;
    }

    private static int IndexOf(MessageBoxButtonSlot[] slots, MessageBoxResult result)
    {
        for (var i = 0; i < slots.Length; i++)
        {
            if (slots[i].Result == result) return i;
        }

        return -1;
    }

    /// <summary>
    /// 反查：原生回来的按钮下标 → 该报的结果。<b>越界一律 <see cref="MessageBoxResult.None"/></b>。
    ///
    /// <para>
    /// <b>为什么"越界"必须有个明确答案而不是抛</b>：契约接口一律"绝不抛、静默降级"。
    /// 而这里的越界**不是**异常情况，它有一条真实的来源 —— 见
    /// <c>MessageBoxHandler</c> 里对 <c>NSModalResponse.Cancel</c>（= <c>0</c>）的说明：
    /// 那是"这次模态会话被程序化中止了"，不是一个按钮的答案，如实翻成 <c>None</c>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 它与 <see cref="Slots"/> 的<b>顺序是一体的</b>：重排之后下标含义随之改变，
    /// 所以反查必须走同一个结构体、不能各算各的。单元测试里有一条专门钉这个
    /// （"重排后反查必须跟着走"）—— 它抓的是"改了顺序忘了改反查"那类**两处各写一半**的缺陷。
    /// </para>
    /// </summary>
    internal MessageBoxResult ResultAt(int index) =>
        Slots is not null && index >= 0 && index < Slots.Length
            ? Slots[index].Result
            : MessageBoxResult.None;

    /// <summary>
    /// 文案归一：<c>null</c> 与空串都当"没给"，用兜底；其余（含纯空白）原样用。
    ///
    /// <para>
    /// ⚠️ 本桥的目标框架是 <c>net10.0-macos</c>，BCL 参考程序集**带** nullable 注解，
    /// 所以 <c>string.IsNullOrEmpty</c> 在这里是干净的 —— 与 GTK3 那桥
    /// （<c>netstandard2.0</c>，同一写法会报 <c>CS8603</c>）**相反**。
    /// 同写法、两 TFM、不同判决，别跨桥照抄。
    /// </para>
    /// </summary>
    private static string Pick(string? text, string fallback) =>
        string.IsNullOrEmpty(text) ? fallback : text;
}
