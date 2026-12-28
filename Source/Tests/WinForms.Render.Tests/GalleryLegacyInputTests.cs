using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void FullGalleryLegacyInputCanEditAndNavigateAtNormalViewport(bool skia)
    {
        var app = new GallerySampleApp();
        using var f = new InputRasterFixture(skia, dpi: 1.75);
        f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var appearance = GalleryAppearance.Create().AttachScope(f.Scene);
        var model = new GalleryWindowViewModel { SelectedKey = "button" };
        var shell = new GalleryShell(); shell.Attach(model); f.Scene.Content = shell;
        f.Paint();
        model.SelectedKey = "text-box";
        f.Paint();
        var input = SelectWalk(shell.PageHost).OfType<DrawingTextBox>().First(box => box.Placeholder == "Small");
        f.Click(input);
        Assert.AreSame(input, f.Scene.FocusedElement);
        f.Scene.OnTextInput(new TextInputEventArgs("Input proof"));
        f.Paint();
        Assert.AreEqual("Input proof", input.Text);
        model.SelectedKey = "button";
        f.Paint();
        Assert.IsTrue(SelectWalk(shell.PageHost).OfType<DrawingButton>().Any(button => Equals(button.Content, "主按钮")));
        Assert.IsFalse(SelectWalk(shell.PageHost).Contains(input));
    }
}
