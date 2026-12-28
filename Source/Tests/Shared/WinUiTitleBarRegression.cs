using Microsoft.UI.Xaml;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.RenderSample.Views.Windows;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.WinUI;

#if MXUI_SAMPLE_SKIA_GPU
namespace MicroSugar.Mxui.RenderSample.Skia.WinUI;
#else
namespace MicroSugar.Mxui.RenderSurface.WinUI;
#endif

// Run against the normal full gallery, with its ordinary window exit policy.
internal static class WinUiTitleBarRegression
{
    internal static async Task RunAsync(IMxuiApplication app)
    {
        var log = Path.Combine(Path.GetTempPath(), "mxui-winui-titlebar-regression.log");
        File.WriteAllText(log, "START\n");
        try
        {
            var owner = (MicroSugar.Mxui.Window)app.MainView!;
            var ownerNative = ((WindowHandler)owner.Handler!).PlatformView.View!;
            var ownerRoot = ownerNative.Content;
            var ownerBody = (FrameworkElement)owner.Content!.Handler!.PlatformView!.View!;
            var ownerBounds = ownerNative.AppWindow.Size;
            var originalTitle = owner.TitleBarContent;
            using (var customTitle = new DrawingContentView(new DrawingScene { Content = new DrawingTextBlock { Text = "Title" } }))
            {
                var unloads = 0;
                Microsoft.UI.Xaml.RoutedEventHandler trackUnload = (_, _) => unloads++;
                ownerBody.Unloaded += trackUnload;
                try
                {
                    for (var index = 0; index < 2; index++)
                    {
                        owner.TitleBarContent = customTitle;
                        await Settle();
                        Require(ownerNative.ExtendsContentIntoTitleBar && ownerBody.IsLoaded && ReferenceEquals(ownerRoot, ownerNative.Content),
                            "Installing a custom title must leave the main window's original body mounted.");
                        owner.TitleBarContent = originalTitle;
                        await Settle();
                        Require(!ownerNative.ExtendsContentIntoTitleBar && ownerNative.AppWindow.Title == owner.Title &&
                                ownerNative.AppWindow.Size.Equals(ownerBounds) && unloads == 0,
                            "Returning to the system title must restore the caption and preserve the body and window size.");
                    }
                }
                finally
                {
                    owner.TitleBarContent = originalTitle;
                    ownerBody.Unloaded -= trackUnload;
                }
            }
            var originalVariant = app.RequestedThemeVariant;
            var bar = ownerNative.AppWindow.TitleBar;
            try
            {
                for (var index = 0; index < 12; index++)
                {
                    var dark = index % 2 == 0;
                    app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
                    await Settle();
                    File.AppendAllText(log, "default caption theme " + index + "\n");
                    Require(bar.PreferredTheme == (dark ? Microsoft.UI.Windowing.TitleBarTheme.Dark : Microsoft.UI.Windowing.TitleBarTheme.Light),
                        "The default caption lost its application theme.");
                    var background = bar.ButtonBackgroundColor;
                    var foreground = bar.ButtonForegroundColor;
                    File.AppendAllText(log, $"caption colors: theme={bar.PreferredTheme}; background={background}; foreground={foreground}\n");
                    if (background is { } bg && foreground is { } fg)
                        Require(dark ? fg.R + fg.G + fg.B > bg.R + bg.G + bg.B : fg.R + fg.G + fg.B < bg.R + bg.G + bg.B,
                            "Native caption button foreground/background lost theme contrast.");
                }
                var custom = Windows.UI.Color.FromArgb(255, 70, 100, 130);
                bar.ButtonBackgroundColor = custom;
                app.RequestedThemeVariant = ThemeVariant.Dark; await Settle();
                app.RequestedThemeVariant = ThemeVariant.Light; await Settle();
                Require(bar.ButtonBackgroundColor == custom, "Explicit native caption colors must survive theme changes.");
                bar.ButtonBackgroundColor = null;
            }
            finally { app.RequestedThemeVariant = originalVariant; }
            var window = new TitleBarSampleWindow(owner);
            var body = (DrawingContentView)window.Content!;
            var native = ((WindowHandler)window.Handler!).PlatformView.View!;
            var contentRoot = native.Content;
            var bodyElement = (FrameworkElement)body.Handler!.PlatformView!.View!;
            var bodyUnloads = 0;
            bodyElement.Unloaded += (_, _) => bodyUnloads++;
            var ownerClosed = false;
            owner.Closed += (_, _) => ownerClosed = true;
            void Check(string step)
            {
                var root = native.Content as FrameworkElement;
                var bodyRoot = body.Handler?.PlatformView?.View as FrameworkElement;
                File.AppendAllText(log, $"{step}: root={root?.GetType().Name} {root?.ActualWidth}x{root?.ActualHeight}, body={bodyRoot?.ActualWidth}x{bodyRoot?.ActualHeight}, loaded={bodyRoot?.IsLoaded}, error={body.LastRenderError}\n");
                Require(root is { IsLoaded: true } && bodyRoot is { IsLoaded: true, ActualWidth: > 400, ActualHeight: > 400 }, "The full title-bar window body is no longer visible.");
                Require(body.LastRenderError is null, "The body renderer failed: " + body.LastRenderError);
                Require(ReferenceEquals(contentRoot, native.Content) && bodyUnloads == 0, "Title-bar switching detached the body surface.");
                Require(!ownerClosed, "The gallery owner closed during the title-bar switch.");
            }
            window.Show();
            await Settle();
            Check("custom");
            for (var index = 0; index < 3; index++)
            {
                window.Model.CustomContent = false;
                await Settle();
                Check("system " + index);
                Require(!native.ExtendsContentIntoTitleBar, "The system title bar was not restored.");
                window.Model.CustomContent = true;
                await Settle();
                Check("custom " + index);
            }
            window.Model.CustomContent = false;
            await Settle();
            Check("system before close");
            window.Close();
            await Settle();
            Require(!ownerClosed && ownerNative.Content is FrameworkElement { IsLoaded: true }, "Closing the title-bar child closed its owner.");
            Require(app.Windows.All.Contains(owner) && !app.Windows.All.Contains(window), "Window registration was not preserved.");
            File.AppendAllText(log, "PASS: repeated title-bar and native theme switches, explicit color preservation, body layout/render health and independent child close.\n");
        }
        catch (Exception error)
        {
            File.AppendAllText(log, "FAIL: " + error);
            throw;
        }
    }
    private static Task Settle() => Task.Delay(400);
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
