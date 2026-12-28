using System.ComponentModel;

namespace MicroSugar.Mxui;

/// <summary>Native window metrics form one allocation. Keep their property notifications
/// synchronous while laying out the final title/client dimensions once.</summary>
public static class WindowLayout
{
    public static IDisposable? BeginUpdate(IWindow window)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        if (window is not ISupportInitialize target) return null;
        target.BeginInit();
        return new Update(target);
    }
    /// <summary>Lets a content-sized window use its backend's layout metrics before first presentation.</summary>
    public static void PrepareFirstShow(IWindow window)
    {
        if (window is { IsVisible: false, WindowState: WindowState.Normal } &&
            window is IWindowSizeToContent { SizeToContent: not SizeToContent.Manual } &&
            window.Content is IWindowProvisionalContentMeasure content)
            content.PrepareFirstShow();
    }

    private sealed class Update(ISupportInitialize target) : IDisposable
    {
        private ISupportInitialize? _target = target;
        public void Dispose()
        { var target = _target; _target = null; target?.EndInit(); }
    }
}
