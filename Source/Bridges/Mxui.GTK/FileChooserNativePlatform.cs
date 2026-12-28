using MicroSugar.Mxui.GTK.Native.Gtk;
using GtkWindow = MicroSugar.Mxui.GTK.Native.Gtk.Window;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 桥的平台元素：<b>持有那个 <c>Gtk.FileChooserNative</c>，并在"只能在构造期给出的输入"变化时换掉它</b>。
///
/// <para>
/// <b>为什么这条桥也需要持有物</b>（WinForms 需要它的理由是"三模式是三个类"，
/// 这里<b>不是</b>那个理由）：GTK3 的 <c>Gtk.FileChooserNative</c>
/// <b>一个类就承载全部四形态</b>（构造函数吃 <c>FileChooserAction</c>，
/// 且 <c>Action</c> 本身是可写属性 —— <c>[实测]</c>，见下），
/// 所以"装不装得下"这件事不需要持有物。
/// 需要它的是<b>另外两样东西只能在构造函数里给</b>：
/// </para>
///
/// <list type="number">
/// <item><term><c>accept_label</c>（= 契约的 <see cref="IFileDialog.CommitButtonText"/>)</term>
/// <description><c>[实测]</c> <c>FileChooserNative</c> 的自有属性表里<b>没有</b>
/// <c>AcceptLabel</c>/<c>CancelLabel</c>，基类 <c>NativeDialog</c> 只有
/// <c>Modal</c>/<c>Title</c>/<c>Visible</c> 三个属性 ——
/// 按钮文案<b>只能</b>从构造函数进去（与 iOS 的 <c>UTType[]</c> 是同一类平台事实）。</description></item>
/// <item><term><c>parent</c></term>
/// <description>对话框的宿主窗口，也只能从构造函数给 —— 旧版 GtkSharp 3.24.24.95 <b>没有绑定</b>
/// <c>gtk_native_dialog_set_transient_for</c>（反射可见那个原生函数指针
/// <c>d_gtk_native_dialog_set_transient_for</c>，但<b>没有</b>对应的公开成员）。
/// 而宿主<b>只有在呈现时才知道</b>（它来自 <c>ShowAsync(owner)</c>，见
/// <see cref="FileDialogHandler.ShowAsync"/>）—— 所以"第一次建对象时还没有宿主"是常态。</description></item>
/// </list>
///
/// <para>
/// <b><c>Action</c> 是可写属性，所以"<see cref="IFileDialog.Mode"/> 变化"其实不必换对象</b>
/// （<c>[实测]</c>：构造时给 <c>Open</c>、构造后再写 <c>Save</c>，
/// 弹出来的 shell 对话框标题是「另存为」而不是「打开」—— 晚写是作数的）。
/// 本桥<b>仍然</b>把 <c>Mode</c> 一起当成"对齐输入"、变化即换对象：
/// 那是为了让"配置 → 原生"只维护<b>一条</b>路径 —— 三个构造期输入任一变化都走
/// "换对象 + 重放全部配置键"，不必分出一支"只写属性就够"的特例。
/// 这是<b>取舍</b>，不是平台约束；记在这里免得后人把它当成漏实现的优化点。
/// </para>
///
/// <para>
/// <b>复用策略</b>：换对象时旧对象<b>直接释放、不留备用</b>；
/// 其余情况一个对象反复 <c>Run()</c>（<c>[实测]</c>：同一个对象第二次 <c>Run()</c>
/// 照样弹得出来、照样返回 <c>Cancel</c>）—— 与 WinForms 的 <c>CommonDialog</c> 同一姿态。
/// </para>
/// </summary>
public sealed class FileChooserNativePlatform : IDisposable
{
    // 当前原生对象"应当是哪个形态/文案/宿主"的依据。它们不等于虚拟视图的当前值 ——
    // 后者归 Core 所有，本类型只记"我手上这个对象是按什么建的"。
    private FileDialogMode _mode = FileDialogMode.Open;
    private string? _acceptLabel;
    private GtkWindow? _parent;

    private FileChooserNative? _native;
    private bool _disposed;

    /// <summary>
    /// 当前原生对话框。<b>首次访问时按记账值创建</b>。
    ///
    /// <para>
    /// <b>为什么是懒创建而不是在构造函数里建</b>：一段 <c>new OpenFileDialog { Mode = Save, … }</c>
    /// 里属性映射的跑法取决于书写顺序，若在构造函数里就建对象，
    /// 一个 <c>Mode = Save</c> 的虚拟视图会先白建一个 <c>Open</c> 形态再立刻换掉。
    /// 懒创建把这件事收敛成"总是先有配置，后有对象"，于是第一个读到本属性的映射
    /// 一次就把形态建对（与 WinForms 的 <c>FileDialogPlatform.Native</c> 同一个理由）。
    /// </para>
    ///
    /// <para>已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 <c>null</c> 是正常的，不是故障。</para>
    /// </summary>
    public FileChooserNative? Native => _disposed ? null : (_native ??= Create());

