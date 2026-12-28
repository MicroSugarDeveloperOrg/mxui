namespace MicroSugar.Mxui;

/// <summary>
/// 「<b>这个窗口</b>换屏了」的载荷：改由 <see cref="IWindow.CurrentDisplayChanged"/> 送出。
///
/// <para>
/// <b>与 <see cref="DisplayChangedEventArgs"/> 的分工</b>（两个事件的层级不同，别混用）：
/// <list type="bullet">
/// <item><see cref="DisplayChangedEventArgs"/> 来自
/// <see cref="IDisplayProvider.Changed"/> —— <b>进程级</b>的"显示器配置变了"
/// （拔插 / 改分辨率 / 改缩放），与窗口无关，所以它是<b>应用上的一份</b>。</item>
/// <item>本类型来自 <see cref="IWindow.CurrentDisplayChanged"/> —— <b>窗口级</b>的
/// "这个窗口从一块屏跑到另一块屏了"（跨屏拖动、或系统把窗口挪走）。
/// 这是<b>每个窗口各自一份</b>的事实：多窗口应用里两个窗口可以同时待在不同的屏上，
/// 所以它不可能、也不应该被合并成进程级事件。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>两个属性都非 <c>null</c></b>：本事件只在"前后都解析出了具体的屏、且两块屏不同"
/// 时才触发 —— 平台报不出当前屏（<c>null</c>）时<b>不报</b>本事件。
/// 理由是"报不出来"与"换屏了"是两件事：前者是能力缺口，把它伪装成一次"变化"
/// 会让订阅方拿到一对 <c>null</c> / 空的 Display 去做无意义的分支判断。
/// </para>
/// </summary>
public sealed class CurrentDisplayChangedEventArgs : EventArgs
{
    /// <summary>窗口<b>现在</b>所在的那块屏。</summary>
    public Display Display { get; }

    /// <summary>窗口<b>之前</b>所在的那块屏。</summary>
    public Display Previous { get; }

    public CurrentDisplayChangedEventArgs(Display display, Display previous)
    {
        Display = display ?? throw new ArgumentNullException(nameof(display));
        Previous = previous ?? throw new ArgumentNullException(nameof(previous));
    }
}
