using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: NumericUpDown TextConverter / ButtonSpinnerLocation; PipsPager SelectedIndexChanged.</summary>
[TestClass]
public class P4NumericPagerMembersContractTests
{
    private sealed class Kilograms : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is decimal number ? number.ToString("0.#", CultureInfo.InvariantCulture) + " kg" : "";
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is string text && decimal.TryParse(text.Replace("kg", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    [TestMethod]
    public void NumericUpDownUsesTheTextConverter()
    {
        using var box = new DrawingNumericUpDown { Minimum = 0, Maximum = 100, Value = 5, TextConverter = new Kilograms() };
        Assert.AreEqual("5 kg", box.Text);
        box.Text = "12.5kg";
        Assert.IsTrue(box.CommitText());
        Assert.AreEqual(12.5m, box.Value); Assert.AreEqual("12.5 kg", box.Text);
        box.Text = "heavy";
        Assert.IsFalse(box.CommitText());
        Assert.AreEqual(12.5m, box.Value);
    }

    [TestMethod]
    public void SpinnerLocationReachesTheSpinnerPart()
    {
        using var scene = new DrawingScene();
        DrawingButtonSpinner? spinner = null; DrawingTextBox? text = null;
        using var box = new DrawingNumericUpDown
        {
            ButtonSpinnerLocation = SpinnerLocation.Left,
            Template = new DrawingControlTemplate(_ => new DrawingStack { Children = { (spinner = new DrawingButtonSpinner()), (text = new DrawingTextBox()) } },
                names => { names.RegisterName("PART_Spinner", spinner!); names.RegisterName("PART_TextBox", text!); })
        };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 200, 40)); box.Arrange(new Rect(0, 0, 160, 32)); scene.OnLoaded(); scene.UpdateLayout();
        Assert.AreEqual(SpinnerLocation.Left, spinner!.ButtonSpinnerLocation);
        box.ButtonSpinnerLocation = SpinnerLocation.Right;
        Assert.AreEqual(SpinnerLocation.Right, spinner.ButtonSpinnerLocation);
    }

    [TestMethod]
    public void PipsPagerReportsOldAndNewIndex()
    {
        using var pager = new DrawingPipsPager { NumberOfPages = 5 };
        var changes = new List<(int, int)>();
        pager.SelectedIndexChanged += (_, e) => changes.Add((e.OldIndex, e.NewIndex));
        pager.SelectedPageIndex = 2; pager.GoNext(); pager.SelectedPageIndex = 3;
        CollectionAssert.AreEqual(new[] { (0, 2), (2, 3) }, changes);
    }
}