    /// <summary>
    /// 把原生对象对齐到这三个<b>构造期输入</b>。
    /// <b>返回 <c>true</c> 表示"换了对象"，调用方必须把全部配置属性重放一遍</b> ——
    /// 旧对象上写过的值不会自己搬到新对象上，而属性映射只在属性<b>变化</b>时才跑。
    ///
    /// <para>
    /// <b>为什么"没换对象"也要调用方留意</b>：<see cref="IFileDialog.Mode"/> 是
    /// Mode 相关映射（<c>SuggestedFileName</c> 仅 <c>Save</c> 生效）的前提，
    /// 所以 Mode 变化时即使不换对象也必须重放 —— 本桥把 Mode 一并算作换对象的触发器，
    /// 于是"要重放"与"换了对象"这两件事在这里<b>恰好重合</b>，
    /// 调用方只需认返回值一个信号（理由见类型注释）。
    /// </para>
    /// </summary>
    /// <param name="mode">虚拟视图当前的模式。</param>
    /// <param name="acceptLabel">虚拟视图当前的确认按钮文案（<c>null</c> = 用平台默认）。</param>
    /// <param name="parent">解析出来的宿主窗口，可能为 <c>null</c>（无宿主模态）。</param>
    public bool AlignTo(FileDialogMode mode, string? acceptLabel, GtkWindow? parent)
    {
        if (_disposed) return false;

        // 还没建过对象：改记账值就够了，没有旧对象需要重放
        //（返回 false 是准确的 —— "换了对象"这件事没有发生）。
        if (_native is null)
        {
            _mode = mode;
            _acceptLabel = acceptLabel;
            _parent = parent;
            return false;
        }

        if (_mode == mode
            && string.Equals(_acceptLabel, acceptLabel, StringComparison.Ordinal)
            && ReferenceEquals(_parent, parent))
        {
            return false;
        }

        _mode = mode;
        _acceptLabel = acceptLabel;
        _parent = parent;

        Release();
        return true;
    }

    /// <summary>
    /// 释放当前原生对象（幂等）。由 <c>PlatformView&lt;FileChooserNativePlatform&gt;</c> 的
    /// 释放动作在 <c>DisconnectHandler</c> 时调用。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Release();
    }

    /// <summary>
    /// 释放手上那个原生对话框。
    ///
    /// <para>
    /// ⚠️ <b>只调 <c>Dispose()</c>，绝不加一句 <c>Destroy()</c></b> ——
    /// 这两个在 GTK3 上是<b>同一个动作</b>：<c>gtk_native_dialog_destroy()</c> 的定义就是
    /// "hide + <c>g_object_unref</c>"，而 旧版 GtkSharp 的 <c>Dispose()</c> 也是 unref
    ///（<c>[实测]</c> 反射确认 <c>NativeDialog</c> <b>没有</b>覆写 <c>Dispose(bool)</c>，走的是 <c>GLib.Object</c> 那条）。
    /// 两个都调 = <b>两次 unref</b>。
    /// </para>
    ///
    /// <para>
    /// <c>[实测]</c>（探针的 <c>dispose</c> 模式把四种组合都跑了一遍）：
    /// </para>
    /// <list type="bullet">
    /// <item><c>Destroy()</c> 单独调用 → 之后 <c>Handle</c> <b>仍然非零</b>（悬垂指针），再调一次不报错但语义已错。</item>
    /// <item><c>Dispose()</c> 单独调用 → <c>Handle</c> 归零、可重复调用。<b>本桥就用它。</b></item>
    /// <item><c>Destroy()</c> + <c>Dispose()</c> → 抛不出异常，但 GTK 往 stderr 刷一行
    /// <c>Gtk-CRITICAL: gtk_native_dialog_destroy: assertion 'GTK_IS_NATIVE_DIALOG (self)' failed</c> ——
    /// 那行就是"二次释放"的证据。<b>这种缺陷不会崩、只会静默刷日志</b>，所以只能靠这行来判。</item>
    /// </list>
    /// </summary>
    private void Release()
    {
        _native?.Dispose();
        _native = null;
    }

    /// <summary>
    /// 按记账值建原生对话框。这是"一个契约接口 ↔ 四个原生形态"的<b>唯一</b>映射点。
    /// </summary>
    private FileChooserNative Create()
    {
        // GTK receives a borrowed parent and default title and cancel labels.
        return new FileChooserNative(_parent?.Handle ?? IntPtr.Zero, ToAction(_mode), _acceptLabel);
    }

    /// <summary>
    /// 契约模式 → <c>Gtk.FileChooserAction</c>。这就是那"唯一映射点"本身。
    ///
    /// <para>
    /// <c>CreateFolder</c>（<c>FileChooserAction</c> 的第 4 个取值）<b>刻意不用</b>：
    /// 它对应 GNOME 的"新建文件夹"流程，与契约的三种形态都不等同，凭空用它就是发明语义。
    /// </para>
    /// </summary>
    private static FileChooserAction ToAction(FileDialogMode mode) => mode switch
    {
        FileDialogMode.Save => FileChooserAction.Save,
        FileDialogMode.SelectFolder => FileChooserAction.SelectFolder,
        // 默认落到 Open：枚举将来若加了值，"没覆盖到"也不该变成崩溃
        //（契约接口一律绝不抛，这里按"不给就当作打开"降级）。
        _ => FileChooserAction.Open,
    };
}
