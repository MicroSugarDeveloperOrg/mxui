using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Contexts;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Button = System.Windows.Forms.Button;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class TitleBarPlatformTests
{
    [TestMethod]
    public void HiddenRealWindowTracksTitleBandButtonsAndRestoresUserContent()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
            Form? form = null;
            try
            {
                _ = ApplicationBuilder.UseMxuiApp<TestApplication>().UseWinForms().Build();
                var title = new MicroSugar.Mxui.Button { Content = "Business action" };
                var window = new MicroSugar.Mxui.Window { Width = 800, Height = 600, RequestedTitleBarHeight = 64,
                    Content = new MicroSugar.Mxui.Button { Content = "Body" }, TitleBarContent = title };
                form = (Form)window.Handler!.PlatformView!.View!;
                form.PerformLayout();
                List<Button> Captions() => Descendants(form).OfType<Button>().Where(b => b.AccessibleName?.StartsWith("Mxui.TitleBar.", StringComparison.Ordinal) == true).ToList();
                Assert.AreEqual(3, Captions().Count, "A business button must not suppress system actions.");
                Assert.IsTrue(window.TitleBarHeight >= 64);
                var titleNative = (Control)title.Handler!.PlatformView!.View!;
                var bodyNative = (Control)window.Content!.Handler!.PlatformView!.View!;
                var chrome = Captions().OrderBy(button => button.Left).ToArray();
                Assert.AreSame(chrome[0].Parent, titleNative.Parent!.Parent);
                Assert.AreEqual(chrome[0].Left, titleNative.Parent.Right, "Application input must end where caption controls start.");
                Assert.AreEqual(chrome[^1].Parent!.ClientSize.Width, chrome[^1].Right, "Caption controls must reach the window edge.");
                var titleHandle = titleNative.Handle;
                var bodyHandle = bodyNative.Handle;
                window.TitleBarVisibility = WindowTitleBarVisibility.Hidden;
                form.PerformLayout();
                Assert.AreEqual(0d, window.TitleBarHeight);
                Assert.AreEqual(0d, window.TitleBarLayout.Height);
                Assert.AreEqual(0, bodyNative.Parent!.Top, "Hidden title band must not reserve body space.");
                Assert.AreEqual(0, Captions().Count);
                window.TitleBarContent = null;
                Assert.IsNull(titleNative.Parent, "Removing content while hidden must release the native host reference.");
                Assert.IsFalse(titleNative.IsDisposed);
                window.TitleBarContent = title;
                window.TitleBarVisibility = WindowTitleBarVisibility.Visible;
                form.PerformLayout();
                Assert.IsTrue(window.TitleBarHeight >= 64);
                Assert.AreEqual(titleHandle, titleNative.Handle, "Visibility changes preserve the title handler.");
                Assert.AreEqual(bodyHandle, bodyNative.Handle, "Visibility changes preserve the rendering surface.");
                window.TitleBarLayoutMode = WindowTitleBarLayoutMode.Overlay;
                form.PerformLayout();
                Assert.AreEqual(0, bodyNative.Parent!.Top);
                window.TitleBarLayoutMode = WindowTitleBarLayoutMode.Separate;
                form.PerformLayout();
                Assert.IsTrue(bodyNative.Parent!.Top >= 64);
                window.VisibleCaptionButtons = WindowCaptionButtons.Close | WindowCaptionButtons.Minimize;
                Assert.AreEqual(2, Captions().Count);
                window.EnabledCaptionButtons = WindowCaptionButtons.Close;
                Assert.IsFalse(Captions().Single(b => b.AccessibleName == "Mxui.TitleBar.Minimize").Enabled);
                Assert.IsTrue(Captions().Single(b => b.AccessibleName == "Mxui.TitleBar.Close").Enabled);
                var controls = Captions();
                var user = (Control)title.Handler!.PlatformView!.View!;
                window.TitleBarContent = null;
                Assert.IsTrue(controls.All(c => c.IsDisposed));
                Assert.IsFalse(user.IsDisposed, "Returning to system chrome must not dispose user content.");
                Assert.AreEqual(0d, window.TitleBarHeight);
                Assert.AreEqual(default(WindowTitleBarLayout), window.TitleBarLayout);
                window.TitleBarVisibility = WindowTitleBarVisibility.Hidden;
                form.PerformLayout();
                Assert.AreEqual(FormBorderStyle.None, form.FormBorderStyle);
                Assert.AreEqual(0d, window.TitleBarHeight);
                Assert.IsFalse(bodyNative.IsDisposed);
                window.TitleBarVisibility = WindowTitleBarVisibility.Default;
                form.PerformLayout();
                Assert.AreNotEqual(FormBorderStyle.None, form.FormBorderStyle);
                Assert.IsFalse(bodyNative.IsDisposed);
                var nativeBounds = form.Bounds;
                window.TitleBarVisibility = WindowTitleBarVisibility.Hidden;
                Assert.AreEqual(nativeBounds, form.Bounds);
                window.TitleBarVisibility = WindowTitleBarVisibility.Visible;
                Assert.AreEqual(nativeBounds, form.Bounds);
                window.TitleBarVisibility = WindowTitleBarVisibility.Hidden;
                window.TitleBarVisibility = WindowTitleBarVisibility.Default;
                Assert.AreEqual(nativeBounds, form.Bounds);
                window.WindowStyle = WindowStyle.None;
                Assert.AreEqual(FormBorderStyle.None, form.FormBorderStyle);
                window.TitleBarVisibility = WindowTitleBarVisibility.Visible;
                Assert.AreNotEqual(FormBorderStyle.None, form.FormBorderStyle, "Explicit visibility overrides the implicit WindowStyle.None title choice.");
                window.TitleBarVisibility = WindowTitleBarVisibility.Default;
                Assert.AreEqual(FormBorderStyle.None, form.FormBorderStyle);

                window.WindowStyle = WindowStyle.Sizable;
                form.Show();
                var restoreBounds = form.Bounds;
                form.WindowState = FormWindowState.Maximized;
                window.TitleBarContent = title;
                Assert.AreEqual(FormWindowState.Maximized, form.WindowState);
                Assert.AreEqual(Screen.FromHandle(form.Handle).WorkingArea, form.Bounds);
                window.TitleBarContent = null;
                Assert.AreEqual(FormWindowState.Maximized, form.WindowState);
                form.WindowState = FormWindowState.Normal;
                Assert.AreEqual(restoreBounds, form.Bounds, "Changing chrome while maximized must preserve the normal bounds.");
            }
            catch (Exception error) { failure = error; }
            finally
            {
                form?.Dispose();
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "Hidden native title-bar test timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
