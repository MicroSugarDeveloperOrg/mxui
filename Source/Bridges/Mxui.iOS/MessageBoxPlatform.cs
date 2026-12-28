namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="IMessageBox"/> 在 iOS 上的"平台元素"。
///
/// <para>
/// <b>★ 它是一个"持有物"，而不是一个长期活着的 <c>UIAlertController</c></b>。
/// 这与同工程的 <c>FileDialogPlatform</c> 同属一档（"没有可复用的原生对象"），
/// 但<b>理由不同</b>：那边是"过滤器只能从构造函数进去"，
/// 这边是<b>两条硬约束叠在一起</b>：
/// </para>
/// <list type="number">
/// <item><b>动作是"追加"的</b>：<c>UIAlertController.AddAction</c> 把动作<b>追加</b>到
/// <c>Actions</c> 数组末尾，而 <c>Actions</c> 是<b>只读</b>的（<c>[实测]</c> <c>get</c> only）
/// —— 类型上<b>没有任何"清空"入口</b>。复用同一个 <c>UIAlertController</c>
/// 就意味着每呈现一次就多一组按钮（与 GTK3 的 <c>AddButton</c> 是同一个坑）。</item>
/// <item><b>文案是动作的属性、而动作只能整体重建</b>：<c>UIAlertAction.Title</c> 是<b>只读</b>的
/// （<c>[实测]</c> <c>get</c> only），文案只能在 <c>UIAlertAction.Create(...)</c> 时给进去。
/// ⇒ 应用改一次 <c>OkText</c> 就得重建那个动作对象，而"从 <c>Actions</c> 里摘掉旧的"
/// 这条路不存在。</item>
/// </list>
///
/// <para>
/// ⇒ 本桥在每次呈现时<b>现建一个 <c>UIAlertController</c></b>，把这里存着的配置整套写进去，
/// 呈现完交给系统回收。这个形态与 WinForms 桥（<c>MessageBox.Show</c> 是静态方法）、
/// GTK3 桥<b>逐字同构</b>，所以那套"持有物即映射落点"的论证在这里同样成立。
/// </para>
///
/// <para>
/// <b>它顺带消掉了一整类缺陷</b>：WinUI 的 <c>ContentDialog</c> 会被复用，所以那边
/// 必须<b>显式清空</b>用不到的按钮文案（不写就会留下上一次的字）。本桥
/// <b>没有可持久的状态可残留</b> —— 属性映射只在属性变化时跑，而每次呈现都重新读一遍当前值。
/// </para>
///
/// <para>
/// ⚠️ <b>不要把它读成"原生对象"</b>：单元测试里断言 <c>Plan</c> 对了，证明的是
/// "桥把契约翻成了正确的动作序列"，<b>不</b>证明"对话框上真的出现了那几个按钮、取消键真的在最下面"
/// —— 后者只有人工点一次才知道。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    /// <summary>
    /// 标题。落到 <c>UIAlertController.Title</c>（<b>本平台真有标题槽位</b>）。
    ///
    /// <para>
    /// <c>null</c> 如实传下去（= 不设标题）。本桥是 <c>net10.0-ios</c>，
    /// BCL 与 Apple 绑定都带可空标注，所以"可空传进可空参数"这件事由<b>编译级检查</b>钉住
    /// （与 GTK4 桥那次"元数据读出来是错的、编译器才是权威"同一个手段）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>别把它写进 <c>Message</c></b>：<c>Message</c> 是主文本槽位，两者会抢同一个原生属性
    /// （结果取决于赋值顺序）—— 这正是 GTK4 与 macOS 那两行当初填错的地方。
    /// </para>
    /// </summary>
    public string? Title { get; internal set; }

    /// <summary>
    /// 主文本。落到 <c>UIAlertController.Message</c>。
    ///
    /// <para>
    /// ⚠️ <b>它已经是"合成后"的正文</b>（<c>MessageBoxText.Compose(box.Message, box.Detail)</c>）：
    /// 本平台只有 <c>Title</c> 与 <c>Message</c> 两个文本槽位，<c>Detail</c> 只能追加在正文之后。
    /// </para>
    /// </summary>
    public string Message { get; internal set; } = string.Empty;

    /// <summary>
    /// 算好的动作计划（顺序 + 文案 + 每个动作的结果 + 取消样式 + 默认动作）。
    ///
    /// <para>
    /// <b>存计划而不是存"要调用几次 <c>AddAction</c>"</b>：呈现时才建原生对象，
    /// 映射跑的时候<b>没有</b> <c>UIAlertController</c> 可以加动作，所以映射只能把
    /// "打算怎么加"记下来。<see cref="MessageBoxActionPlan"/> 刻意只碰 BCL 与 Core 类型，
    /// 于是这一格可以在<b>没有 Apple 运行时</b>的机器上被单元测试逐格断言。
    /// </para>
    /// </summary>
    internal MessageBoxActionPlan Plan { get; set; }

    /// <summary>
    /// 没有需要释放的资源（不持有原生对象，也没有订阅任何事件）。
    ///
    /// <para>
    /// 留着这个方法是<b>为了与其余桥的形状一致</b>：<c>PlatformView</c> 的释放动作
    /// 在每座桥上都指向持有物的 <c>Dispose</c>，这里缺一个的话
    /// <c>CreatePlatformElement</c> 就要写成另一种样子，读的人会以为漏了什么。
    /// （与 WinForms / GTK3 / Wasm 三桥逐字同款。）
    /// </para>
    /// </summary>
    public void Dispose() { }
}
