namespace MicroSugar.Mxui.DrawControls;

public enum DrawingPageCacheMode { None, Retain }
public enum DrawingNavigationMode { New, Back, Forward, Refresh }
public interface IDrawingNavigationHost
{
    string? CurrentRoute { get; }
    bool CanGoBack { get; }
    bool CanGoForward { get; }
    bool Navigate(string route, object? parameter = null);
    bool GoBack();
    bool GoForward();
    void ClearHistory();
}
public sealed class DrawingNavigatingEventArgs(string route, object? parameter, DrawingNavigationMode mode) : EventArgs
{
    public string Route { get; } = route;
    public object? Parameter { get; } = parameter;
    public DrawingNavigationMode Mode { get; } = mode;
    public bool Cancel { get; set; }
}
