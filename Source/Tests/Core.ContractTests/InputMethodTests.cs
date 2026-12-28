using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard InputMethod.IsInputMethodEnabled on drawing text editors.</summary>
[TestClass]
public sealed class InputMethodTests
{
    [TestMethod]
    public void TheEditingStateCarriesTheSetting()
    {
        using var scene = new DrawingScene(null); var box = new DrawingTextBox { Text = "abc", Width = 200, Height = 30 }; scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 400, 100)); box.Arrange(new Rect(0, 0, 200, 30)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        Assert.IsTrue(((ITextEditingStateSource)box).EditingState!.IsInputMethodEnabled, "Enabled by default.");
        DrawingInputMethod.SetIsInputMethodEnabled(box, false);
        Assert.IsFalse(((ITextEditingStateSource)box).EditingState!.IsInputMethodEnabled);
    }

    [TestMethod]
    public void DirectInputTurnsFreeTextIntoHalfWidthAlphanumeric()
    {
        Assert.AreEqual(TextInputContentType.Alpha, TextInputMethod.DirectInput(TextInputContentType.Normal, false));
        Assert.AreEqual(TextInputContentType.Alpha, TextInputMethod.DirectInput(TextInputContentType.Name, false));
        Assert.AreEqual(TextInputContentType.Email, TextInputMethod.DirectInput(TextInputContentType.Email, false), "Already direct.");
        Assert.AreEqual(TextInputContentType.Digits, TextInputMethod.DirectInput(TextInputContentType.Digits, false));
        Assert.AreEqual(TextInputContentType.Normal, TextInputMethod.DirectInput(TextInputContentType.Normal, true));
    }

    [TestMethod]
    public void NativeTextBoxesExposeTheSettingToTheirHandlers()
    {
        TestAppContext.EnsureInitialized();
        var box = new TextBox { ContentType = TextInputContentType.Name };
        Assert.IsTrue(TextInputMethod.IsEnabled(box));
        Assert.AreEqual(TextInputContentType.Name, TextInputMethod.DirectInputFor(box));
        box.IsInputMethodEnabled = false;
        Assert.IsFalse(TextInputMethod.IsEnabled(box));
        Assert.AreEqual(TextInputContentType.Alpha, TextInputMethod.DirectInputFor(box), "Free text becomes direct input.");
    }

    [TestMethod]
    public void TheSettingCompilesFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing"><DrawingTextBox DrawingInputMethod.IsInputMethodEnabled="False" /></DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
