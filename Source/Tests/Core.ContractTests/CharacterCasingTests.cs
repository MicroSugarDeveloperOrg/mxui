using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class CharacterCasingTests
{
    [TestMethod]
    [DataRow("code", "code")]
    [DataRow("codex", "codeX")]
    [DataRow("coxe", "coXe")]
    public void RemarkingExistingTextConvertsOnlyChanges(string input, string expected)
    {
        TestAppContext.EnsureInitialized();
        using var box = new DrawingTextBox { Text = "code", CharacterCasing = CharacterCasing.Upper };
        box.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.SetCompositionRegion(0, 4));
        box.OnTextComposition(new(input));
        Assert.AreEqual(input, box.CompositionText);
        box.OnTextInput(new(input));
        Assert.AreEqual(expected, box.Text);
        Assert.AreEqual(string.Empty, box.CompositionText);
        if (expected != "code") Assert.IsTrue(box.Undo());
        Assert.AreEqual("code", box.Text);
        Assert.IsFalse(box.CanUndo);
        Assert.IsTrue(box.SetSemanticSelection(0, 4));
        box.OnTextComposition(new("ab"));
        box.OnTextInput(new("ab"));
        Assert.AreEqual("AB", box.Text);
    }

    [TestMethod]
    [DataRow("ab", "ac", 0, 2, 2, "AC")]
    [DataRow("a", "aa", 0, 0, 1, "Aa")]
    [DataRow("a", "aa", 1, 0, 2, "aA")]
    [DataRow("ab", "ab", 0, 2, 2, "AB")]
    public void OverlappingEditPreservesUntouchedText(string previous, string current,
        int start, int length, int caret, string expected)
    {
        var edit = TextCasing.ConvertedEdit(previous, current, (start, length), caret, CharacterCasing.Upper);
        Assert.IsTrue(edit.HasValue);
        var (offset, value) = edit.Value;
        Assert.AreEqual(expected, current.Remove(offset, value.Length).Insert(offset, value));
    }

    private sealed class Model { public string Value { get; set; } = "ab"; }

    [TestMethod]
    public void OnlyNewInputChangesAndBindingsObserveOneEdit()
    {
        TestAppContext.EnsureInitialized();
        using var native = new TextBox { Text = "mixed" };
        using var box = new DrawingTextBox();
        Assert.AreEqual(CharacterCasing.Normal, ((ITextInputCasing)native).CharacterCasing);
        Assert.AreEqual(CharacterCasing.Normal, ((ITextInputCasing)box).CharacterCasing);
        native.CharacterCasing = box.CharacterCasing = CharacterCasing.Upper;
        Assert.AreEqual("mixed", native.Text);
        var model = new Model();
        box.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<Model, string>(model, x => x.Value,
            nameof(Model.Value), BindingMode.TwoWay, (x, value) => x.Value = value));
        box.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.SetSemanticSelection(1, 1));
        string? observed = null;
        box.TextChanging += (_, _) => observed = box.Text;
        box.OnTextComposition(new("ni"));
        Assert.AreEqual("ni", box.CompositionText);
        Assert.AreEqual("ab", model.Value);
        box.OnTextInput(new("你x"));
        Assert.AreEqual("a你Xb", observed);
        Assert.AreEqual(observed, model.Value);
        Assert.AreEqual(3, box.CaretIndex);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("ab", box.Text);
        Assert.IsFalse(box.CanUndo);
        Assert.IsTrue(box.Redo());
        Assert.AreEqual("a你Xb", box.Text);
        box.CharacterCasing = CharacterCasing.Lower;
        Assert.IsTrue(box.SetSemanticSelection(1, 3));
        box.OnTextInput(new("Y"));
        Assert.AreEqual("ayb", box.Text);
        box.PreviewTextInput += (_, e) => e.Handled = true;
        box.OnTextInput(new("Z"));
        Assert.AreEqual("ayb", box.Text);
    }

    [TestMethod]
    public void CodeSemanticsAndPasswordBypassConversion()
    {
        using var box = new DrawingTextBox { CharacterCasing = CharacterCasing.Upper, Text = "code" };
        Assert.AreEqual("code", box.Text);
        Assert.IsTrue(box.SetSemanticText("read"));
        Assert.IsTrue(box.ReplaceSemanticTextRange(0, 1, "x"));
        Assert.AreEqual("xead", box.Text);
        box.IsPassword = true;
        box.OnGotFocus(EventArgs.Empty);
        box.SetSemanticSelection(0, 4);
        box.OnTextInput(new("secret"));
        Assert.AreEqual("secret", box.Text);
    }

    [TestMethod]
    public void PasteAndDropUseCurrentCultureBeforeLimitsAndMask()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var box = new DrawingTextBox { CharacterCasing = CharacterCasing.Upper, MaxLength = 3 };
            box.OnGotFocus(EventArgs.Empty);
            Assert.IsTrue(box.InsertTransferData(new DataTransferPackage(new Dictionary<string, byte[]>
                { [DataTransferPackage.Text] = "i中ßa"u8.ToArray() })));
            Assert.AreEqual("İ中ß", box.Text);
            Assert.AreEqual(3, box.CaretIndex);
            using var masked = new DrawingTextBox { CharacterCasing = CharacterCasing.Upper, Mask = "LL" };
            masked.OnGotFocus(EventArgs.Empty);
            masked.OnTextInput(new("ia"));
            Assert.AreEqual("İA", masked.Text);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
