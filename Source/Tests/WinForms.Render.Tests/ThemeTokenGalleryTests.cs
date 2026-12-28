using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.SampleDesignVerification;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryDesignVerificationNavigatesAndSwitchesMetricsWithoutReplacingTemplates(bool skia)
    {
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = new GallerySampleApp();
            ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
            using var frame = new InputRasterFixture(skia);
            frame.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var css = GalleryAppearance.Create().AttachScope(frame.Scene);
            var model = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(model);
            frame.Scene.Content = shell; frame.Paint();
            Assert.IsTrue(GalleryCatalog.Find(GalleryPageKeys.DesignVerification)!.IsImplemented);
            model.SearchText = "设计校验"; frame.Paint();
            frame.Click(SelectWalk(shell).OfType<DrawingMenuItem>().Single(item => Equals(item.Key, GalleryPageKeys.DesignVerification))); frame.Paint();
            Assert.IsInstanceOfType<DesignVerificationPageViewModel>(model.CurrentPage);
            var board = (DesignVerificationView)shell.PageHost.Children.Single();
            var root = board.NormalButton.TemplateRoot;
            var density = SelectWalk(board).OfType<DrawingSwitch>().Single(item => Equals(item.CheckedContent, "宽松"));
            frame.Click(density); frame.Paint();
            Assert.IsTrue(board.Model.Spacious == true);
            Assert.AreEqual(18d, board.NormalButton.FontSize);
            Assert.IsTrue(double.IsNaN(board.NormalButton.Height));
            Assert.AreEqual(40d, board.NormalButton.MinHeight);
            Assert.AreEqual(40d, board.NormalButton.LayoutRect.Height);
            Assert.AreSame(root, board.NormalButton.TemplateRoot);
            Assert.IsTrue(SelectWalk(board).OfType<DrawingNumericUpDown>().Any(item => item.Value == 42 && item.Height == 40));
            Assert.IsTrue(SelectWalk(board).OfType<DrawingTimePicker>().Any(item => item.Height == 40));
            Assert.IsTrue(SelectWalk(board).OfType<DrawingTabHeader>().Any(item => item.MinHeight == 54));
            var locals = ((DrawingStack)board.Regions["local"]).Children.OfType<DrawingButton>().ToArray();
            Assert.AreEqual(16d, locals[0].FontSize); Assert.AreEqual(new CornerRadius(2), locals[0].CornerRadius);
            Assert.AreEqual(48d, locals[1].Height);
            frame.Click(density); frame.Paint();
            Assert.IsFalse(board.Model.Spacious == true);
            Assert.IsTrue(double.IsNaN(board.NormalButton.Height));
            Assert.AreEqual(32d, board.NormalButton.MinHeight);
            Assert.AreEqual(32d, board.NormalButton.LayoutRect.Height);
            Assert.AreSame(root, board.NormalButton.TemplateRoot);
        }
        finally { MxuiApplication.SharedApplication = previous; }
    }
}
