using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void NumberMotionRevealsResizesReversesAndHonorsPolicyAndRetirement()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        using var panel = new DrawingStack { Spacing = 20, ClipToBounds = false };
        var outside = new DrawingButton { Content = "outside", Height = 32 };
        var number = new DrawingNumericUpDown { Width = 400, Value = 1, Minimum = 0, Maximum = 100 };
        InputNumberAssist.SetSuffix(number, "kg"); panel.Children.Add(outside); panel.Children.Add(number); f.Scene.Children.Add(panel);
        f.Paint(); outside.Focus(); Settle();
        var layout = number.TemplateNameScope!.Get<AntDesignInputNumberLayout>("PART_NumberLayout");
        var up = number.TemplateNameScope.Get<DrawingButton>("PART_IncreaseButton"); var down = number.TemplateNameScope.Get<DrawingButton>("PART_DecreaseButton");
        var suffix = number.TemplateNameScope.Get<DrawingContentPresenter>("PART_Suffix"); var editor = (DrawingTextBox)number.EditorPart!;
        Assert.AreEqual(0d, layout.ControlsReveal); Assert.AreEqual(0d, up.LayoutRect.Width); Assert.IsFalse(up.IsHitTestVisible);
        var restSuffix = suffix.LayoutRect.X; var restInset = editor.TextViewportInsets.Right;
        f.Pointer(editor, PointerPhase.Moved); Assert.IsTrue(layout.IsAnimating); f.Paint();
        Assert.IsTrue(layout.ControlsReveal > 0 && layout.ControlsReveal < 1); Assert.IsTrue(up.Opacity > 0 && up.Opacity < 1);
        Assert.IsTrue(up.LayoutRect.Width > 0 && up.LayoutRect.Width < 22);
        Assert.AreEqual(restSuffix - up.LayoutRect.Width, suffix.LayoutRect.X, .001, "Suffix and text viewport follow the same reveal sample");
        Assert.AreEqual(restInset + up.LayoutRect.Width, editor.TextViewportInsets.Right, .001);
        Settle(); Assert.AreEqual(1d, layout.ControlsReveal); Assert.IsFalse(layout.IsAnimating); Assert.AreEqual(22d, up.LayoutRect.Width);
        f.Pointer(up, PointerPhase.Moved); f.Paint(); Assert.IsTrue(layout.UpButtonFraction > .5 && layout.UpButtonFraction < .6);
        var interrupted = layout.UpButtonFraction; f.Pointer(down, PointerPhase.Moved);
        Assert.AreEqual(interrupted, layout.UpButtonFraction, .001, "Retarget from the displayed height without a jump");
        Settle(); Assert.AreEqual(.4d, layout.UpButtonFraction, .001);
        Assert.AreEqual(.4d, up.LayoutRect.Height / (up.LayoutRect.Height + down.LayoutRect.Height), .001);
        f.Pointer(up, PointerPhase.Moved); Settle(); Assert.AreEqual(.6d, layout.UpButtonFraction, .001);
        f.Pointer(up, PointerPhase.Pressed); Assert.AreEqual(2m, number.Value);
        for (var i = 0; i < 40; i++) f.Paint(); Assert.IsTrue(number.Value > 2);
        var held = number.Value; f.Pointer(up, PointerPhase.Released); Settle(); Assert.AreEqual(held, number.Value, "Animated handles keep one capture and do not activate again on release");
        number.Value = 1;
        f.Pointer(outside, PointerPhase.Moved); f.Paint(); Assert.IsTrue(layout.ControlsReveal > 0 && layout.ControlsReveal < 1);
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.AreEqual(0d, layout.ControlsReveal); Assert.IsFalse(layout.IsAnimating); Assert.AreEqual(0d, up.Opacity);
        f.Pointer(editor, PointerPhase.Moved); f.Paint(); Assert.AreEqual(1d, layout.ControlsReveal); Assert.IsFalse(layout.IsAnimating);
        f.Pointer(up, PointerPhase.Moved); f.Paint(); Assert.AreEqual(.6d, layout.UpButtonFraction);
        f.Scene.AnimationsEnabled = true; f.Pointer(outside, PointerPhase.Moved); f.Paint(); Assert.IsTrue(layout.IsAnimating);
        f.Scene.IsReducedMotionPreferred = true; f.Paint(); Assert.AreEqual(0d, layout.ControlsReveal); Assert.IsFalse(layout.IsAnimating);
        InputNumberAssist.SetAlwaysShowControls(number, true); f.Paint(); Assert.AreEqual(1d, layout.ControlsReveal);
        InputNumberAssist.SetAlwaysShowControls(number, false); f.Scene.IsReducedMotionPreferred = false; f.Pointer(editor, PointerPhase.Moved); f.Paint();
        Assert.IsTrue(layout.IsAnimating); number.OnUnloaded(); Assert.IsFalse(layout.IsAnimating); number.OnLoaded(); f.Paint();
        Assert.AreSame(layout, number.TemplateNameScope!.Get<AntDesignInputNumberLayout>("PART_NumberLayout"));
        // The restored hover can begin at zero. Start the leave from a visible, settled reveal.
        f.Pointer(editor, PointerPhase.Moved); Settle();
        Assert.AreEqual(1d, layout.ControlsReveal);
        Assert.IsFalse(layout.IsAnimating);
        f.Pointer(outside, PointerPhase.Moved); f.Paint(); Assert.IsTrue(layout.IsAnimating);
        number.IsReadOnly = true; f.Paint(); Assert.IsFalse(layout.IsAnimating); Assert.IsFalse(up.IsVisible);
        number.IsReadOnly = false; f.Pointer(editor, PointerPhase.Moved); f.Paint(); Assert.IsTrue(layout.IsAnimating);
        number.Template = new DrawingControlTemplate(_ => new DrawingTextBox { Theme = null, Template = PlainTemplate() }, c => c.RegisterName("PART_TextBox", c.Root));
        Assert.IsTrue(layout.IsDisposed); Assert.IsFalse(layout.IsAnimating); Settle();
        Assert.IsFalse(f.Scene.Animations.HasActiveAnimations, "A retired template must not retain animation work");
        number.IncreaseCommand.Execute(null); Assert.AreEqual(2m, number.Value);
        void Settle() { for (var i = 0; i < 15; i++) f.Paint(); }
    }

    [TestMethod]
    public void NumberMotionMirrorsOnceAndPreservesLocalPartChoices()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        using var panel = new DrawingStack { Spacing = 20 }; var outside = new DrawingButton { Content = "outside", Height = 32 };
        var number = new DrawingNumericUpDown { Width = 400, Value = 1, FlowDirection = DrawingFlowDirection.RightToLeft };
        InputNumberAssist.SetPrefix(number, "数"); InputNumberAssist.SetSuffix(number, "kg"); panel.Children.Add(outside); panel.Children.Add(number); f.Scene.Children.Add(panel);
        f.Paint(); outside.Focus(); for (var i = 0; i < 15; i++) f.Paint();
        var editor = (DrawingTextBox)number.EditorPart!; var up = number.TemplateNameScope!.Get<DrawingButton>("PART_IncreaseButton");
        var suffix = number.TemplateNameScope.Get<DrawingContentPresenter>("PART_Suffix"); var prefix = number.TemplateNameScope.Get<DrawingContentPresenter>("PART_Prefix");
        var layout = number.TemplateNameScope.Get<AntDesignInputNumberLayout>("PART_NumberLayout");
        var rest = suffix.LayoutRect.X; var inset = editor.TextViewportInsets.Left; var fixedPrefix = prefix.LayoutRect.X;
        f.Pointer(editor, PointerPhase.Moved); f.Paint(); Assert.IsTrue(up.LayoutRect.Width > 0 && up.LayoutRect.Width < 22);
        Assert.AreEqual(rest + up.LayoutRect.Width, suffix.LayoutRect.X, .001); Assert.AreEqual(inset + up.LayoutRect.Width, editor.TextViewportInsets.Left, .001);
        Assert.AreEqual(fixedPrefix, prefix.LayoutRect.X, .001); for (var i = 0; i < 15; i++) f.Paint();
        up.Opacity = .35; up.Foreground = MicroSugar.Mxui.Media.Brushes.Gold;
        layout.ControlsReveal = .75; f.Pointer(outside, PointerPhase.Moved); f.Paint();
        Assert.AreEqual(.75, layout.ControlsReveal); Assert.AreEqual(16.5, up.LayoutRect.Width, .001);
        for (var i = 0; i < 15; i++) f.Paint(); // Let the declared brush transition reach the local destination.
        Assert.AreEqual(.35, up.Opacity); Assert.AreSame(MicroSugar.Mxui.Media.Brushes.Gold, up.Foreground); Assert.IsFalse(layout.IsAnimating);
    }

    [TestMethod]
    public void NumberHoldAndOptInWheelWorkWithMotionDisabled()
    {
        using var f = new InputRasterFixture(); using var number = new DrawingNumericUpDown { Width = 300, Minimum = 0, Maximum = 100, Value = 10 };
        f.Scene.AnimationsEnabled = false; f.Scene.Children.Add(number); f.Paint();
        var editor = (DrawingTextBox)number.EditorPart!; editor.Focus(); f.Paint();
        var up = number.TemplateNameScope!.Get<DrawingButton>("PART_IncreaseButton");
        f.Pointer(up, PointerPhase.Moved); f.Pointer(up, PointerPhase.Pressed); Assert.AreEqual(11m, number.Value);
        for (var i = 0; i < 40; i++) f.Paint();
        Assert.IsTrue(number.Value > 11, "Functional press repeat must continue when appearance motion is disabled");
        var held = number.Value; f.Pointer(up, PointerPhase.Released); Assert.AreEqual(held, number.Value, "Release must not activate a second click");
        for (var i = 0; i < 30; i++) f.Paint(); Assert.AreEqual(held, number.Value);
        f.Pointer(editor, PointerPhase.WheelChanged, 120); Assert.AreEqual(held, number.Value, "Wheel is disabled by default");
        number.IsWheelEnabled = true; f.Pointer(editor, PointerPhase.WheelChanged, 120); Assert.AreEqual(held + 1, number.Value);
        number.IsReadOnly = true; f.Pointer(editor, PointerPhase.WheelChanged, 120); Assert.AreEqual(held + 1, number.Value);
    }

    [TestMethod]
    public void NumberTabVisitsEditorOnceAndProgrammaticFocusAcceptsText()
    {
        using var f = new InputRasterFixture(); using var panel = new DrawingStack();
        var before = new DrawingButton { Content = "before" }; var after = new DrawingButton { Content = "after" };
        var number = new DrawingNumericUpDown { Value = 2 }; panel.Children.Add(before); panel.Children.Add(number); panel.Children.Add(after);
        f.Scene.Children.Add(panel); f.Paint(); before.Focus();
        f.Scene.OnKeyDown(new(Key.Tab)); Assert.IsTrue(number.EditorPart!.IsFocused);
        f.Scene.OnKeyDown(new(Key.Tab)); Assert.IsTrue(after.IsFocused);
        f.Scene.OnKeyDown(new(Key.Tab, ModifierKeys.Shift)); Assert.IsTrue(number.EditorPart.IsFocused);
        f.Scene.OnKeyDown(new(Key.Tab, ModifierKeys.Shift)); Assert.IsTrue(before.IsFocused);
        number.Focus(); Assert.IsTrue(number.EditorPart.IsFocused); ((DrawingTextBox)number.EditorPart).Selection = new(0, 1);
        f.Scene.OnTextInput(new TextInputEventArgs("3")); f.Scene.OnKeyDown(new(Key.Enter)); Assert.AreEqual(3m, number.Value);
    }

    [TestMethod]
    public void NumberCommandsDraftsBoundsAndKeyboardUpdateTheViewModel()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleInputNumbers(); f.Scene.Children.Add(page); f.Paint();
        var number = page.Amount; var editor = (DrawingTextBox)number.EditorPart!; editor.Focus(); f.Paint();
        var up = number.TemplateNameScope!.Get<DrawingButton>("PART_IncreaseButton");
        f.Click(up); f.Paint(); Assert.AreEqual(12.75m, page.Model.Value); Assert.IsTrue(editor.IsFocused);
        Assert.AreEqual("12.75", editor.Text); Assert.IsFalse(up.Focusable);
        f.Scene.OnKeyDown(new(Key.Up)); Assert.AreEqual(13m, page.Model.Value);
        number.IsKeyboardEnabled = false; f.Scene.OnKeyDown(new(Key.Up)); Assert.AreEqual(13m, page.Model.Value); number.IsKeyboardEnabled = true;
        page.Model.Value = 9999.9m; number.IncreaseCommand.Execute(null); Assert.AreEqual(10000m, page.Model.Value);
        Assert.IsFalse(number.IncreaseCommand.CanExecute(null)); Assert.IsTrue(number.DecreaseCommand.CanExecute(null));
        editor.Selection = new(0, editor.Text.Length); f.Scene.OnTextInput(new TextInputEventArgs("2.125"));
        Assert.AreEqual(10000m, number.Value, "Typing remains a draft until commit"); Assert.IsTrue(number.CanIncrease);
        f.Scene.OnKeyDown(new(Key.Enter)); Assert.AreEqual(2.13m, page.Model.Value); Assert.AreEqual("2.13", editor.Text);
        editor.Text = "invalid"; Assert.IsFalse(number.CommitText()); Assert.IsTrue(number.HasInvalidText); Assert.AreEqual(2.13m, number.Value);
        f.Scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(number.HasInvalidText); Assert.AreEqual("2.13", editor.Text);
        editor.Text = ""; number.CommitCommand.Execute(null); Assert.IsNull(page.Model.Value); Assert.AreEqual("", editor.Text);
        page.Model.Value = 10; number.IsReadOnly = true; Assert.IsFalse(number.IncreaseCommand.CanExecute(null));
        number.IncreaseCommand.Execute(null); number.Spin(1); Assert.AreEqual(10m, number.Value);
        number.IsReadOnly = false; number.IsEnabled = false; Assert.IsFalse(number.CanIncrease); Assert.IsFalse(number.CommitCommand.CanExecute(null));
        number.IsEnabled = true; editor.Focus(); f.Scene.OnTextComposition(new TextCompositionEventArgs("1"));
        Assert.IsFalse(number.CommitText()); number.Spin(1); Assert.AreEqual(10m, number.Value);
        f.Scene.OnTextComposition(new TextCompositionEventArgs(""));
        number.Value = null; number.Minimum = 0; number.Spin(-1); Assert.AreEqual(0m, number.Value);
        number.Maximum = decimal.MaxValue; number.Value = decimal.MaxValue; number.Spin(1); Assert.AreEqual(decimal.MaxValue, number.Value);
    }

    [TestMethod]
    public void NumberAppearanceThemeRtlAndTemplateRetirementRemainScoped()
    {
        using var f = new InputRasterFixture(); using var number = new DrawingNumericUpDown { Width = 360, Value = 1234.5m, CultureName = "de-DE", FormatString = "N2" };
        using var prefix = new DrawingTextBlock { Text = "user prefix" }; InputNumberAssist.SetPrefix(number, prefix); InputNumberAssist.SetSuffix(number, "EUR");
        f.Scene.Children.Add(number); f.Paint(); Assert.AreEqual("1.234,50", number.Text);
        number.Text = "1.234,75"; Assert.IsTrue(number.CommitText()); Assert.AreEqual(1234.75m, number.Value);
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        foreach (var variant in new[] { InputVariant.Outlined, InputVariant.Filled, InputVariant.Borderless, InputVariant.Underlined })
        {
            f.Scene.RequestedThemeVariant = theme; InputNumberAssist.SetSize(number, size); InputNumberAssist.SetVariant(number, variant); f.Paint();
            Assert.AreEqual(size == InputSize.Small ? 24d : size == InputSize.Large ? 40d : 32d, number.Height);
            Assert.AreEqual(size == InputSize.Large ? 16d : 14d, ((DrawingTextBox)number.EditorPart!).FontSize);
            Assert.AreEqual(variant == InputVariant.Borderless ? 0d : 1d, number.BorderThickness);
        }
        InputNumberAssist.SetVariant(number, InputVariant.Outlined); InputNumberAssist.SetStatus(number, InputStatus.Warning); f.Paint();
        Assert.AreEqual(Token(number, "warning"), number.BorderBrush);
        ((DrawingTextBox)number.EditorPart!).Focus(); f.Paint(); Assert.IsTrue(number.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_NumberChrome").HaloEnabled);
        var editor = (DrawingTextBox)number.EditorPart!; var left = editor.TextViewportInsets.Left; var right = editor.TextViewportInsets.Right;
        number.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
        Assert.AreEqual(left, editor.TextViewportInsets.Right, .001); Assert.AreEqual(right, editor.TextViewportInsets.Left, .001);
        Assert.IsTrue(number.TemplateNameScope.Get<DrawingContentPresenter>("PART_Prefix").LayoutRect.X > number.TemplateNameScope.Get<DrawingContentPresenter>("PART_Suffix").LayoutRect.X);
        InputNumberAssist.SetShowControls(number, false); f.Paint(); Assert.IsFalse(number.TemplateNameScope.Get<DrawingButton>("PART_IncreaseButton").IsVisible);
        number.Height = 55; number.IsEnabled = false; f.Paint(); Assert.AreEqual(55d, number.Height); Assert.AreEqual(Token(number, "surface-disabled"), number.Background);
        var old = number.TemplateRoot!; number.Theme = null;
        number.Template = new DrawingControlTemplate(_ => new DrawingTextBox { Theme = null, Template = PlainTemplate() }, c => c.RegisterName("PART_TextBox", c.Root)); f.Paint();
        Assert.IsTrue(old.IsDisposed); Assert.IsFalse(prefix.IsDisposed); Assert.IsNull(prefix.VisualParent); Assert.AreEqual(55d, number.Height);
        number.IsEnabled = true; number.Text = "7,5"; Assert.IsTrue(number.CommitText()); number.IncreaseCommand.Execute(null); Assert.AreEqual(8.5m, number.Value);
        Assert.AreEqual(Thickness.Zero, ((DrawingTextBox)number.EditorPart!).TextViewportInsets);
    }

    public static void RenderNumberGallery(string folder)
    {
        Directory.CreateDirectory(folder);
        using var f = new InputRasterFixture(); using var page = new RenderSampleInputNumbers { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        ((DrawingTextBox)page.Amount.EditorPart!).Focus();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        { f.Scene.RequestedThemeVariant = theme; f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"input-number-WinForms-{theme}.png")); }
        for (var i = 0; i < 5; i++) f.Paint();
        var memory = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++) { page.Model.Value = i + .25m; f.Paint(); }
        watch.Stop(); Console.WriteLine($"InputNumber native GDI 1100x1400 @125% binding+layout+paint: {watch.Elapsed.TotalMilliseconds / 30:F2} ms/frame, {(GC.GetTotalAllocatedBytes(false) - memory) / 30} allocated B/frame.");
        f.Scene.IsReducedMotionPreferred = false;
        var up = page.Amount.TemplateNameScope!.Get<DrawingButton>("PART_IncreaseButton");
        var down = page.Amount.TemplateNameScope.Get<DrawingButton>("PART_DecreaseButton");
        memory = GC.GetTotalAllocatedBytes(true); watch.Restart();
        for (var i = 0; i < 60; i++)
        { if (i % 15 == 0) f.Pointer(i % 30 == 0 ? up : down, PointerPhase.Moved); page.Model.Value = i + .25m; f.Paint(); }
        watch.Stop(); Console.WriteLine($"InputNumber GDI motion + pointer + binding + layout + paint 1100x1400 @125%: {watch.Elapsed.TotalMilliseconds / 60:F2} ms/frame, {(GC.GetTotalAllocatedBytes(false) - memory) / 60} allocated B/frame.");
        for (var i = 0; i < 15; i++) f.Paint(); Assert.IsFalse(page.Amount.TemplateNameScope.Get<AntDesignInputNumberLayout>("PART_NumberLayout").IsAnimating);
    }

    public static void RenderNumberMotionFrames(string folder)
    {
        Directory.CreateDirectory(folder);
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        using var panel = new DrawingStack { Width = 1000, Spacing = 20, Margin = new Thickness(24), ClipToBounds = false };
        var title = new DrawingTextBlock { Text = "InputNumber · Styles motion · GDI 125%", FontSize = 24 };
        var outside = new DrawingButton { Content = "移出 / Leave", Width = 500, Height = 32 };
        var number = new DrawingNumericUpDown { Width = 500, Value = 12.5m };
        InputNumberAssist.SetPrefix(number, "¥"); InputNumberAssist.SetSuffix(number, "CNY");
        panel.Children.Add(title); panel.Children.Add(outside); panel.Children.Add(number);
        panel.Children.Add(new DrawingTextBlock { Text = "渐显展开 → 上箭头 60% → 下箭头 60% → 淡出收起" });
        f.Scene.Children.Add(panel); f.Paint(); outside.Focus(); for (var i = 0; i < 15; i++) f.Paint();
        var frame = 0; Capture(8);
        f.Pointer(number.EditorPart!, PointerPhase.Moved); Capture(18);
        f.Pointer(number.TemplateNameScope!.Get<DrawingButton>("PART_IncreaseButton"), PointerPhase.Moved); Capture(18);
        f.Pointer(number.TemplateNameScope.Get<DrawingButton>("PART_DecreaseButton"), PointerPhase.Moved); Capture(18);
        f.Pointer(outside, PointerPhase.Moved); Capture(18);
        void Capture(int count) { for (var i = 0; i < count; i++) { f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"frame-{frame++:D3}.png")); } }
    }
}
