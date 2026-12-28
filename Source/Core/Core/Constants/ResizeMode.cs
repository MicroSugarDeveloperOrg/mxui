namespace MicroSugar.Mxui;

/// <summary>
/// 窗口尺寸调整模式跨平台抽象。
/// WinForms 通过 FormBorderStyle + MaximizeBox/MinimizeBox 组合；
/// WinUI 通过 OverlappedPresenter.IsResizable/IsMaximizable/IsMinimizable 组合。
/// </summary>
public enum ResizeMode
{
    /// <summary>不可调整大小，也不可最小化/最大化。</summary>
    NoResize,
    /// <summary>不可调整大小，但可最小化（通常不可最大化）。</summary>
    CanMinimize,
    /// <summary>可自由调整大小、最小化、最大化。</summary>
    CanResize
}