using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample.Views.Windows;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class RenderSampleTitleBarTests
{
    [TestMethod]
    public void CompiledSampleRetainsTitleEditorAndUpdatesWindowOptions()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
            Form? form = null;
            try
            {
                _ = ApplicationBuilder.UseMxuiApp<TestApplication>().UseWinForms().UseRender().UseAntDesignTheme().Build();
                var window = new TitleBarSampleWindow();
                form = (Form)window.Handler!.PlatformView!.View!;
                form.PerformLayout();
                window.Measure(1040, 820);
                window.Arrange(new Rect(0, 0, 1040, 820));
                var model = window.Model;
                var title = window.TitleBarContent;
                Assert.AreEqual(1040d, window.Width);
                Assert.AreEqual(820d, window.Height);
                Assert.AreEqual(48d, window.RequestedTitleBarHeight);
                var originalBody = window.Content;
                using var inputScene = new DrawingScene { NeedsWindowInputRegion = () => true };
                var inputNode = new DrawingBorder();
                DrawingWindow.SetInputRole(inputNode, DrawingWindowInputRole.Include);
                inputScene.Content = inputNode;
                DrawingOffscreenRenderer.Render(inputScene.CreateRenderer(), new WinFormsDrawingSnapshotBackend(),
                    new DrawingSnapshotOptions(new MicroSugar.Mxui.Size(1040, 772)));
                using var bodyView = new DrawingContentView(inputScene);
                window.AutoInputRegion = true;
                window.Content = bodyView;
                window.Measure(1040, 820); window.Arrange(new Rect(0, 0, 1040, 820));
                Assert.IsTrue(WindowInputRegions.GetEffective(window)!.Primitives.Count > 0);
                var explicitRegion = new WindowInputRegion(new WindowShapeRectangle(new Rect(0, 0, .1, .1)));
                window.InputRegion = explicitRegion;
                Assert.AreSame(explicitRegion, WindowInputRegions.GetEffective(window));
                window.InputRegion = null;
                window.Content = null;
                Assert.AreEqual(0, WindowInputRegions.GetEffective(window)!.Primitives.Count, "Temporary removal must revoke the old input contribution.");
                window.Content = bodyView;
                Assert.IsTrue(WindowInputRegions.GetEffective(window)!.Primitives.Count > 0, "Reattachment must restore the retained contribution without application maintenance.");
                window.AutoInputRegion = false;
                window.Content = originalBody;
                Assert.IsInstanceOfType<DrawingContentView>(title);
                Assert.IsInstanceOfType<DrawingContentView>(window.Content);
                Assert.IsTrue(model.CanHideClose);
                Assert.IsFalse(model.CanPlaceButtons, "Windows must not advertise macOS placement support.");
                var scene = (DrawingScene)((DrawingContentView)title!).Content!;
                var header = scene.Children.OfType<TitleBarSampleHeader>().Single();
                var editor = (DrawingTextBox)DrawingTree.FindName(header, "TitleEditor")!;
                editor.Text = "保留搜索内容";
                Assert.AreEqual(editor.Text, model.SearchText, "Compiled two-way binding must reach the model.");
                model.TitleBarVisible = false;
                form.PerformLayout();
                Assert.AreEqual(0d, window.TitleBarHeight);
                model.TitleBarVisible = true;
                form.PerformLayout();
                Assert.IsTrue(window.TitleBarHeight > 0);
                Assert.AreEqual("保留搜索内容", editor.Text);
                model.HeaderCommand.Execute(null);
                StringAssert.Contains(model.Status, "保留搜索内容");
                model.RequestedHeight = 72;
                Assert.AreEqual(72d, window.RequestedTitleBarHeight);
                model.ShowMinimize = false;
                model.EnableMaximize = false;
                Assert.AreEqual(WindowCaptionButtons.Close | WindowCaptionButtons.Maximize, window.VisibleCaptionButtons);
                Assert.AreEqual(WindowCaptionButtons.Close | WindowCaptionButtons.Minimize, window.EnabledCaptionButtons);
                model.CustomContent = false;
                Assert.IsNull(window.TitleBarContent);
                Assert.AreEqual(0d, window.TitleBarLayout.Height);
                model.CustomContent = true;
                Assert.AreSame(title, window.TitleBarContent);
                Assert.AreEqual("保留搜索内容", editor.Text);
                model.CustomPlacement = true; model.SlotX = 24; model.MarginRight = 16;
                Assert.AreEqual(new Rect(24, 0, 96, 48), window.CaptionButtonsArea);
                Assert.AreEqual(new Thickness(8, 0, 16, 0), window.CaptionButtonsMargin);
                model.ResetCommand.Execute(null);
                Assert.IsNull(window.CaptionButtonsArea);
                Assert.AreEqual(Thickness.Zero, window.CaptionButtonsMargin);
                Assert.AreEqual(WindowCaptionButtons.All, window.VisibleCaptionButtons);
                Assert.AreEqual(WindowCaptionButtons.All, window.EnabledCaptionButtons);
                Assert.AreEqual(48d, window.RequestedTitleBarHeight);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                form?.Dispose();
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "Hidden sample check timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
