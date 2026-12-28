using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingColorDesignContractTests
{
    [TestMethod]
    public void FormatsPreserveColorPrecisionAndInvalidDraftsNeverReplaceTheValue()
    {
        var color = Color.FromArgb(137, 17, 118, 251);
        var picker = new DrawingColorPicker { SelectedColor = color };
        foreach (var format in new[] { DrawingColorFormat.Rgb, DrawingColorFormat.Hsb, DrawingColorFormat.Hex })
        { picker.Format = format; Assert.AreEqual(color, picker.SelectedColor); Assert.AreEqual(format, picker.Editor.Format); }
        picker.Text = "rgba(22, 119, 255, 0.5)"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual(Color.FromArgb(128, 22, 119, 255), picker.SelectedColor);
        picker.Text = "hsb(120, 100%, 100%)"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual(Colors.Lime, picker.SelectedColor);
        picker.Text = "rgba(10, 20, 30, 2)"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual(Color.FromRgb(10, 20, 30), picker.SelectedColor, "CSS clamps alpha to its reference range.");
        picker.Text = "rgba(10, 20)"; Assert.IsFalse(picker.CommitText()); Assert.AreEqual(Color.FromRgb(10, 20, 30), picker.SelectedColor);
        picker.Text = "#8000FF00"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual((byte)128, picker.SelectedColor.A, "Keep the framework's established alpha-first hex convention.");
    }

    [TestMethod]
    public void GradientSelectionColorEditingAndClearRemainSynchronizedWithoutLosingStops()
    {
        var picker = new DrawingColorPicker { Gradient = new LinearGradientBrush(Colors.Red, Colors.Blue), Mode = DrawingColorPickerMode.Gradient, AllowGradient = true, AllowClear = true };
        Assert.AreEqual(Colors.Red, picker.SelectedColor);
        picker.SelectedStopIndex = 1; Assert.AreEqual(Colors.Blue, picker.SelectedColor);
        picker.SetHsv(120, 1, 1); Assert.AreEqual(Colors.Lime, picker.Gradient.GradientStops[1].Color); Assert.AreEqual(Colors.Red, picker.Gradient.GradientStops[0].Color);
        picker.SelectedColor = Colors.Yellow; Assert.AreEqual(Colors.Yellow, picker.Gradient.GradientStops[1].Color);
        Assert.AreSame(picker.Gradient, picker.PreviewBrush);
        Assert.IsTrue(picker.Editor.Clear()); Assert.IsTrue(picker.IsCleared); Assert.IsNull(picker.PreviewBrush); Assert.AreEqual(2, picker.Gradient.GradientStops.Count);
        picker.IsCleared = false; Assert.IsNotNull(picker.PreviewBrush);
        picker.Gradient = new LinearGradientBrush(Colors.Black, Colors.White); picker.SelectedStopIndex = 100;
        Assert.AreEqual(1, picker.SelectedStopIndex); Assert.AreEqual(Colors.White, picker.SelectedColor);
        Assert.AreEqual(picker.SelectedColor, picker.Editor.SelectedColor);
    }

    [TestMethod]
    public void GradientBarSortsMovesKeepsTheSelectedOccurrenceAndSupportsTwoWayBindings()
    {
        var model = new GradientModel(); var bar = new DrawingColorGradientBar();
        bar.SetBinding(DrawingColorGradientBar.GradientProperty, new TypedBinding<GradientModel, LinearGradientBrush>(model, m => m.Value, nameof(GradientModel.Value), BindingMode.TwoWay, (m, value) => m.Value = value));
        Assert.IsTrue(bar.AddStop(.5)); Assert.AreEqual(3, model.Value.GradientStops.Count); Assert.AreEqual(1, bar.SelectedIndex);
        var inserted = model.Value.GradientStops[1].Color;
        Assert.IsTrue(bar.MoveSelectedStop(1)); Assert.AreEqual(1, bar.SelectedIndex); Assert.AreEqual(inserted, model.Value.GradientStops[1].Color, "Equal-offset stops retain their stable occurrence order.");
        Assert.IsTrue(bar.RemoveSelectedStop()); Assert.AreEqual(2, model.Value.GradientStops.Count); Assert.IsFalse(bar.RemoveSelectedStop());
        model.Value = new LinearGradientBrush(Colors.Red, Colors.Blue); Assert.AreSame(model.Value, bar.Gradient);
        bar.IsReadOnly = true; Assert.IsFalse(bar.AddStop(.2)); Assert.IsFalse(bar.MoveSelectedStop(.2));
        bar.IsReadOnly = false; bar.IsEnabled = false; Assert.IsFalse(bar.RemoveSelectedStop());
    }

    [TestMethod]
    public void AlphaLockAndEmptyStateRemainDistinctFromTransparentColor()
    {
        var view = new DrawingColorView { SelectedColor = Color.FromArgb(87, 1, 2, 3), IsAlphaEnabled = false, AllowClear = true };
        view.SetHsv(240, 1, 1, 1); Assert.AreEqual((byte)87, view.SelectedColor.A);
        view.Text = "#FF0000"; Assert.IsTrue(view.CommitText()); Assert.AreEqual((byte)87, view.SelectedColor.A);
        view.IsAlphaEnabled = true; view.SetHsv(240, 1, 1, 0); Assert.IsFalse(view.IsCleared); Assert.IsNotNull(view.PreviewBrush);
        Assert.IsTrue(view.Clear()); Assert.IsTrue(view.IsCleared); Assert.IsNull(view.PreviewBrush);
        view.SetHsv(240, 1, 1, 0); Assert.IsFalse(view.IsCleared);
        view.IsReadOnly = true; Assert.IsFalse(view.Clear()); Assert.IsFalse(view.SetHsv(120, 1, 1));
    }

    [TestMethod]
    public void OptionalColorPartsDetachAndAThirdPartyTemplateKeepsEveryFunctionalOperation()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var view = new DrawingColorView { AllowGradient = true }; scene.Children.Add(view);
        var format = view.TemplateNameScope!.Get<DrawingComboBox>("PART_Format");
        var bar = view.TemplateNameScope.Get<DrawingColorGradientBar>("PART_Gradient");
        format.SelectedIndex = 2; Assert.AreEqual(DrawingColorFormat.Hsb, view.Format);
        view.Theme = new DrawingControlTheme(typeof(DrawingColorView), template: new DrawingControlTemplate(_ => new DrawingPanel()));
        Assert.IsTrue(format.IsDisposed); Assert.IsFalse(bar.AddStop(.4)); Assert.AreEqual(DrawingColorFormat.Hsb, view.Format); Assert.AreEqual(2, view.Gradient.GradientStops.Count);
        view.SetHsv(120, 1, 1); Assert.AreEqual(Colors.Lime, view.SelectedColor);
        var independent = new DrawingColorPicker { Template = new DrawingControlTemplate(_ => new DrawingPanel()), Format = DrawingColorFormat.Rgb };
        independent.Text = "rgb(10, 20, 30)"; Assert.IsTrue(independent.CommitText()); Assert.AreEqual(Color.FromRgb(10, 20, 30), independent.SelectedColor);
        Assert.IsTrue(independent.SetHsv(0, 1, 1)); Assert.AreEqual(Colors.Red, independent.SelectedColor);
    }

    [TestMethod]
    public void SplitFlyoutHasAutomaticScopeAndReplacingItRetiresTheOldAssociation()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var menu = new DrawingMenuFlyout(); menu.Items.Add(new DrawingMenuItem { Header = "Action" });
        var split = new DrawingSplitButton { Content = "Run", DropDownFlyout = menu }; scene.Children.Add(split);
        Assert.AreSame(split, menu.LogicalParent);
        var clicks = 0; split.Click += (_, _) => clicks++;
        split.TemplateNameScope!.Get<DrawingButton>("PART_SecondaryButton").OnClick(); Assert.AreEqual(0, clicks);
        split.OnClick(); Assert.AreEqual(1, clicks);
        var next = new DrawingMenuFlyout(); split.DropDownFlyout = next; Assert.IsNull(menu.LogicalParent); Assert.IsFalse(menu.IsDisposed); Assert.AreSame(split, next.LogicalParent);
        next.Dispose(); Assert.IsNull(split.DropDownFlyout);
        var retained = new DrawingMenuFlyout(); split.DropDownFlyout = retained; split.Dispose();
        Assert.IsNull(retained.LogicalParent); Assert.IsFalse(retained.IsDisposed);
    }

    private sealed class GradientModel : INotifyPropertyChanged
    {
        private LinearGradientBrush _value = new(Colors.Black, Colors.White);
        public LinearGradientBrush Value { get => _value; set { _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
