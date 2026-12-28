using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: Padding / Foreground are standard members of every templated control (declared once on the base).</summary>
[TestClass]
public class P4TemplatedControlAppearanceContractTests
{
    [TestMethod]
    public void EveryTemplatedControlSharesThePaddingAndForegroundProperties()
    {
        Assert.AreSame(DrawingTemplatedControl.PaddingProperty, BindableProperty.FindRegistered(typeof(DrawingListBox), "Padding"));
        Assert.AreSame(DrawingTemplatedControl.ForegroundProperty, BindableProperty.FindRegistered(typeof(DrawingTreeView), "Foreground"));
        Assert.AreSame(DrawingTemplatedControl.PaddingProperty, BindableProperty.FindRegistered(typeof(DrawingTextBox), "Padding"), "No duplicate per-control property remains.");
        Assert.AreSame(DrawingTemplatedControl.ForegroundProperty, BindableProperty.FindRegistered(typeof(DrawingButton), "Foreground"));

        var list = new DrawingListBox { Padding = new Thickness(4), Foreground = new SolidColorBrush(Colors.Red) };
        Assert.AreEqual(new Thickness(4), list.Padding);
        DrawingTemplatedControl asBase = list;
        Assert.AreEqual(new Thickness(4), asBase.Padding, "Base-typed and derived-typed access see the same value.");
        list.Padding = new Thickness(-1);
        Assert.AreEqual(new Thickness(4), list.Padding, "Negative padding is rejected (validation), keeping the previous value.");
        var box = new DrawingTextBox(); box.Padding = new Thickness(-2);
        Assert.AreEqual(new Thickness(6, 0), box.Padding, "Metadata overrides keep the base validation.");
    }

    [TestMethod]
    public void ControlSpecificDefaultsAreMetadataOverrides()
    {
        Assert.AreEqual(new Thickness(6, 0), new DrawingTextBox().Padding);
        Assert.AreEqual(Thickness.Zero, new DrawingListBox().Padding);
        Assert.IsNull(new DrawingSlider().Foreground);
    }
}
