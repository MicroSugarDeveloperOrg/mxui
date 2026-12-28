namespace MicroSugar.Mxui;

/// <summary>
/// 把契约的 <see cref="IMessageBox.Message"/> 与 <see cref="IMessageBox.Detail"/>
/// 合成<b>一段</b>正文 —— 原生只收一个字符串、没有次级文本槽位的平台需要它
/// （WinForms / WinUI / Wasm / iOS / Android 五桥）；
/// 有原生次级槽位的平台（GTK3 <c>SecondaryText</c> / GTK4 <c>Detail</c> / macOS <c>InformativeText</c>）不用。
///
/// <para>
/// <b>为什么是"合成"而不是"丢掉 Detail"</b>：对 <c>Detail</c> 的口径是
/// <b>"降级但仍可见"</b> —— 原生有次级槽位的只有 3/8，其余五桥把它<b>追加到正文之后</b>，
/// 用空行分隔。所以八平台上 <c>Detail</c> <b>都看得见</b>，差别只在"排版上是否分层"。
/// 这正是它留在契约里的理由。
/// </para>
///
/// <para>
/// ⚠️ <b>两个"空"都不能留下痕迹</b>：<c>Detail</c> 为空时正文<b>不能</b>以空行收尾，
/// <c>Message</c> 为空时正文<b>不能</b>以空行开头 —— 那是两种"合成得太机械"才会有的
/// 缺陷（用户会看到对话框顶上/底下多一段空白）。<b>只在一头一尾都不空时才插分隔符。</b>
/// </para>
///
/// <para>
/// ⚠️ <b>纯空白不归一</b>：<c>Detail = "   "</c> 是调用方明确写下的内容，本方法照样把它追加进去。
/// 归一只发生在 <c>null</c> 与<b>空串</b>上。
/// </para>
///
/// <para>
/// <b>为什么放在 Core 而不是各桥</b>：这段逻辑是<b>契约级的降级约定</b>
/// （"次级文本怎么在没有原生槽位的平台上兑现"），<b>没有平台差异</b>，按分层应落在 <c>Core</c>
/// （<c>Detail</c> 的语义定义处）。原本五个桥各抄一份，<b>第五份副本出现时（Android 落地）触发合并</b>，
/// 于是收拢到此处成为唯一事实源。各桥的契约测试直接引用本类型（无需对应原生运行时即可跑）。
/// </para>
/// </summary>
public static class MessageBoxText
{
    /// <summary>正文与次级文本之间的分隔：一个空行（与历史上五桥同一口径）。</summary>
    private const string Separator = "\n\n";

    /// <summary>
    /// 合成正文。<paramref name="message"/> 为 <c>null</c> 按空串处理（契约里
    /// <c>Message</c> 可空，而平台收不了 <c>null</c>）。
    /// </summary>
    public static string Compose(string? message, string? detail)
    {
        var body = message ?? string.Empty;

        // 没有次级文本 → 正文原样（不追加分隔符，否则对话框底部会多一块空白）。
        if (string.IsNullOrEmpty(detail)) return body;

        // 没有正文 → 只有次级文本（不前置分隔符，否则对话框顶部会多一块空白）。
        if (body.Length == 0) return detail!;

        return body + Separator + detail;
    }
}
