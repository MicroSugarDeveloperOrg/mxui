using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using System.Globalization;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML MaskedTextBox capability: the mask engine, the edit buffer policy and DrawingTextBox properties.</summary>
[TestClass]
public class TextMaskContractTests
{
    [TestMethod]
    public void TheEngineFormatsOverwritesAndDeletes()
    {
        var mask = new TextMask("(000) 000-0000", '_', CultureInfo.InvariantCulture);
        Assert.AreEqual("(___) ___-____", mask.Empty);
        Assert.AreEqual("(555) 123-4567", mask.Format("5551234567"), "Raw input fills the positions in order.");
        Assert.AreEqual("(555) 12_-____", mask.Format("55512x"), "Rejected characters are skipped.");
        Assert.AreEqual("(555) 123-4567", mask.Format("(555) 123-4567"), "Masked text is kept.");

        var (text, caret) = mask.Replace(mask.Empty, 0, 0, "12");
        Assert.AreEqual("(12_) ___-____", text); Assert.AreEqual(3, caret);
        (text, caret) = mask.Replace(text, caret, 0, "3");
        Assert.AreEqual("(123) ___-____", text); Assert.AreEqual(6, caret, "The caret skips the following literals.");
        var back = mask.DeleteBackward(text, 6)!.Value;
        Assert.AreEqual("(12_) ___-____", back.Text); Assert.AreEqual(3, back.Caret, "Backspace clears the previous position, skipping literals.");
        Assert.IsFalse(mask.IsCompleted(text)); Assert.IsTrue(mask.IsCompleted(mask.Format("5551234567")));

        var upper = new TextMask(">LL-00", '_', CultureInfo.InvariantCulture);
        Assert.AreEqual("AB-12", upper.Format("ab12"), "> converts to upper case.");
        var optional = new TextMask("990", ' ', CultureInfo.InvariantCulture);
        Assert.IsTrue(optional.IsCompleted("  5"), "9 positions are optional.");
        Assert.IsFalse(optional.IsFull("  5"));
        Assert.AreEqual("a-b", new TextMask(@"C\-C", '_', CultureInfo.InvariantCulture).Format("ab"), "\\ escapes a literal.");
    }

    [TestMethod]
    public void TheEditBufferKeepsTheMaskLength()
    {
        var buffer = new TextEditBuffer { Mask = new TextMask("00/00", '_', CultureInfo.InvariantCulture) };
        buffer.Text = buffer.Mask.Empty;
        buffer.Select(0, 0);
        Assert.IsTrue(buffer.ReplaceSelection("1")); Assert.IsTrue(buffer.ReplaceSelection("2"));
        Assert.AreEqual("12/__", buffer.Text); Assert.AreEqual(3, buffer.Caret);
        Assert.IsTrue(buffer.ReplaceSelection("345"));
        Assert.AreEqual("12/34", buffer.Text, "Extra characters past the mask are dropped.");
        buffer.Select(0, 5); Assert.IsTrue(buffer.DeleteBackward());
        Assert.AreEqual("__/__", buffer.Text, "Deleting a selection clears positions; the length stays.");
    }

    [TestMethod]
    public void TextBoxMaskPropertiesShapeTheText()
    {
        using var box = new DrawingTextBox { Text = "5551234567" };
        box.Mask = "(000) 000-0000";
        Assert.AreEqual("(555) 123-4567", box.Text, "Applying a mask formats the existing text.");
        Assert.IsTrue(box.MaskCompleted); Assert.IsTrue(box.MaskFull);
        Assert.AreEqual("5551234567", box.UnmaskedText);
        box.Text = "42";
        Assert.AreEqual("(42_) ___-____", box.Text, "Assigned text goes through the mask.");
        Assert.IsFalse(box.MaskCompleted);
        box.PromptChar = '#';
        Assert.AreEqual("(42#) ###-####", box.Text);
        box.Mask = null;
        Assert.AreEqual("42", box.Text, "Removing the mask keeps the entered characters.");
    }
}
