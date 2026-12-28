namespace MicroSugar.Mxui;

/// <summary>Default preserves the platform's existing chrome; explicit values apply to the application title band.</summary>
public enum WindowTitleBarVisibility { Default, Visible, Hidden }

/// <summary>Optional for third-party IWindow implementations, which retain Default behavior when absent.</summary>
public interface IWindowTitleBarVisibility
{
    WindowTitleBarVisibility TitleBarVisibility { get; set; }
}
