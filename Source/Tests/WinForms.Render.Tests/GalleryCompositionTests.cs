using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryRequiredModeRejectsUnavailableOffloadAndCanExplicitlyReturnToShared(bool skia)
    {
        var saved = MxuiApplication.SharedApplication;
        try
        {
            var app = new GallerySampleApp();
            using var f = new InputRasterFixture(skia, dpi: 1.75);
            f.Scene.IsReducedMotionPreferred = false;
            f.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var appearance = GalleryAppearance.Create().AttachScope(f.Scene);
            var model = new GalleryWindowViewModel { SelectedKey = GalleryPageKeys.Composition };
            var shell = new GalleryShell(); shell.Attach(model); f.Scene.Content = shell; f.Paint();
            var page = SelectWalk(shell).OfType<CompositionPage>().Single();
            var vm = (CompositionPageViewModel)model.CurrentPage!;
            vm.SelectMode.Execute("IndependentRequired"); vm.Play.Execute("fade"); f.Paint(TimeSpan.FromMilliseconds(500));
            foreach (var target in new[] { page.AnimationTarget, page.InteractiveTarget })
            {
                Assert.AreEqual(DrawingAnimationMode.IndependentRequired, DrawingComposition.GetAnimationMode(target));
                Assert.AreEqual(DrawingDecorationState.Rejected, DrawingComposition.GetStyleAnimationDispatch(target)!.State);
                Assert.AreEqual(1d, target.Opacity);
            }
            f.Click(SelectWalk(page.InteractiveTarget).OfType<DrawingButton>().Single()); f.Paint();
            Assert.AreEqual(1, vm.ClickCount);
            vm.Inspect.Execute(null); StringAssert.Contains(vm.Status, "Rejected");
            vm.SelectMode.Execute("Shared"); f.Paint(TimeSpan.FromMilliseconds(500));
            Assert.IsTrue(page.AnimationTarget.Opacity < 1 && page.AnimationTarget.Opacity > .2);
            vm.Stop.Execute(null); f.Paint(); Assert.AreEqual(1d, page.AnimationTarget.Opacity);
            Assert.IsNull(DrawingComposition.GetStyleAnimationDispatch(page.AnimationTarget));
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }

    [TestMethod]
    [DataRow(SecondEngine.On, false)] [DataRow(SecondEngine.On, true)]
    public void GalleryCompositionPreservesEditorAndRestoresContentWithoutIndependentFeature(bool skia, bool preferNative)
    {
        var saved = MxuiApplication.SharedApplication;
        try
        {
            var app = new GallerySampleApp();
            using var f = new InputRasterFixture(skia, dpi: 1.75);
            f.Scene.IsReducedMotionPreferred = false;
            f.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var appearance = GalleryAppearance.Create().AttachScope(f.Scene);
            var shellModel = new GalleryWindowViewModel { SelectedKey = GalleryPageKeys.Composition };
            var shell = new GalleryShell(); shell.Attach(shellModel); f.Scene.Content = shell; f.Paint();
            Assert.IsTrue(GalleryCatalog.Find(GalleryPageKeys.Composition)!.IsImplemented);
            var model = (CompositionPageViewModel)shellModel.CurrentPage!;
            var page = SelectWalk(shell).OfType<CompositionPage>().Single();
            var editor = page.StateEditor;
            f.Click(editor); f.Scene.OnTextInput(new TextInputEventArgs("composition")); f.Paint();
            var text = editor.Text;
            model.RefreshContent.Execute(null); f.Paint();
            Assert.IsTrue(page.ContentTarget.StyleClasses.Contains("composition-secondary"));
            Assert.IsTrue(page.SecondaryContentTarget.StyleClasses.Contains("composition-primary"));
            Assert.AreSame(editor, f.Scene.FocusedElement); Assert.AreEqual(text, editor.Text);
            model.Mode = preferNative ? DrawingAnimationMode.Auto : DrawingAnimationMode.Shared;
            model.Play.Execute("fade"); f.Paint(TimeSpan.FromMilliseconds(500));
            Assert.AreSame(editor, f.Scene.FocusedElement);
            Assert.AreEqual(text, editor.Text);
            Assert.IsTrue(page.AnimationTarget.Opacity < 1 && page.AnimationTarget.Opacity > .2);
            Assert.AreEqual(200d, page.AnimationTarget.LayoutRect.Width);
            var boundsBeforeInspect = page.AnimationTarget.LayoutRect;
            model.Inspect.Execute(null); f.Paint(TimeSpan.Zero);
            Assert.AreEqual(boundsBeforeInspect, page.AnimationTarget.LayoutRect, "Reading diagnostics must not move the animation target.");
            Assert.IsFalse(model.Status.Contains("/ Independent", StringComparison.Ordinal), model.Status);
            Assert.IsFalse(model.Status.Contains("/ NativeUiThread", StringComparison.Ordinal), model.Status);
            if (preferNative) StringAssert.Contains(model.Status, "Shared");
            var button = SelectWalk(page.InteractiveTarget).OfType<DrawingButton>().Single();
            f.Click(button); f.Paint(); Assert.AreEqual(1, model.ClickCount);
            model.Stop.Execute(null); f.Paint(); Assert.AreEqual(1d, page.AnimationTarget.Opacity);
            foreach (var kind in new[] { "translate", "scale" })
            {
                model.Play.Execute(kind); f.Paint(TimeSpan.FromMilliseconds(500));
                Assert.AreEqual(200d, page.AnimationTarget.LayoutRect.Width);
                Assert.AreEqual(72d, page.AnimationTarget.LayoutRect.Height);
                Assert.AreNotEqual(MicroSugar.Mxui.Rendering.DrawingTransform.Identity, page.AnimationTarget.RenderTransform);
                model.Stop.Execute(null); f.Paint();
                Assert.AreEqual(MicroSugar.Mxui.Rendering.DrawingTransform.Identity, page.AnimationTarget.RenderTransform);
            }
            model.Play.Execute("fade"); f.Paint();
            shellModel.SelectedKey = GalleryPageKeys.Button; f.Paint();
            Assert.IsFalse(SelectWalk(shell).Contains(page));
            Assert.AreEqual(1d, page.AnimationTarget.Opacity);
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
}
