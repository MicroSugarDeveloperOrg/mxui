using System.Reflection;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// 读 GTK 的 <c>GError</c>：判断一个 <see cref="GLib.GException"/> 是不是
/// "用户把对话框关掉了"（而不是"对话框起不来"）。
///
/// <para>
/// <b>为什么单独成一个类型</b>：本桥有<b>两个</b>"等人操作"的对象都要这条判据 ——
/// 文件对话框（<c>FileDialogHandler</c>：取消 / 关掉 = 空结果）与消息框
/// （<c>MessageBoxHandler</c>：Esc / 关窗 = <see cref="MessageBoxResult.None"/>）。
/// 两者的原生域与错误码<b>完全一样</b>（都是 <c>GTK_DIALOG_ERROR</c> 的
/// <c>DISMISSED</c> / <c>CANCELLED</c>），所以只能有一份实现 ——
/// 这段代码里有一处读私有字段的取巧和一条"升级 GirCore 后可整段换掉"的待办，
/// 复制成两份就意味着将来要改两处、且很可能只改一处。
/// </para>
///
/// <para>
/// <b>★ 两个错误码的来处</b>（GTK 源码 <c>gtk/gtkalertdialog.c</c> 的
/// <c>response_cb</c>，<c>[文档]</c>）：
/// </para>
/// <list type="bullet">
/// <item><c>GTK_DIALOG_ERROR_DISMISSED</c>（"Dismissed by user"）——
/// 用户按了 <b>Esc</b> 而 <c>cancel-button</c> 是 <c>-1</c> / 无效索引，
/// 或者用户点了窗口关闭按钮。<b>这正是消息框的 <see cref="MessageBoxResult.None"/></b>。</item>
/// <item><c>GTK_DIALOG_ERROR_CANCELLED</c>（"Cancelled by application"）——
/// 由调用方传进来的 <c>GCancellable</c> 取消。本桥两处<b>都不传</b> cancellable，
/// 所以它今天不可达；但它的语义同样是"没点任何按钮就消失了"，归在一起是对的。</item>
/// </list>
///
/// <para>
/// <b>为什么要读私有字段（本工程唯一的取巧处，值得看完再改）</b>：
/// 本仓库钉住的 <c>GirCore</c> <b>0.8.1</b> 里 <c>GLib.GException</c>
/// <b>没有</b>暴露 <c>ErrorCode</c> / <c>Matches(...)</c>（实测：它的公开成员只有
/// 构造函数与 <c>Dispose</c>），所以错误码只能自己取。上游后来的版本补上了
/// <c>GException.ErrorCode</c> 与 <c>Matches(ErrorCode)</c>（本机实测 0.9.0-preview.1 的程序集里
/// 有 <c>ErrorCode</c> 符号），<b>升到那个版本后本类型可以整段删掉、两处调用点各换成一句
/// <c>exception.Matches(new ErrorCode(...))</c></b>。
/// </para>
///
/// <para>
/// <b>为什么是"只读"而不是"把句柄包成 GLib.Error 再调 Matches"</b>：
/// <c>GLib.Error</c> 的构造函数吃的是 <c>ErrorOwnedHandle</c>，那是<b>转移所有权</b> ——
/// 拿异常还持有着的同一个句柄去建第二个拥有者，两个 SafeHandle 都会去
/// <c>g_error_free</c>，是<b>双重释放</b>。所以只能顺着指针读，不能包。
/// </para>
///
/// <para>
/// <b>读不到时的默认值是"不是关掉"</b>（于是调用方落到 <c>null</c> / "没拿到结果"）。选这个方向的理由：
/// 读失败意味着这个绑定与预期不符，此时把"没拿到结果"当成"用户关掉了"会制造一个假的成功；
/// 而反过来只是把"用户关掉了"多报一次而已。两者都不是真相，但后者不会骗调用方以为用户选过了。
/// </para>
/// </summary>
internal static class GtkDialogError
{
    /// <summary>
    /// GError 在内存里的布局（GLib 的公开 ABI，<c>gerror.h</c>）：
    /// <c>{ GQuark domain; gint code; gchar* message; }</c> ——
    /// 32 位 domain、32 位 code、指针。这里只<b>读</b>前两个字段。
    /// </summary>
    private const int ErrorDomainOffset = 0;
    private const int ErrorCodeOffset = 4;

    /// <summary>
    /// <see cref="GLib.GException"/> 里那个 GError 句柄的私有字段 ——
    /// 用它只是为了<b>只读</b>读 domain / code，见类型注释的说明。
    /// </summary>
    private static readonly FieldInfo? ErrorHandleField =
        typeof(GLib.GException).GetField("_errorHandle", BindingFlags.NonPublic | BindingFlags.Instance);

    /// <summary>
    /// 这次异常是不是"用户把对话框关掉了"（而不是"对话框起不来"）。
    ///
    /// <para>
    /// <b>为什么必须区分</b>：契约把"用户关掉了"（一个明确的答案）和"没拿到结果"（<c>null</c>）
    /// 分得很开，而关掉是<b>最常见</b>的一条路 —— 认错它等于每天都在说假话。
    /// GTK 自己就是这么判的（<c>g_error_matches (error, GTK_DIALOG_ERROR, …)</c>）。
    /// </para>
    /// </summary>
    internal static bool IsDismissed(GLib.GException exception)
    {
        if (ErrorHandleField?.GetValue(exception) is not SafeHandle handle) return false;

        var pointer = handle.DangerousGetHandle();
        if (pointer == IntPtr.Zero) return false;

        // domain 不等就不是"对话框"这一类错误，直接否掉 —— 这一步把
        // "文件读不了"这类同样会抛 GException 的情形挡在外面。
        var domain = unchecked((uint)Marshal.ReadInt32(pointer, ErrorDomainOffset));
        if (domain != GetQuarkValue(Gtk.Functions.DialogErrorQuark())) return false;

        var code = Marshal.ReadInt32(pointer, ErrorCodeOffset);

        // Dismissed = 用户关掉了它（Esc 在 cancel-button 无效时也走这条）；
        // Cancelled = 调用方用 GCancellable 取消了。两者在契约下是同一件事
        // （都是"没点任何按钮就消失了"），所以都收。
        return code == (int)Gtk.DialogError.Dismissed || code == (int)Gtk.DialogError.Cancelled;
    }

    /// <summary>
    /// 把 <c>GLib.Quark</c> 取成它内部的数值。
    ///
    /// <para>
    /// <b>为什么绕 <c>GetHashCode()</c></b>：<c>GLib.Quark</c> 是个只包了一个
    /// <c>uint</c> 的只读结构，公开成员只有 <c>Equals</c> / <c>GetHashCode</c> / <c>ToString</c>
    /// —— 没有取值口（实测）。它的 <c>GetHashCode()</c> 就是那个 uint，
    /// 这一点<b>实测校验过</b>：从一个真实的 Gio 文件错误里读出的 domain 是 116，
    /// 而 <c>Gio.Functions.IoErrorQuark().GetHashCode()</c> 也是 116（该错误确实是
    /// <c>g-io-error-quark</c> 域的）；同时 <c>Gtk.Functions.DialogErrorQuark()</c> 与之不等。
    /// 一旦将来这个隐式约定变了，<see cref="IsDismissed"/> 会退化成"从不认为关掉了"，
    /// 而不是误判 —— 方向是安全的。
    /// </para>
    /// </summary>
    private static uint GetQuarkValue(GLib.Quark quark) => unchecked((uint)quark.GetHashCode());
}
