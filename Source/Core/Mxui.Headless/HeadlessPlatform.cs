using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Headless;

public sealed class HeadlessOptions
{
    public Size ScreenSize { get; set; } = new(1280, 800);
    public double Scale { get; set; } = 1;
    public ThemeVariant SystemTheme { get; set; } = ThemeVariant.Light;
}

public static class HeadlessApplicationExtensions
{
    public static ApplicationBuilder UseHeadless(this ApplicationBuilder builder, Action<HeadlessOptions>? configure = null)
        => builder.UsePlatform("Headless", b =>
        {
            var options = new HeadlessOptions();
            configure?.Invoke(options);
            if (!(options.Scale > 0 && options.Scale <= float.MaxValue && options.ScreenSize.Width > 0 && options.ScreenSize.Height > 0))
                throw new ArgumentOutOfRangeException(nameof(configure));
            // Build invokes the life cycle factory before attaching handlers and services.
            HeadlessPlatform platform = null!;
            b.Use(() => platform = new HeadlessPlatform(options))
                .UseViewHandler(() => platform)
                .UseMultiWindow().UseDispatcher<SynchronizationContextDispatcher>()
                .UseDisplays(() => platform).UseSystemTheme(() => platform).UseClipboard(() => new MemoryClipboard());
        });
}

internal sealed class MemoryClipboard : IClipboardProvider
{
    private string? _text;
    private ClipboardImage? _image;
    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;
    public bool IsChangedNotificationSupported => true;
    public event EventHandler? Changed;
    public Task<string?> GetTextAsync() => Task.FromResult(_text);
    public Task<ClipboardImage?> GetImageAsync() => Task.FromResult(_image);
    public Task<bool> SetTextAsync(string? text)
    {
        _text = text;
        _image = null;
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(true);
    }
    public Task<bool> SetImageAsync(ClipboardImage image)
    {
        _text = null;
        _image = image;
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(true);
    }
    public void StartWatching() { }
    public void StopWatching() { }
}

internal sealed class HeadlessPlatform(HeadlessOptions options) : ViewHandlerProviderBase, IBlockingLifeCycle,
    IDisplayProvider, ISystemThemeProvider
{
    private readonly Display _display = new("headless", true, new Rect(0, 0, options.ScreenSize.Width, options.ScreenSize.Height),
        null, (float)options.Scale);
    internal Action? Ready { get; set; }
    private readonly TaskCompletionSource<bool> _shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal HeadlessDialogs Dialogs { get; } = new();
    public bool IsSupported => true;
    public IReadOnlyList<Display> GetAllDisplays() => new[] { _display };
    public Display? FromPoint(double logicalX, double logicalY) =>
        logicalX >= 0 && logicalY >= 0 && logicalX < _display.Bounds.Width && logicalY < _display.Bounds.Height ? _display : null;
    public SystemTheme? GetCurrentTheme() => options.SystemTheme.Equals(ThemeVariant.Dark) ? SystemTheme.Dark : SystemTheme.Light;
    public void StartWatching() { }
    public void StopWatching() { }
    event EventHandler<DisplayChangedEventArgs>? IDisplayProvider.Changed { add { } remove { } }
    event EventHandler<ThemeChangedEventArgs>? ISystemThemeProvider.Changed { add { } remove { } }
    public Task<bool> OnStarting() => Task.FromResult(true);
    public Task<bool> OnStopping() => Task.FromResult(true);
    public Task<bool> OnStopped() => Task.FromResult(true);
    public Task<bool> RunMessageLoop(IVirtualView mainView, Action? onRunning = null)
    {
        if (mainView is IWindow window) window.Show();
        onRunning?.Invoke();
        Ready?.Invoke();
        return _shutdown.Task;
    }

    public void RequestShutdown() => _shutdown.TrySetResult(true);

    protected override IViewHandler? OnCreateViewHandler(Type type)
        => typeof(IFileDialog).IsAssignableFrom(type) || typeof(IMessageBox).IsAssignableFrom(type)
            ? new DialogHandler(Dialogs) : new Handler(options, _display);

    private sealed class DialogHandler(HeadlessDialogs dialogs) : Handler(null, null), IFileDialogPresenter, IMessageBoxPresenter
    {
        Task<FileDialogResult?> IFileDialogPresenter.ShowAsync(IVirtualView? owner)
            => Task.FromResult<FileDialogResult?>(dialogs.Show((IFileDialog)VirtualView!));
        Task<MessageBoxResult?> IMessageBoxPresenter.ShowAsync(IVirtualView? owner)
            => Task.FromResult<MessageBoxResult?>(dialogs.Show((IMessageBox)VirtualView!));
    }

    internal class Handler(HeadlessOptions? settings, Display? display) : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        internal HeadlessSceneHost? Host { get; private set; }
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        private bool _shown;
        internal bool Blocked { get; private set; }
        public void UpdateValue(string property)
        {
            if (VirtualView is IWindow window && property == nameof(IWindow.Content) && _shown)
                Mount(window);
        }
        private static IEnumerable<DrawingScene> Scenes(IVirtualView? view)
        {
            if (view is DrawingContentView { Content: DrawingScene scene }) yield return scene;
            if (view is IPanel panel)
                foreach (var child in panel.Children)
                    foreach (var nested in Scenes(child)) yield return nested;
        }

        private void Mount(IWindow window)
        {
            Host?.Dispose();
            Host = null;
            var scene = Scenes(window.Content).SingleOrDefault();
            var size = settings!.ScreenSize;
            var width = window.Width > 0 ? window.Width : size.Width;
            var height = window.Height > 0 ? window.Height : size.Height;
            window.ClientWidth = width;
            window.ClientHeight = height;
            if (window.Content is IView root)
            {
                root.Measure(width, height);
                root.Arrange(new Rect(0, 0, width, height));
            }
            if (scene != null) Host = new HeadlessSceneHost(scene, new Size(width, height), settings.Scale);
        }
        public void DisconnectHandler()
        {
            Host?.Dispose();
            Host = null;
            VirtualView = null;
        }
        public bool Invoke(string command, object? args = null)
        {
            if (VirtualView is not IWindow window) return false;
            switch (command)
            {
                case nameof(IWindow.GetDisplayDensity) when args is DisplayDensityRequest density:
                    density.SetResult(display!.Density);
                    return true;
                case nameof(IWindow.GetCurrentDisplay) when args is CurrentDisplayRequest current:
                    current.SetResult(display);
                    return true;
                case WindowInputBlockRequest.Command when args is WindowInputBlockRequest block:
                    Blocked = block.BlockedBy != null;
                    return true;
                case nameof(IWindow.Show):
                    _shown = true;
                    if (Host == null) Mount(window);
                    window.OnPlatformInitialized();
                    window.OnShown(EventArgs.Empty);
                    window.OnActivated(EventArgs.Empty);
                    return true;
                case nameof(IWindow.Activate): window.OnActivated(EventArgs.Empty); return true;
                case nameof(IWindow.Hide): window.OnHidden(EventArgs.Empty); return true;
                case nameof(IWindow.Close):
                    var closing = new WindowClosingEventArgs(isCancelable: true);
                    window.OnClosing(closing);
                    if (closing.Cancel) return true;
                    _shown = false;
                    Host?.Dispose();
                    Host = null;
                    window.OnHidden(EventArgs.Empty);
                    window.OnClosed(EventArgs.Empty);
                    return true;
                default: return false;
            }
        }
    }
}
