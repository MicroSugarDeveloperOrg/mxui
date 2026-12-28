using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: PlaceholderBrush on combo / picker / number boxes, NumericUpDown text members, ProgressBar.Percentage.</summary>
[TestClass]
public class P4InputMembersContractTests
{
    private static void Layout(DrawingScene scene, DrawingElement element)
    { scene.Arrange(new Rect(0, 0, 300, 100)); element.Arrange(new Rect(0, 0, 240, 32)); scene.OnLoaded(); scene.UpdateLayout(); }

    [TestMethod]
    public void PlaceholderBrushReachesThePlaceholderAndFallsBackToTheTheme()
    {
        var red = new SolidColorBrush(Colors.Red);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var combo = new DrawingComboBox { PlaceholderText = "Pick", ItemsSource = new[] { "a" } };
        using var date = new DrawingDatePicker { PlaceholderText = "Date" };
        using var number = new DrawingNumericUpDown { Placeholder = "Amount" };
        scene.Children.Add(combo); scene.Children.Add(date); scene.Children.Add(number);
        Layout(scene, combo); date.Arrange(new Rect(0, 40, 240, 32)); number.Arrange(new Rect(0, 80, 240, 32)); scene.UpdateLayout();
        var comboPlaceholder = combo.TemplateNameScope!.Get<DrawingTextBlock>("PART_Placeholder");
        var dateEditor = date.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        var numberEditor = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        var themeCombo = comboPlaceholder.Foreground; var themeDate = dateEditor.PlaceholderBrush; var themeNumber = numberEditor.PlaceholderBrush;
        Assert.IsNotNull(themeCombo); Assert.IsNotNull(themeDate); Assert.IsNotNull(themeNumber);

        combo.PlaceholderBrush = red; date.PlaceholderBrush = red; number.PlaceholderBrush = red; scene.UpdateLayout();
        Assert.AreSame(red, comboPlaceholder.Foreground);
        Assert.AreSame(red, dateEditor.PlaceholderBrush);
        Assert.AreSame(red, numberEditor.PlaceholderBrush);

        combo.PlaceholderBrush = null; date.PlaceholderBrush = null; number.PlaceholderBrush = null; scene.UpdateLayout();
        Assert.AreEqual(themeCombo, comboPlaceholder.Foreground);
        Assert.AreEqual(themeDate, dateEditor.PlaceholderBrush);
        Assert.AreEqual(themeNumber, numberEditor.PlaceholderBrush);
    }

    [TestMethod]
    public void NumericUpDownParsingFormattingClippingAndAlignment()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var number = new DrawingNumericUpDown { Minimum = 0, Maximum = 100, CultureName = "en-US" };
        scene.Children.Add(number); Layout(scene, number);
        var editor = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");

        number.NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = "," };
        editor.Text = "12,5"; Assert.IsTrue(number.CommitText()); Assert.AreEqual(12.5m, number.Value);
        Assert.AreEqual("12,5", number.Text, "Display uses the NumberFormat too.");
        number.NumberFormat = null;

        number.ParsingNumberStyle = NumberStyles.Integer;
        editor.Text = "7.5"; Assert.IsFalse(number.CommitText(), "Decimals are not accepted by Integer."); Assert.IsTrue(number.HasInvalidText);
        number.ParsingNumberStyle = NumberStyles.Number;

        editor.Text = "500"; Assert.IsTrue(number.CommitText()); Assert.AreEqual(100m, number.Value, "Clipped by default.");
        number.ClipValueToMinMax = false;
        editor.Text = "500"; Assert.IsFalse(number.CommitText()); Assert.IsTrue(number.HasInvalidText); Assert.AreEqual(100m, number.Value);

        number.TextAlignment = TextLayoutAlignment.End; scene.UpdateLayout();
        Assert.AreEqual(TextLayoutAlignment.End, editor.TextAlignment);
    }

    [TestMethod]
    public void ProgressBarPercentageFollowsTheRange()
    {
        var bar = new DrawingProgressBar { Minimum = 0, Maximum = 200, Value = 50 };
        Assert.AreEqual(25, bar.Percentage, 1e-9);
        bar.Minimum = 50; Assert.AreEqual(0, bar.Percentage, 1e-9);
        bar.Value = 200; Assert.AreEqual(100, bar.Percentage, 1e-9);
    }
}
