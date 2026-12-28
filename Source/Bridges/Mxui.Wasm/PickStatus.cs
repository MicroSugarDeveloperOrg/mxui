namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// JS 侧 <c>pickFile</c> 交回的 <c>status</c> → 契约的<b>三条出路</b>。
///
/// <para>
/// <b>为什么单独成一个类型</b>：这一步是"错了不报错"的典型 —— 把 <c>blocked</c>
/// 错并进 <c>canceled</c>，症状是<b>界面上说"用户取消了"</b>，而实际上选择器<b>根本没打开过</b>。
/// 代码读起来完全正确（"非 picked 就是没选中嘛"），任何非浏览器的测试也发现不了。
/// 把它抽成只碰 BCL 的纯函数，就能在开发机上钉住（与 <see cref="PendingJsCallbacks"/>
/// 同一手法、同一理由）。
/// </para>
///
/// <para>
/// <b>它是三条出路，不是两条</b>（契约把三者分开是有意的，见 <c>IFileDialogPresenter</c>）：
/// <c>picked</c> = 选中了；<c>canceled</c> = 用户取消了（<b>空结果</b>，一句真话）；
/// 其余一律"这次呈现没拿到结果"（<b><c>null</c></b>）——
/// 包含 <c>blocked</c>（浏览器因为<b>没有有效的用户手势</b>拒绝打开，
/// 见 <c>mxui.js</c> 的 <c>pickFile</c>）与走样的 JSON。
/// </para>
/// </summary>
internal enum PickOutcome
{
    /// <summary>用户真的选了东西。</summary>
    Picked,

    /// <summary>用户取消了 —— 契约里的"空结果"。</summary>
    Canceled,

    /// <summary>这次呈现没拿到结果 —— 契约里的 <c>null</c>。</summary>
    Unavailable,
}

/// <summary>
/// <c>status</c> 这个<b>线协议</b>的取值与判定，集中一处。
///
/// <para>
/// 常量放这里而不是散在字符串里：这几个字面量在 <c>mxui.js</c> 与 C# 两侧各写一份，
/// 名字对不上时不会编译失败、也不会在任何非浏览器的测试里失败 ——
/// 只会在真浏览器里表现为"结果读不出来"。集中一处至少让 C# 侧只有一份。
/// </para>
/// </summary>
internal static class PickStatus
{
    /// <summary>选中了。</summary>
    internal const string Picked = "picked";

    /// <summary>用户取消了。</summary>
    internal const string Canceled = "canceled";

    /// <summary>
    /// 浏览器拒绝了这次打开 —— <b>没有有效的用户手势</b>，选择器连界面都没出现过。
    ///
    /// <para>
    /// ⚠️ 它<b>不是</b>"取消"：取消是"界面出现过、用户把它关了"，而这里是"界面根本没出现过"。
    /// 两者对调用方是两件事（一个是正常答案，一个是"这次起不来"），所以必须分开。
    /// </para>
    /// </summary>
    internal const string Blocked = "blocked";

    /// <summary>
    /// 判定一条 <c>status</c>。<b>认不出来的一律按"没拿到结果"</b> ——
    /// 把认不出来的东西当成"用户取消"，是把没发生的事说成发生了。
    /// </summary>
    internal static PickOutcome Classify(string? status)
    {
        if (string.Equals(status, Picked, StringComparison.Ordinal)) return PickOutcome.Picked;
        if (string.Equals(status, Canceled, StringComparison.Ordinal)) return PickOutcome.Canceled;
        return PickOutcome.Unavailable;
    }
}
