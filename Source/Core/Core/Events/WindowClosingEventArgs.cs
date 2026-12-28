namespace MicroSugar.Mxui;

/// <summary>
/// 窗口关闭前事件参数。
/// WinUI 的 Window.Closed 不支持取消 —— 桥接层应传 IsCancelable=false；
/// WinForms 的 Form.FormClosing 支持 e.Cancel —— 桥接层应传 IsCancelable=true。
/// </summary>
public sealed class WindowClosingEventArgs : EventArgs
{
    /// <summary>是否可取消关闭。WinUI=false，WinForms=true。</summary>
    public bool IsCancelable { get; }

    /// <summary>设为 true 可阻止窗口关闭（仅在 IsCancelable=true 时有效）。</summary>
    public bool Cancel { get; set; }

    public WindowClosingEventArgs(bool isCancelable) => IsCancelable = isCancelable;
}