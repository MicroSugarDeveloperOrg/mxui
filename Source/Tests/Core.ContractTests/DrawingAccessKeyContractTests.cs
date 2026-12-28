using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingAccessKeyContractTests
{
    private static DrawingButton Button(string content) => new()
    {
        Theme = null, Content = content,
        Template = new DrawingControlTemplate(_ => new DrawingContentPresenter
            { RecognizesAccessKey = true, IsHitTestVisible = false },
            context => context.PresentContent((DrawingContentPresenter)context.Root))
    };
    private static DrawingAccessText Text(DrawingButton button)
        => (DrawingAccessText)((DrawingContentPresenter)button.TemplateRoot!).PresentedContent!;

    [TestMethod]
    public void SharedParserPreservesEscapesTrailingMarkersAndUtf16GeometryIndexes()
    {
        foreach (var (source, display, key, index, length) in new[]
        {
            ("_Save", "Save", "S", 0, 1), ("File__name (_N)", "File_name (N)", "N", 11, 1),
            ("A _B_C", "A B_C", "B", 2, 1), ("_😀 action", "😀 action", "😀", 0, 2),
            ("_e\u0301", "e\u0301", "e\u0301", 0, 2), ("trail_", "trail_", (string?)null, -1, 0),
            ("__Save", "_Save", (string?)null, -1, 0)
        })
        {
            var parsed = AccessKeyText.Parse(source);
            Assert.AreEqual(display, parsed.Text); Assert.AreEqual(key, parsed.AccessKey);
            Assert.AreEqual(index, parsed.AccessKeyIndex); Assert.AreEqual(length, parsed.AccessKeyLength);
        }
        Assert.AreEqual(string.Empty, AccessKeyText.Parse(null).Text);
    }

    [TestMethod]
    public void UniqueMnemonicRoutesThroughPassiveTemplateAndRepeatAltGrAndHandledKeysDoNotClick()
    {
        using var scene = new DrawingScene(null);
        using var button = Button("_Save");
        scene.Children.Add(button); scene.OnGotFocus(EventArgs.Empty);
        var clicks = 0;
        button.Click += (_, e) => { Assert.IsTrue(e.IsKeyboardOriginated); clicks++; };
        var key = new KeyEventArgs(Key.S, ModifierKeys.Alt);
        scene.OnKeyDown(key); Assert.IsTrue(key.Handled); Assert.AreEqual(1, clicks);
        var repeat = new KeyEventArgs(Key.S, ModifierKeys.Alt, true);
        scene.OnKeyDown(repeat); Assert.IsTrue(repeat.Handled); Assert.AreEqual(1, clicks);
        var altGr = new KeyEventArgs(Key.S, ModifierKeys.Ctrl | ModifierKeys.Alt);
        scene.OnKeyDown(altGr); Assert.IsFalse(altGr.Handled); Assert.AreEqual(1, clicks);
        var consumed = new KeyEventArgs(Key.S, ModifierKeys.Alt) { Handled = true };
        scene.OnKeyDown(consumed); Assert.AreEqual(1, clicks);
        button.IsEnabled = false; Assert.IsFalse(scene.ProcessAccessKey("s"));
    }

    [TestMethod]
    public void DuplicateTargetsCycleFocusInsteadOfInvokingAndRetiredTemplatesCannotMatch()
    {
        using var scene = new DrawingScene(null);
        using var first = Button("_Do one"); using var second = Button("_Do two");
        scene.Children.Add(first); scene.Children.Add(second); scene.OnGotFocus(EventArgs.Empty);
        var clicks = 0; first.Click += (_, _) => clicks++; second.Click += (_, _) => clicks++;
        Assert.IsTrue(scene.ProcessAccessKey("D")); Assert.AreSame(second, scene.FocusedElement);
        Assert.IsTrue(scene.ProcessAccessKey("d")); Assert.AreSame(first, scene.FocusedElement);
        Assert.AreEqual(0, clicks);
        second.IsVisible = false;
        Assert.IsTrue(scene.ProcessAccessKey("D")); Assert.AreEqual(1, clicks);
        var oldText = Text(first);
        first.Content = "_Update";
        // Scalar labels now retain their generated metrics node. Its old mnemonic
        // must be withdrawn without requiring the whole text resource to die.
        Assert.AreSame(oldText, Text(first)); Assert.IsFalse(oldText.IsDisposed);
        Assert.IsFalse(scene.ProcessAccessKey("D"));
        Assert.IsTrue(scene.ProcessAccessKey("U")); Assert.AreEqual(2, clicks);
        first.Template = null; Assert.IsFalse(scene.ProcessAccessKey("U"));
    }

    [TestMethod]
    public void HintsInheritOnlyInTheirSceneAndLayoutAwareSymbolsRemainSeparateFromTextInput()
    {
        using var scene = new DrawingScene(null); using var other = new DrawingScene(null);
        using var button = Button("_Édit"); using var elsewhere = Button("_Édit");
        scene.Children.Add(button); other.Children.Add(elsewhere); scene.OnGotFocus(EventArgs.Empty);
        scene.OnKeyDown(new KeyEventArgs(Key.Menu)); Assert.IsTrue(Text(button).ShowAccessKey);
        Assert.IsFalse(Text(elsewhere).ShowAccessKey);
        var clicks = 0; button.Click += (_, _) => clicks++;
        var key = new KeyEventArgs(Key.None, ModifierKeys.Alt) { KeySymbol = "é" };
        scene.OnKeyDown(key); Assert.IsTrue(key.Handled); Assert.AreEqual(1, clicks);
        scene.OnKeyUp(new KeyEventArgs(Key.Menu)); Assert.IsFalse(Text(button).ShowAccessKey);
        scene.OnKeyDown(new KeyEventArgs(Key.Menu)); scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(Text(button).ShowAccessKey); Assert.IsFalse(scene.ProcessAccessKey("É"));
        scene.Children.Remove(button); other.Children.Add(button); other.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(other.ProcessAccessKey("É")); // Duplicate key focuses, does not invoke.
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void PresenterOptInIsReversibleAndExplicitDataTemplatesTakePrecedence()
    {
        using var presenter = new DrawingContentPresenter { Content = "_Save", RecognizesAccessKey = true };
        var first = (DrawingAccessText)presenter.PresentedContent!; Assert.AreEqual("S", first.AccessKey);
        presenter.RecognizesAccessKey = false;
        Assert.IsTrue(first.IsDisposed); Assert.IsInstanceOfType<DrawingTextBlock>(presenter.PresentedContent);
        Assert.IsFalse(presenter.PresentedContent is DrawingAccessText);
        presenter.ContentTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "_Raw" });
        presenter.RecognizesAccessKey = true;
        Assert.IsFalse(presenter.PresentedContent is DrawingAccessText);
        Assert.AreEqual("_Raw", ((DrawingTextBlock)presenter.PresentedContent!).Text);
    }

    [TestMethod]
    public void SymbolFreeXamlAndCssProduceStaticMnemonicPropertiesAndStandardAlias()
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing">
              <DrawingContentPresenter Content="_Save" RecognizesAccessKey="True" />
              <AccessText Text="_Name" ShowAccessKey="True" />
            </DrawingScene>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "DrawingContentPresenter.RecognizesAccessKeyProperty");
        StringAssert.Contains(xaml.Generated, "new global::MicroSugar.Mxui.DrawControls.DrawingAccessText");
        var css = BuiltInCompilerMetadataContractTests.Compile(
            "DrawingAccessText { show-access-key: true; } DrawingContentPresenter { recognizes-access-key: true; }",
            extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
        StringAssert.Contains(css.Generated, "DrawingAccessText.ShowAccessKeyProperty");
        StringAssert.Contains(css.Generated, "DrawingContentPresenter.RecognizesAccessKeyProperty");
    }
}
