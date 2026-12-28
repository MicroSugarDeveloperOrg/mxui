using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TextInputOptions.ContentType on drawn and native editors: carried in the editing state for platform
/// keyboards, and followed by the drawn soft keyboard's numeric page.</summary>
[TestClass]
public sealed class TextInputContentTypeTests
{
    [TestMethod]
    public void EditorsExposeTheContentTypeAndTheEditingStateCarriesIt()
    {
        TestAppContext.EnsureInitialized();
        using var native = new TextBox { ContentType = TextInputContentType.Email };
        Assert.AreEqual(TextInputContentType.Email, ((ITextInputContentOptions)native).ContentType);
        using var scene = new DrawingScene();
        var box = new DrawingTextBox { Text = "42", ContentType = TextInputContentType.Number };
        scene.Content = box; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 400, 200)); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        Assert.AreEqual(TextInputContentType.Number, box.EditingState?.ContentType);
        box.ContentType = TextInputContentType.Url;
        Assert.AreEqual(TextInputContentType.Url, box.EditingState?.ContentType);
    }

    [TestMethod]
    public void DrawnKeyboardOpensTheNumericPageForNumericEditorsAndReturnsOnlyWhenItSwitched()
    {
        using var scene = new DrawingScene();
        var box = new DrawingTextBox { ContentType = TextInputContentType.Pin, UseSystemSoftKeyboard = false };
        var keyboard = new DrawingSoftKeyboard { Target = box };
        var content = new DrawingStack(); content.Children.Add(box); content.Children.Add(keyboard); scene.Content = content;
        scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 600, 400));
        keyboard.PressKeyCommand.Execute(new SoftKeyboardKey("1"));
        Assert.AreEqual(SoftKeyboardMode.Numeric, keyboard.Mode, "A PIN editor gets the numeric page.");
        box.ContentType = TextInputContentType.Normal;
        Assert.AreEqual(SoftKeyboardMode.Latin, keyboard.Mode, "Leaving the numeric content returns to letters.");
        keyboard.Mode = SoftKeyboardMode.Numeric;
        box.ContentType = TextInputContentType.Email;
        Assert.AreEqual(SoftKeyboardMode.Numeric, keyboard.Mode, "A page the user picked is kept.");
    }
}
