namespace MicroSugar.Mxui;

/// <summary>
/// 窗口启动位置跨平台抽象。
/// WinForms 原生支持 Form.StartPosition；
/// WinUI 不直接支持 CenterScreen/CenterParent，需要在启动前手动计算坐标。
/// </summary>
public enum StartPosition
{
    /// <summary>由 X/Y 属性指定。</summary>
    Manual,
    /// <summary>居中到所属显示器的工作区中心。</summary>
    CenterScreen,
    /// <summary>居中到父窗口中心。如果没有 Owner，则退化为 CenterScreen。</summary>
    CenterParent
}