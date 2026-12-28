using System.Reflection;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using GtkWidget = MicroSugar.Mxui.GTK.Native.Gtk.Widget;
using Abi = MicroSugar.Mxui.GTK.Native.Abi;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void ActivatingWindowKeepsMenuOnFocusedDrawingArea()
    {
        WithDrawingWindow(false, (shell, scene, button, handle) =>
        {
            using var menu = new DrawingMenuFlyout();
            menu.Items.Add(new DrawingMenuItem { Header = "Run" });
            if (Abi.gtk_window_is_active(handle) != 0) Assert.Inconclusive("This window system activated the window on Show.");
            Assert.IsTrue(menu.ShowAt(button));
            Assert.IsTrue(menu.IsOpen);
            Abi.gtk_window_present(handle);
            Settle();
            Assert.AreNotEqual(0, Abi.gtk_window_is_active(handle));
            Assert.IsTrue(menu.IsOpen, "Toplevel activation must not dismiss the drawing area's menu.");
            menu.Close();
        });
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void InstallingTitleBarKeepsBodyAndPlayback()
    {
        WithDrawingWindow(true, (shell, scene, button, handle) =>
        {
            using var first = new DrawingContentView(new DrawingScene { Content = new DrawingButton { Content = "First title" } });
            using var second = new DrawingContentView(new DrawingScene { Content = new DrawingButton { Content = "Second title" } });
            var child = Abi.gtk_bin_get_child(handle);
            using var playback = scene.Decorations.StartSubtree(button, new[] {
                DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                    new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .2) }, TimeSpan.FromSeconds(20)))
            });
            Settle();
            void Check(string step, Action change)
            {
                var position = playback.Position;
                change();
                Settle();
                TestContext.WriteLine($"{step}: {shell.ClientWidth}x{shell.ClientHeight} title={shell.TitleBarHeight} contentHeight={shell.TitleBarLayout.ContentBounds.Height} state={playback.State} time={playback.Position}");
                Assert.AreNotEqual(DrawingDecorationState.Stopped, playback.State, step);
                Assert.IsTrue(playback.Position > position, step);
                Assert.AreEqual(child, Abi.gtk_bin_get_child(handle), step);
                var bodyWidget = ((GtkWidget)shell.Content!.Handler!.PlatformView!.View!).Handle;
                Assert.AreEqual(shell.ClientHeight * Abi.gtk_widget_get_allocated_width(bodyWidget) / shell.ClientWidth,
                    Abi.gtk_widget_get_allocated_height(bodyWidget), 1d, $"{step}: the body must fill the client area.");
                if (shell.TitleBarContent is { } title)
                {
                    Assert.IsTrue(shell.TitleBarLayout.ContentBounds.Height > 1, step);
                    var widget = ((GtkWidget)title.Handler!.PlatformView!.View!).Handle;
                    var host = Abi.gtk_widget_get_parent(widget);
                    Assert.AreNotEqual(IntPtr.Zero, host, step);
                    Assert.AreNotEqual(0, Abi.gtk_widget_get_mapped(widget), step);
                    Assert.AreEqual(Abi.gtk_widget_get_allocated_width(host), Abi.gtk_widget_get_allocated_width(widget), step);
                    Assert.AreEqual(Abi.gtk_widget_get_allocated_height(host), Abi.gtk_widget_get_allocated_height(widget), step);
                }
            }
            Check("install", () => shell.TitleBarContent = first);
            Check("replace", () => shell.TitleBarContent = second);
            Check("maximize", () => Abi.gtk_window_maximize(handle));
            Check("restore", () => Abi.gtk_window_unmaximize(handle));
            Check("remove", () => shell.TitleBarContent = null);
        });
    }

    private static void WithDrawingWindow(bool activate, Action<Window, DrawingScene, DrawingButton, IntPtr> verify)
    {
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRenderSample().UseGTK().UseRender().Build();
            using var scene = new DrawingScene(null);
            using var styles = AntDesignStyles.Attach(scene);
            var button = new DrawingButton { Content = "Actions", Width = 140, Height = 60 };
            scene.Content = button;
            using var body = new DrawingContentView(scene);
            using var shell = new Window { Title = "GTK3 activation and title", Width = 480, Height = 360,
                ShowActivated = activate, Content = body, RequestedTitleBarHeight = 52 };
            shell.Show();
            Settle();
            try { verify(shell, scene, button, ((Gtk.Window)shell.Handler!.PlatformView!.View!).Handle); }
            finally { shell.Close(); Settle(); }
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }
}
