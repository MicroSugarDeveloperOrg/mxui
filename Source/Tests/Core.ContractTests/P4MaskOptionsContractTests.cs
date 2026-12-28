using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: MaskedTextBox AsciiOnly / ResetOnPrompt / ResetOnSpace / Culture / HidePromptOnLeave.</summary>
[TestClass]
public class P4MaskOptionsContractTests
{
    [TestMethod]
    public void MaskOptionsControlWhichCharactersAreEntered()
    {
        Assert.AreEqual("é__", new TextMask("CCC").Replace("___", 0, 0, "é").Text);
        Assert.AreEqual("a__", new TextMask("CCC", asciiOnly: true).Replace("___", 0, 0, "éa").Text, "AsciiOnly skips non-ASCII input.");
        Assert.AreEqual("1_3", new TextMask("999").Replace("___", 0, 0, "1 3").Text, "A space resets its position by default.");
        Assert.AreEqual("1 3", new TextMask("999", resetOnSpace: false).Replace("___", 0, 0, "1 3").Text, "Without ResetOnSpace a space is input.");
        Assert.AreEqual("a_c", new TextMask("CCC").Replace("___", 0, 0, "a_c").Text);
        Assert.AreEqual("a_c", new TextMask("CCC", resetOnPrompt: false).Replace("___", 0, 0, "a_c").Text, "C accepts the prompt character as input.");
        Assert.AreEqual("12__", new TextMask("0000", resetOnPrompt: false).Replace("____", 0, 0, "1_2").Text, "A rejected prompt character is skipped.");
        Assert.AreEqual("1  4", new TextMask("0000").HidePrompts("1__4"));
    }

    [TestMethod]
    public void TextBoxAppliesOptionsAndCulture()
    {
        using var box = new DrawingTextBox { Mask = "0.00", MaskCulture = CultureInfo.GetCultureInfo("de-DE") };
        Assert.AreEqual("_,__", box.Text, "The decimal separator follows MaskCulture.");
        box.MaskCulture = CultureInfo.InvariantCulture;
        Assert.AreEqual("_.__", box.Text);
        box.AsciiOnly = true; box.Mask = "CC"; box.Text = "éa";
        Assert.AreEqual("a_", box.Text);
        box.HidePromptOnLeave = true;
        Assert.AreEqual("a_", box.Text, "Hiding prompts is display only.");
    }
}
