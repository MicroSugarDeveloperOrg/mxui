using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 自定义标题栏的"标题带宿主"，同时承担整条标题带的拖拽语义。
///
/// <para>
/// <b>为什么需要这个类</b>：无边框窗口（<c>FormBorderStyle.None</c>）没有任何区域
/// 具备系统拖拽语义 —— 用户按住标题带拖动窗口这件事必须在客户区里自己实现。
/// WinUI 有 <c>SetTitleBar</c>、macOS 有 <c>mouseDownCanMoveWindow</c>、GTK 的
/// HeaderBar 自带拖拽，而 WinForms <b>没有公开的等价 API</b>。
/// </para>
///
/// <para>
/// <b>做法：把命中区域"假装"成非客户区</b>。系统本来就会为标题栏（非客户区）做拖拽、
/// 双击最大化、右键系统菜单这三件事 —— 只是无边框窗口的整个客户区都被算作"客户区"，
/// 系统无从下手。于是这里在 <c>WM_NCHITTEST</c> 里把宿主空白处的命中结果从
/// <c>HTCLIENT</c> 改成 <c>HTCAPTION</c>，系统就把那一块当作标题栏，上面三件事
/// 全部由系统原生接管（含拖动时的窗口对齐 / Aero Snap，这是自己算鼠标位移做不到的）。
/// </para>
///
/// <para>
/// <b>为什么不用"自己处理 MouseDown + 拖动位移"</b>：那条路要自己处理按下/移动/抬起、
/// 多屏 DPI 切换、拖动阈值、Aero Snap 吸附 —— 而这些正是 <c>HTCAPTION</c> 免费给出的。
/// 用系统能力，行为与原生标题栏天然一致，也不会在系统改拖拽手势时失效。
/// </para>
///
/// <para>
/// <b>子控件的点击不受影响</b>：<c>WM_NCHITTEST</c> 里一旦命中子控件（如标题带里的
/// 按钮）就<b>直接返回</b>、不改判，命中测试随即落到那个子控件上，点击正常送达。
/// 只有"落在宿主自身空白处"的命中才被改判成 caption —— 这正是"空白拖动、按钮可点"
/// 的分工，与 WinUI <c>SetTitleBar</c> 的语义一致。
/// </para>
/// </summary>
internal sealed class TitleBarDragPanel : Panel
{
    const int WM_NCHITTEST = 0x0084;
    const int HTCLIENT = 1;
    const int HTCAPTION = 2;

    public TitleBarDragPanel()
    {
        // 标题带通常是纯色或透明，重绘压力小；但仍开双缓冲 —— 拉伸窗口时
        // 标题带与内容区是一起重排的，不双缓冲会闪（与 BufferedPanel 同一条理由）。
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg != WM_NCHITTEST) return;
        // 只有"落在本控件自身、且没被子控件截胡"的命中才需要改判：
        // 已是由子控件处理的命中（HTCLIENT 之外的结果，或落点在某个子控件里）
        // 必须原样放行，否则标题带里的按钮就点不动了。
        if ((int)m.Result != HTCLIENT) return;

        if (IsOverInteractiveChild(m.LParam)) return;

        m.Result = HTCAPTION;
    }

    /// <summary>
    /// 命中点是否落在某个可见的交互子控件上。屏幕坐标 → 本控件坐标后逐个子控件比对；
    /// 只查一层（标题带内的控件通常是按钮 / 文本，文本不参与命中，交给父级拖动）。
    /// </summary>
    bool IsOverInteractiveChild(nint lParam)
    {
        int sx = unchecked((short)(long)lParam);
        int sy = unchecked((short)((long)lParam >> 16));

        foreach (Control child in Controls)
        {
            if (!child.Visible) continue;
            var bounds = child.RectangleToScreen(child.ClientRectangle);
            if (bounds.Contains(sx, sy)) return true;
        }
        return false;
    }
}
