using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AntDesignInputMetricPriorityContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private static DrawingTemplatedControl Create(bool number) => number ? new DrawingNumericUpDown { Value = 27.5m } : new DrawingTextBox { Text = "保持中文" };
    private static void Size(DrawingTemplatedControl control, InputSize value)
    { if (control is DrawingTextBox text) InputAssist.SetSize(text, value); else InputNumberAssist.SetSize((DrawingNumericUpDown)control, value); }
    private static void Variant(DrawingTemplatedControl control, InputVariant value)
    { if (control is DrawingTextBox text) InputAssist.SetVariant(text, value); else InputNumberAssist.SetVariant((DrawingNumericUpDown)control, value); }
    private static DrawingControlTheme Derived(DrawingTemplatedControl owner)
    {
        Assert.IsTrue(owner.TryFindResource(owner.GetType(), out var theme));
        var setters = new List<DrawingStyleSetter>
            { new(DrawingElement.HeightProperty, 59d), new(DrawingElement.FontSizeProperty, 21d),
             new DrawingStyleSetter(DrawingTemplatedControl.PaddingProperty, new Thickness(22, 3)), new DrawingStyleSetter(DrawingElement.CornerRadiusProperty, new CornerRadius(12)),
             new DrawingStyleSetter(DrawingElement.BorderThicknessProperty, new Thickness(3d)) };
        if (owner is DrawingTextBox) setters.Add(new(DrawingTextBox.LineHeightProperty, 27d));
        return new DrawingControlTheme(owner.GetType(), new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Scope, setters)]), basedOn: (DrawingControlTheme)theme!);
    }
    private static void Layout(DrawingScene scene)
    { scene.Measure(1000, 700); scene.Arrange(new Rect(0, 0, 1000, 700)); }
    private static DrawingTextBox Editor(DrawingTemplatedControl control) => control as DrawingTextBox ?? control.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");

    [TestMethod]
    [DataRow(false, InputVariant.Outlined)]
    [DataRow(false, InputVariant.Filled)]
    [DataRow(false, InputVariant.Borderless)]
    [DataRow(false, InputVariant.Underlined)]
    [DataRow(true, InputVariant.Outlined)]
    [DataRow(true, InputVariant.Filled)]
    [DataRow(true, InputVariant.Borderless)]
    [DataRow(true, InputVariant.Underlined)]
    public void DerivedMetricsSurviveOrdinaryStatesAndOnlyChangedVariantMetricsWin(bool number, InputVariant variant)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var control = Create(number); scene.Content = control; control.Theme = Derived(control); Variant(control, variant);
        Layout(scene); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        foreach (var dark in new[] { false, true })
        foreach (var disabled in new[] { false, true })
        {
            scene.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light; control.IsEnabled = !disabled;
            control.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse)); if (!disabled) control.Focus();
            Layout(scene);
            Assert.AreEqual(59d, control.Height); Assert.AreEqual(21d, control.FontSize);
            Assert.AreEqual(new Thickness(22, 3), control.Padding); Assert.AreEqual(control.Padding, Editor(control).Padding);
            if (!number) Assert.AreEqual(27d, Editor(control).LineHeight);
            Assert.AreEqual(new CornerRadius(variant == InputVariant.Underlined ? 0 : 12), control.CornerRadius);
            Assert.AreEqual(new Thickness(variant == InputVariant.Borderless ? 0d : 3d), control.BorderThickness);
        }
        control.IsEnabled = true; Variant(control, InputVariant.Outlined);
        Size(control, InputSize.Large); Assert.AreEqual(40d, control.Height); Assert.AreEqual(16d, control.FontSize);
        Size(control, InputSize.Small); Assert.AreEqual(24d, control.Height); Assert.AreEqual(21d, control.FontSize);
        Size(control, InputSize.Medium); Layout(scene);
        if (!number) Assert.AreEqual(27d, Editor(control).LineHeight);
        Assert.AreEqual(59d, control.Height); Assert.AreEqual(21d, control.FontSize); Assert.AreEqual(new Thickness(22, 3), Editor(control).Padding);
        Assert.AreEqual(new CornerRadius(12), control.CornerRadius); Assert.AreEqual(new Thickness(3d), control.BorderThickness);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NormalMetricsFollowTokensAndLocalValuesSurviveSizeChangesAndTemplateWithdrawal(bool number)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var control = Create(number); scene.Content = control; Layout(scene); scene.OnLoaded();
        if (number)
        {
            control.Resources.SetToken(AntDesignComponentTokens.InputNumberHeight, 48d);
            control.Resources.SetToken(AntDesignComponentTokens.InputNumberFontSize, 18d);
            control.Resources.SetToken(AntDesignComponentTokens.InputNumberRadius, new CornerRadius(10));
            control.Resources.SetToken(AntDesignComponentTokens.InputNumberPadding, new Thickness(17, 5));
        }
        else
        {
            control.Resources["antd.control-height"] = 48d; control.Resources["antd.font-size"] = 18d;
            control.Resources["antd.corner-radius"] = new CornerRadius(10);
        }
        Assert.AreEqual(48d, control.Height); Assert.AreEqual(18d, control.FontSize); Assert.AreEqual(new CornerRadius(10), control.CornerRadius);
        if (number) Assert.AreEqual(new Thickness(17, 5), Editor(control).Padding);
        control.Height = 71; control.Padding = new Thickness(25, 6); Size(control, InputSize.Small);
        Assert.AreEqual(71d, control.Height); Assert.AreEqual(new Thickness(25, 6), Editor(control).Padding);
        control.ClearValue(DrawingElement.HeightProperty); control.ClearValue(DrawingTemplatedControl.PaddingProperty);
        Size(control, InputSize.Medium); Assert.AreEqual(48d, control.Height);
        var root = control.TemplateRoot!; control.Template = null;
        Assert.IsTrue(root.IsDisposed); Assert.AreEqual(48d, control.Height);
        control.ClearValue(DrawingTemplatedControl.TemplateProperty); Layout(scene);
        Assert.IsFalse(control.TemplateRoot!.IsDisposed); Assert.AreEqual(48d, control.Height);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedThemeAndSizeChangesPreserveEditorsAndStayWithinBudget()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var text = new DrawingTextBox { Text = "保持中文", Width = 320 }; using var number = new DrawingNumericUpDown { Value = 27.5m, Width = 320 };
        scene.Content = new DrawingStack { Children = { text, number } }; text.Theme = Derived(text); number.Theme = Derived(number);
        Layout(scene); scene.OnLoaded(); var editor = Editor(number); var textRoot = text.TemplateRoot; var numberRoot = number.TemplateRoot;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 200; i++)
        {
            scene.RequestedThemeVariant = (i & 1) == 0 ? ThemeVariant.Dark : ThemeVariant.Light;
            Size(text, InputSize.Small); Size(number, InputSize.Large); Layout(scene);
            Size(text, InputSize.Medium); Size(number, InputSize.Medium); Layout(scene);
        }
        watch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.WriteLine($"1000x700 DIP, 2 editors, 200 theme cycles/800 size changes: {watch.Elapsed.TotalMilliseconds:F2} ms, {allocated} B.");
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 5); Assert.IsTrue(allocated < 128 * 1024 * 1024);
        Assert.AreEqual(59d, text.Height); Assert.AreEqual(59d, number.Height); Assert.AreSame(editor, Editor(number));
        Assert.AreSame(textRoot, text.TemplateRoot); Assert.AreSame(numberRoot, number.TemplateRoot); Assert.AreEqual("保持中文", text.Text); Assert.AreEqual(27.5m, number.Value);
    }
}
