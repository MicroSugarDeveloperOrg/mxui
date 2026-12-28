namespace MicroSugar.Mxui;

/// <summary>
/// 应用级系统托盘图标。
/// 它有平台呈现，但不参与窗口的视觉树和布局。
/// </summary>
public interface ITrayIcon : IVirtualView, IDisposable
{
    ImageSource? Icon { get; set; }
    string ToolTip { get; set; }
    bool IsVisible { get; set; }
    ITrayMenu Menu { get; }
    void OnActivated(EventArgs e);
}

public interface ITrayMenu
{
    IList<ITrayMenuItemBase> Items { get; }
}

public interface ITrayMenuItemBase { }

public interface ITrayMenuItem : ITrayMenuItemBase
{
    string Text { get; set; }
    bool IsEnabled { get; set; }
    bool IsChecked { get; set; }
    System.Windows.Input.ICommand? Command { get; set; }
    IList<ITrayMenuItemBase> Items { get; }
}

public interface ITrayMenuSeparator : ITrayMenuItemBase { }
