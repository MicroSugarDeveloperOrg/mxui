using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Core selector affordances (ComboBox, pickers, multi-select) usable by any theme.</summary>
[TestClass]
public class DrawingSelectionAffordanceContractTests
{
    [TestMethod]
    public void ComboBoxClearAndBusyFollowSelectionAndLoading()
    {
        using var combo = new DrawingComboBox { ItemsSource = new[] { "a", "b" } };
        Assert.IsFalse(combo.AllowClear, "ComboBox clear stays off by default (previous behavior).");
        combo.AllowClear = true; combo.InvalidateVisual();
        Assert.IsFalse(combo.IsClearButtonVisible, "Nothing selected.");
        combo.SelectedIndex = 1; combo.InvalidateVisual();
        Assert.IsTrue(combo.IsClearButtonVisible);
        combo.IsEnabled = false; combo.InvalidateVisual();
        Assert.IsFalse(combo.IsClearButtonVisible, "Disabled selectors cannot be cleared.");
        Assert.IsFalse(combo.IsBusy);
        combo.IsLoading = true; Assert.IsTrue(combo.IsBusy);
    }

    [TestMethod]
    public void PickerAndMultiSelectKeepClearOnByDefault()
    {
        using var picker = new DrawingDatePicker();
        Assert.IsTrue(picker.AllowClear);
        Assert.IsFalse(picker.IsClearButtonVisible, "No date to clear.");
        picker.SelectedDate = new DateTime(2026, 11, 4); picker.InvalidateVisual();
        Assert.IsTrue(picker.IsClearButtonVisible);
        picker.AllowClear = false; Assert.IsFalse(picker.IsClearButtonVisible);

        using var color = new DrawingColorPicker();
        Assert.IsFalse(color.AllowClear, "The color picker keeps its previous default through the shared property.");
#pragma warning disable MSTEST0032 // Deliberate inherited-property alias contract; keep the assertion if a derived alias is introduced.
        Assert.AreSame(DrawingPickerBase.AllowClearProperty, DrawingColorPicker.AllowClearProperty);
#pragma warning restore MSTEST0032

        using var multi = new DrawingMultiSelect { ItemsSource = new[] { "a", "b" } };
        Assert.IsTrue(multi.AllowClear);
        Assert.IsFalse(multi.IsClearButtonVisible);
    }

    [TestMethod]
    public void AssistAliasesAreTheCoreProperties()
    {
        using var combo = new DrawingComboBox(); using var picker = new DrawingDatePicker(); using var multi = new DrawingMultiSelect();
        SelectAssist.SetPrefix(combo, "@"); SelectAssist.SetSuffix(combo, "!"); SelectAssist.SetAllowClear(combo, true); SelectAssist.SetIsLoading(combo, true);
        PickerAssist.SetPrefix(picker, "from"); PickerAssist.SetAllowClear(picker, false);
        MultiSelectAssist.SetAllowClear(multi, false);
        Assert.AreEqual("@", combo.InnerLeftContent); Assert.AreEqual("!", combo.InnerRightContent); Assert.IsTrue(combo.AllowClear); Assert.IsTrue(combo.IsLoading);
        Assert.AreEqual("from", picker.InnerLeftContent); Assert.IsFalse(picker.AllowClear);
        Assert.IsFalse(multi.AllowClear);
    }
}
