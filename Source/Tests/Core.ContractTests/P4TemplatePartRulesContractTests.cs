using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 template parts: NumericUpDown PART_Spinner; declared TabControl / Switch parts.</summary>
[TestClass]
public class P4TemplatePartRulesContractTests
{
    [TestMethod]
    public void NumericUpDownSpinnerPartStepsTheValueAndFollowsTheLimits()
    {
        using var scene = new DrawingScene();
        DrawingButtonSpinner? spinner = null; DrawingTextBox? box = null;
        using var number = new DrawingNumericUpDown
        {
            Minimum = 0, Maximum = 2, Value = 1,
            Template = new DrawingControlTemplate(_ => new DrawingStack { Children = { (spinner = new DrawingButtonSpinner()), (box = new DrawingTextBox()) } },
                names => { names.RegisterName("PART_Spinner", spinner!); names.RegisterName("PART_TextBox", box!); })
        };
        scene.Children.Add(number); scene.Arrange(new Rect(0, 0, 200, 40)); number.Arrange(new Rect(0, 0, 160, 32)); scene.OnLoaded(); scene.UpdateLayout();
        Assert.IsNotNull(spinner);

        Assert.IsTrue(spinner.TrySpin(SpinDirection.Increase));
        Assert.AreEqual(2m, number.Value);
        Assert.IsFalse(spinner.CanIncrease, "At Maximum the spinner's increase direction is off.");
        Assert.IsFalse(spinner.TrySpin(SpinDirection.Increase));
        Assert.IsTrue(spinner.TrySpin(SpinDirection.Decrease));
        Assert.AreEqual(1m, number.Value);
        Assert.IsTrue(spinner.CanIncrease && spinner.CanDecrease);

        number.Template = new DrawingControlTemplate(_ => new DrawingTextBox(), names => names.RegisterName("PART_TextBox", names.Root));
        scene.UpdateLayout();
        spinner.TrySpin(SpinDirection.Increase);
        Assert.AreEqual(1m, number.Value, "A replaced template detaches the old spinner.");
    }

    [TestMethod]
    public void TabControlAndSwitchDeclareTheirContentParts()
    {
        static IEnumerable<string> Parts(Type type) => type.GetCustomAttributes(typeof(DrawingTemplatePartAttribute), true).Cast<DrawingTemplatePartAttribute>().Select(p => p.Name);
        CollectionAssert.Contains(Parts(typeof(DrawingTabControl)).ToList(), "PART_SelectedContentHost");
        CollectionAssert.Contains(Parts(typeof(DrawingSwitch)).ToList(), "PART_CheckedContent");
        CollectionAssert.Contains(Parts(typeof(DrawingSwitch)).ToList(), "PART_UncheckedContent");
        CollectionAssert.Contains(Parts(typeof(DrawingNumericUpDown)).ToList(), "PART_Spinner");
    }
}
