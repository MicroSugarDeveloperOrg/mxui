#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.GTK4.Rendering.OpenGL;
#else
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
#endif
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.RenderSample.Views.Windows;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, DataRow(false), DataRow(true), TestCategory("GtkDisplay")]
    public void TitleBarVisibilityRetainsContentAndSupportsFirstInstallationAfterShow(bool beforeShow)
    {
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRenderSample()
#if MXUI_TEST_GTK4
            .UseGTK4()
#else
            .UseGTK()
#endif
            .UseRender();
        builder.Build();
        var editor = new DrawingTextBox { Text = "标题显隐后保留的输入", Height = 40 };
        var scene = new DrawingScene { Content = editor };
        using var body = new DrawingContentView(scene);
        using var title = new DrawingContentView(new DrawingScene { Content = new DrawingTextBox { Text = "标题内输入", Height = 36 } });
        using var shell = new MicroSugar.Mxui.Window { Width = 1000, Height = 720, Content = body, RequestedTitleBarHeight = 56 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            if (beforeShow) shell.TitleBarContent = title;
            ShowWindow(window); Settle();
            if (!beforeShow) { shell.TitleBarContent = title; Settle(); }
            var bodyPeer = body.Handler!.PlatformView!.View;
            var titlePeer = title.Handler!.PlatformView!.View;
            Assert.IsTrue(shell.IsTitleBarCustomSupported());
            Assert.IsFalse(shell.GetWindowCapabilities().CustomTitleBarInstallationBlocked);
            Assert.IsTrue(shell.TitleBarHeight >= 56);
            var separateHeight = shell.ClientHeight;
            var band = shell.TitleBarHeight;
            for (var index = 0; index < 3; index++)
            {
                shell.TitleBarVisibility = WindowTitleBarVisibility.Hidden; Settle();
                Assert.AreEqual(0d, shell.TitleBarHeight);
                Assert.IsTrue(shell.ClientHeight > separateHeight + band - 3, "Hidden title must release its body inset.");
                shell.TitleBarVisibility = WindowTitleBarVisibility.Visible; Settle();
                Assert.IsTrue(shell.TitleBarHeight >= 56);
                Assert.AreEqual(separateHeight, shell.ClientHeight, 2d, "Visibility round trips must not drift the client height.");
                Assert.AreSame(bodyPeer, body.Handler!.PlatformView!.View);
                Assert.AreSame(titlePeer, title.Handler!.PlatformView!.View);
                Assert.AreEqual("标题显隐后保留的输入", editor.Text);
            }
            shell.TitleBarLayoutMode = WindowTitleBarLayoutMode.Overlay; Settle();
            Assert.IsTrue(shell.ClientHeight > separateHeight + band - 3);
            shell.TitleBarLayoutMode = WindowTitleBarLayoutMode.Separate; Settle();
            Assert.AreEqual(separateHeight, shell.ClientHeight, 2d);
            shell.WindowStyle = WindowStyle.None; Settle();
            Assert.IsTrue(shell.TitleBarHeight >= 56, "WindowStyle removes native chrome; explicit custom title content is retained.");
            shell.TitleBarVisibility = WindowTitleBarVisibility.Hidden;
            shell.TitleBarContent = null; Settle();
            Assert.AreEqual(0d, shell.TitleBarHeight);
            shell.TitleBarVisibility = WindowTitleBarVisibility.Default; Settle();
            Assert.IsFalse(window.Decorated, "Default must honor WindowStyle.None.");
            shell.WindowStyle = WindowStyle.Sizable; Settle();
            shell.TitleBarContent = title; Settle();
            Assert.IsTrue(shell.TitleBarHeight >= 56);
            Assert.AreEqual("标题显隐后保留的输入", editor.Text);
            Assert.IsNull(body.LastRenderError, body.LastRenderError?.ToString());
            Assert.IsNull(title.LastRenderError, title.LastRenderError?.ToString());
        }
        finally
        {
            HideWindow(window); window.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }
    [TestMethod, TestCategory("GtkDisplay")]
    public void WindowsDefaultCaptionTracksRepeatedThemeSwitchAndRemap()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Win32 non-client caption regression.");
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        var builder = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRenderSample()
#if MXUI_TEST_GTK4
            .UseGTK4()
#else
            .UseGTK()
#endif
            .UseRender();
        var app = builder.Build();
        using var shell = new MicroSugar.Mxui.Window { Width = 900, Height = 650, Title = "Native caption regression", Content = new DrawingContentView(new DrawingScene()) };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            ShowWindow(window); Settle();
            for (var index = 0; index < 12; index++)
            {
                var dark = index % 2 == 0;
                app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
                Settle(); Check(dark);
                if (index == 4) { HideWindow(window); ShowWindow(window); Settle(); Check(dark); }
            }
            void Check(bool dark)
            {
#if MXUI_TEST_GTK4
                var handle = CaptionWindowHandle(window.GetSurface()!.Handle.DangerousGetHandle());
#else
                var handle = CaptionWindowHandle(window.Window.Handle);
#endif
                Assert.AreNotEqual(nint.Zero, handle);
                Assert.AreEqual(0, ReadCaptionDarkMode(handle, 20, out var enabled, sizeof(int)));
                // Forced colors keep the system-accessible caption.
                var highContrast = app.GetSystemUiPreferences().Current.ForcedColors == true;
                Assert.AreEqual(dark && !highContrast ? 1 : 0, enabled);
            }
        }
        finally
        {
            HideWindow(window); window.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }
#if MXUI_TEST_GTK4
    [System.Runtime.InteropServices.DllImport("libgtk-4-1.dll", EntryPoint = "gdk_win32_surface_get_handle", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
#else
    [System.Runtime.InteropServices.DllImport("libgdk-3-0.dll", EntryPoint = "gdk_win32_window_get_handle", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
#endif
    private static extern nint CaptionWindowHandle(nint surface);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int ReadCaptionDarkMode(nint window, int attribute, out int value, int size);
}
