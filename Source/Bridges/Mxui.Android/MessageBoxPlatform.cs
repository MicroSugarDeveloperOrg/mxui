namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的平台元素：<b>把"用户在弹出前配置的那些项"原样存下来</b>，
/// 等呈现时再一次性读出来建 <c>AlertDialog</c>。
///
/// <para>
/// <b>为什么需要一个持有物</b>（而不是直接持有 <c>AlertDialog</c>）：Android 的
/// <c>AlertDialog.Builder</c> 是<b>一次性</b>的 —— 它的每个 <c>Set*</c> 都只在
/// <c>Create()</c>/<c>Show()</c> 之前有效，建出来的 <c>AlertDialog</c> 又<b>只有
/// <c>SetButton*</c> 而没有 <c>SetMessage</c>/<c>SetTitle</c></b>（<c>[实测]</c>：
/// 那两个方法在 <c>Builder</c> 上，不在 <c>AlertDialog</c> 上）。
/// ⇒ "改一次配置就要重放全部配置"，所以每次呈现现建一个 Builder，
/// 而配置得先有个地方存着。与 WinForms / GTK3 / Wasm / iOS / macOS 五桥同构。
/// </para>
///
/// <para>
/// <b>它是什么东西的"平台元素"</b>：本桥的"原生对象"是<b>每次呈现时现建的那个
/// <c>AlertDialog</c></b>，不是这个持有物。这与文件对话框那一桥（"原生对象"是
/// 一个 <c>Intent</c>）形状不同，但理由同源：都是"平台对象无法复用"。
/// </para>
///
/// <para>
/// ⚠️ <b><see cref="Dispose"/> 是个空动作</b>：持有物里只有托管值
/// （字符串、两个枚举、一个纯结构），没有任何 Java 对象要释放 ——
/// 本桥刻意<b>不在这里持有 <c>AlertDialog</c></b>（它是每次呈现的局部变量，
/// 交给 GC，理由见 <c>MessageBoxHandler</c>）。
/// 留着这个方法是为了让 <c>PlatformView</c> 的释放动作有个落点，与其余各桥同形。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    /// <summary>
    /// 对话框标题。默认 <c>null</c> = 没给（呈现时<b>不调</b> <c>SetTitle</c>，
    /// 用平台默认）。
    ///
    /// <para>
    /// <b>本平台是"有标题落地位"的 5/8 之一</b>（<c>[实测]</c>：
    /// <c>AlertDialog.Builder.SetTitle(string)</c> 有三个重载，含 <c>string</c> 那个）。
    /// 这是本桥与 macOS 的一处<b>实质差别</b>：那边根本没有标题槽位。
    /// </para>
    /// </summary>
    public string? Title { get; internal set; }

    /// <summary>
    /// 正文（<c>Message</c> 与 <c>Detail</c> <b>合成后</b>的那一段）。
    /// 默认空串 = 没给（呈现时不调 <c>SetMessage</c>）。
    ///
    /// <para>
    /// ⚠️ <b>本平台只有这一个文本槽位</b> ⇒ <c>Detail</c> 只能<b>追加</b>到正文之后，
    /// 与 WinForms / WinUI / Wasm / iOS 四桥同族（原生有次级槽位的只有 GTK3 / GTK4 / macOS 三家）。
    /// 合成逻辑在 <see cref="MessageBoxText"/>。
    /// </para>
    /// </summary>
    public string Message { get; internal set; } = string.Empty;

    /// <summary>
    /// 图标。默认 <see cref="MessageBoxIcon.None"/>。
    ///
    /// <para>
    /// <b>本平台的落地位是"主题图标"，不是"语义图标"</b>：
    /// 呈现时只做一件事 —— 非 <c>None</c> 就调
    /// <c>SetIconAttribute(Android.Resource.Attribute.AlertDialogIcon)</c>，
    /// 也就是<b>让主题决定画成什么样</b>。五档语义在这里<b>塌成一档</b>
    /// （<c>Information</c> / <c>Warning</c> / <c>Error</c> / <c>Question</c> 得到的是同一个图标）。
    /// 这是<b>如实降级</b>：平台没有语义档位，框架就不去自造。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 之所以<b>不是</b> <c>SetIcon(int)</c> + 自己挑一个 <c>android.R.drawable.*</c>：
    /// 那是"框架替应用选图标"，而且各 ROM 的观感不一致。
    /// 用主题属性则把选择权交回给应用的主题 —— 这正是"图标本来该由应用/主题决定"的实现。
    /// </para>
    /// </summary>
    public MessageBoxIcon Icon { get; internal set; }

    /// <summary>
    /// 三个原生槽位的指派表（含反查）。由六个按钮相关的映射键共同写入，
    /// 呈现时只读它。见 <see cref="MessageBoxButtonAssignment"/>。
    /// </summary>
    internal MessageBoxButtonAssignment Buttons { get; set; }

    /// <summary>
    /// 空动作 —— 见类型注释：持有物里没有 Java 对象，留着只为与其余各桥同形。
    /// </summary>
    public void Dispose()
    {
        // 故意空着。
    }
}
