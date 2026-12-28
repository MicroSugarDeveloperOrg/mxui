namespace MicroSugar.Mxui;

/// <summary>
/// 窗口状态跨平台抽象。
/// 注意：WinForms 直接对应 Form.WindowState；
/// WinUI 通过 OverlappedPresenter.SetMaximize/SetMinimize/SetRestore 间接实现。
/// </summary>
public enum WindowState
{
    /// <summary>正常大小。</summary>
    Normal,
    /// <summary>最小化到任务栏。</summary>
    Minimized,
    /// <summary>最大化到屏幕（或所属显示器工作区）。</summary>
    Maximized
}