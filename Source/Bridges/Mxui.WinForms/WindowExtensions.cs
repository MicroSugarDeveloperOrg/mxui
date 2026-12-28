using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 平台专用窗口扩展方法。
/// 这些方法在 WinUI 端无等价实现，不进入 Core 层接口。
/// 使用前请引入命名空间 MicroSugar.Mxui.WinForms。
/// </summary>
public static class WindowExtensions
{
    /// <summary>
    /// 以模态对话框形式显示窗口。
    /// 返回值简化为三态：true 表示 DialogResult 为 OK 或 Yes 或 Retry 或 Ignore；
    /// false 表示 DialogResult 为 Cancel 或 No 或 Abort；null 表示 DialogResult.None。
    /// </summary>
    public static bool? ShowDialog(this IWindow window)
    {
        var form = GetFormOrThrow(window, nameof(ShowDialog));
        if (window is IWindowActivationPolicy { CanActivate: false })
            System.Diagnostics.Debug.WriteLine("A native modal dialog ignores Window.CanActivate.");
        if (form is BufferedForm buffered && !form.Visible && !form.Modal)
            buffered.PrepareActivation(canActivate: true, showActivated: true);
        var windows = MxuiApplication.SharedApplication?.Windows;
        DialogResult result;
        if (windows is null || windows.All.Any(existing => ReferenceEquals(existing, window)))
            result = form.ShowDialog();
        else
        {
            try
            {
                // Match Window.Show: native Load and Activated can run synchronously.
                windows.Register(window);
                result = form.ShowDialog();
            }
            finally
            {
                // A native dialog can leave the modal loop without disposing its Form.
                windows.Unregister(window);
            }
        }
        return result switch
        {
            System.Windows.Forms.DialogResult.OK => true,
            System.Windows.Forms.DialogResult.Yes => true,
            System.Windows.Forms.DialogResult.Retry => true,
            System.Windows.Forms.DialogResult.Ignore => true,
            System.Windows.Forms.DialogResult.No => false,
            System.Windows.Forms.DialogResult.Cancel => false,
            System.Windows.Forms.DialogResult.Abort => false,
            System.Windows.Forms.DialogResult.None => null,
            _ => true
        };
    }

    /// <summary>
    /// 设置窗体的接受按钮和取消按钮（即回车和 ESC 的默认响应）。
    /// 参数 accept 对应回车，参数 cancel 对应 ESC。二者可以为 null 表示不设置。
    /// </summary>
    public static void SetAcceptCancelButtons(this IWindow window, IButton? accept, IButton? cancel)
    {
        var form = GetFormOrThrow(window, nameof(SetAcceptCancelButtons));

        System.Windows.Forms.IButtonControl? acceptNative = null;
        if (accept is not null)
            acceptNative = accept.Handler?.PlatformView?.View as System.Windows.Forms.IButtonControl
                            ?? accept.Handler?.PlatformView?.View as Button;
        form.AcceptButton = acceptNative;

        System.Windows.Forms.IButtonControl? cancelNative = null;
        if (cancel is not null)
            cancelNative = cancel.Handler?.PlatformView?.View as System.Windows.Forms.IButtonControl
                            ?? cancel.Handler?.PlatformView?.View as Button;
        form.CancelButton = cancelNative;
    }

    /// <summary>
    /// 设置窗口透明色键。颜色等于 key 值的区域将变为透明。
    /// key 为 null 表示清除色键并关闭 AllowTransparency。
    ///
    /// <para>
    /// <b>本方法与 <c>Opacity</c> 是本平台仅有的两个允许动 <c>AllowTransparency</c> 的出口</b>
    /// （2026-09 定案）。单独开那个开关而不同时给出 alpha 来源（色键或 <c>Opacity &lt; 1</c>），
    /// 会得到一个"分层却没有 alpha"的窗口 —— <c>GetLayeredWindowAttributes</c> 读出
    /// <c>alpha=0, flags=0</c>，整窗连内容一起透明。
    /// </para>
    /// </summary>
    public static void SetTransparencyKey(this IWindow window, Color? key)
    {
        var form = GetFormOrThrow(window, nameof(SetTransparencyKey));
        if (key is null)
        {
            form.TransparencyKey = Color.Empty;
            form.AllowTransparency = false;
        }
        else
        {
            form.AllowTransparency = true;
            form.TransparencyKey = key.Value;
        }
    }

    /// <summary>
    /// 获取底层 Form 实例。仅用于 WinForms 端高级自定义（例如挂接 WndProc、设置 Owner 等）。
    /// 返回 null 表示窗口不是由 WinForms 桥接层承载。
    /// 使用了本方法的代码不具备跨平台可移植性。
    /// </summary>
    public static Form? GetPlatformForm(this IWindow window)
    {
        if (window?.Handler?.PlatformView?.View is Form form) return form;
        return null;
    }

    private static Form GetFormOrThrow(IWindow window, string operation)
    {
        if (window is null)
            throw new ArgumentNullException(nameof(window));
        var form = window.Handler?.PlatformView?.View as Form;
        if (form is null)
        {
            var actual = window.Handler?.PlatformView?.View?.GetType().FullName ?? "(no platform view)";
            throw new InvalidOperationException(
                operation + " is only valid on windows backed by a WinForms Form. Actual: " + actual);
        }
        return form;
    }
}