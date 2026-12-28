using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;
using Brush = MicroSugar.Mxui.Media.Brush;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public partial class AntDesignInputTests
{
    private static T Part<T>(DrawingTextBox owner, string name) where T : class, IDrawingElement => owner.TemplateNameScope!.Get<T>(name);
    private static Brush Token(DrawingElement owner, string key) { Assert.IsTrue(owner.TryFindResource("antd." + key, out var value)); return (Brush)value!; }

    [TestMethod]
    public void SizesVariantsStatusesAndDisabledFollowLocalTheme()
    {
        using var f = new InputRasterFixture();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        foreach (var variant in new[] { InputVariant.Outlined, InputVariant.Borderless, InputVariant.Filled, InputVariant.Underlined })
        foreach (var status in new[] { InputStatus.None, InputStatus.Error, InputStatus.Warning })
        {
            f.Scene.RequestedThemeVariant = theme;
            using var box = new DrawingTextBox { Width = 300, Text = "中文 / Input" };
            InputAssist.SetSize(box, size); InputAssist.SetVariant(box, variant); InputAssist.SetStatus(box, status);
            f.Scene.Children.Add(box); box.Measure(400, 100);
            Assert.AreEqual(size == InputSize.Small ? 24d : size == InputSize.Large ? 40d : 32d, box.Height);
            Assert.AreEqual(size == InputSize.Large ? 16d : 14d, box.FontSize);
            Assert.AreEqual(size == InputSize.Small ? 7d : 11d, box.Padding.Left);
            var halo = Part<AntDesignInteractionBorder>(box, "PART_FocusHalo");
            Assert.AreEqual(variant == InputVariant.Underlined, halo.IsUnderlined);
            Assert.AreEqual(variant is InputVariant.Outlined or InputVariant.Filled, halo.HaloEnabled);
            if (variant == InputVariant.Outlined || variant == InputVariant.Underlined)
                Assert.AreEqual(Token(box, status == InputStatus.Error ? "error" : status == InputStatus.Warning ? "warning" : "border"), box.BorderBrush);
            box.IsEnabled = false;
            Assert.AreEqual(variant == InputVariant.Borderless ? Brushes.Transparent : Token(box, "surface-disabled"), box.Background);
            Assert.AreEqual(Token(box, "text-disabled"), box.Foreground); Assert.AreEqual(CursorShape.No, box.Cursor);
            box.Background = Brushes.Gold; box.Padding = new Thickness(17, 3); box.IsEnabled = true;
            Assert.AreSame(Brushes.Gold, box.Background); Assert.AreEqual(new Thickness(17, 3), box.Padding);
            f.Scene.Children.Remove(box);
        }
        using var warning = new DrawingTextBox(); InputAssist.SetStatus(warning, InputStatus.Warning); f.Scene.Children.Add(warning); warning.Measure(300, 100);
        warning.Resources["antd.warning"] = Brushes.Gold; Assert.AreSame(Brushes.Gold, warning.BorderBrush);
        var validationSource = new object(); warning.PresentValidation(validationSource, "invalid");
        Assert.AreEqual(Token(warning, "error"), warning.BorderBrush); warning.PresentValidation(validationSource, null);
        Assert.AreSame(Brushes.Gold, warning.BorderBrush);
    }

    [TestMethod]
    public void AffixesClearUndoBindingsAndCompositionShareTheEditorViewport()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleInputs { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var box = page.Main; box.Focus(); f.Paint();
        Assert.IsTrue(box.TextViewportInsets.Left > 0 && box.TextViewportInsets.Right > 0);
        Assert.IsTrue(box.TryGetSemanticTextEditingGeometry(out var geometry));
        Assert.IsTrue(geometry.TryGetCaretBounds(0, out var caret));
        Assert.IsTrue(caret.X >= box.Padding.Left + box.BorderThickness.Left + box.TextViewportInsets.Left - 1, "IME/caret origin must clear the prefix");
        page.Model.Replace.Execute(null); f.Paint(); Assert.AreEqual(page.Model.Value, box.Text);
        var before = box.Text; var clear = Part<DrawingButton>(box, "PART_ClearButton");
        f.Click(clear); f.Paint(); Assert.AreEqual(string.Empty, box.Text); Assert.AreEqual(string.Empty, page.Model.Value);
        Assert.IsTrue(box.IsFocused); Assert.IsTrue(box.Undo()); f.Paint(); Assert.AreEqual(before, box.Text); Assert.AreEqual(before, page.Model.Value);
        box.OnTextComposition(new TextCompositionEventArgs("中"));
        Assert.IsFalse(box.ClearCommand.CanExecute(null)); Assert.IsFalse(box.Clear()); Assert.AreEqual(before, box.Text);
        box.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        page.Model.IsReadOnly = true; f.Paint(); Assert.IsFalse(clear.IsVisible); Assert.IsFalse(box.Clear());
        page.Model.IsReadOnly = false; box.Text = "😀e\u0301中"; InputAssist.SetCountLimit(box, 3); f.Paint();
        Assert.AreEqual("3 / 3", Part<DrawingTextBlock>(box, "PART_Count").Text);
        Assert.IsTrue(page.Area.TextViewportInsets.Bottom > 0);
        var areaChrome = Part<AntDesignInteractionBorder>(page.Area, "PART_FocusHalo");
        Assert.IsTrue(areaChrome.LayoutRect.Height < page.Area.LayoutRect.Height, "TextArea count sits outside its chrome");
        f.Click(Part<DrawingButton>(page.Password, "PART_RevealButton")); f.Paint(); Assert.IsTrue(page.Password.IsPasswordRevealed);
        page.Password.Focus(); page.Password.Selection = new(page.Password.Text.Length, 0);
        f.Scene.OnTextInput(new TextInputEventArgs("x")); f.Paint();
        var visibilityChanges = 0;
        page.Password.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingTextBox.IsPasswordRevealed)) visibilityChanges++; };
        Assert.IsFalse(Part<DrawingButton>(page.Password, "PART_RevealButton").Focusable);
        f.Click(Part<DrawingButton>(page.Password, "PART_RevealButton")); f.Paint();
        Assert.IsFalse(page.Password.IsPasswordRevealed); Assert.AreEqual(1, visibilityChanges, "One click must toggle visibility exactly once after typing");
        Assert.IsTrue(page.Password.IsFocused); Assert.IsTrue(page.Password.Text.EndsWith("x"));
        f.Click(Part<DrawingButton>(page.Password, "PART_RevealButton")); Assert.IsTrue(page.Password.IsPasswordRevealed);
        page.Main.Focus(); Assert.IsFalse(page.Password.IsPasswordRevealed, "Leaving the editor must still hide the password");
        Assert.AreEqual(3, visibilityChanges);
    }

    [TestMethod]
    public void FocusHoverRtlAndMotionPolicyKeepOneLayout()
    {
        using var f = new InputRasterFixture(); using var box = new DrawingTextBox { Width = 400, Text = "abcdef", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        InputAssist.SetPrefix(box, "Prefix"); InputAssist.SetSuffix(box, "Suffix"); f.Scene.Children.Add(box); f.Paint();
        f.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 100, Y = 16 });
        Assert.AreEqual(Token(box, "primary-hover"), box.BorderBrush);
        box.Focus(); f.Paint(); Assert.AreEqual(Token(box, "primary"), box.BorderBrush);
        var halo = Part<AntDesignInteractionBorder>(box, "PART_FocusHalo"); Assert.IsTrue(halo.HaloEnabled);
        f.Scene.IsReducedMotionPreferred = false; f.Scene.AnimationsEnabled = false; f.Paint();
        Assert.IsFalse(box.IsMotionEnabled); Assert.IsFalse(halo.IsMotionEnabled);
        var left = box.TextViewportInsets.Left; var right = box.TextViewportInsets.Right;
        box.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
        Assert.AreEqual(left, box.TextViewportInsets.Right, .001); Assert.AreEqual(right, box.TextViewportInsets.Left, .001);
        var prefix = Part<DrawingContentPresenter>(box, "PART_Prefix"); var suffix = Part<DrawingContentPresenter>(box, "PART_Suffix");
        Assert.IsTrue(prefix.LayoutRect.X > suffix.LayoutRect.X);
        box.IsEnabled = false; f.Paint(); Assert.IsFalse(halo.HaloEnabled);
        Assert.AreEqual(Token(box, "surface-disabled"), box.Background);
    }

    [TestMethod]
    public void TemplateRetirementReleasesAppearanceAndBorrowsUserContent()
    {
        using var f = new InputRasterFixture(); using var box = new DrawingTextBox { Text = "keep" }; using var prefix = new DrawingTextBlock { Text = "user" };
        InputAssist.SetPrefix(box, prefix); InputAssist.SetShowCount(box, true); InputAssist.SetSize(box, InputSize.Large);
        f.Scene.Children.Add(box); f.Paint(); Assert.AreEqual(40d, box.Height); Assert.IsTrue(box.TextViewportInsets.Left > 0);
        var old = box.TemplateRoot!; box.Padding = new Thickness(19, 2); box.Template = PlainTemplate(); f.Paint();
        Assert.IsTrue(old.IsDisposed); Assert.IsFalse(prefix.IsDisposed); Assert.IsNull(prefix.VisualParent);
        Assert.AreEqual(Thickness.Zero, box.TextViewportInsets); Assert.AreEqual(new Thickness(19, 2), box.Padding); Assert.AreEqual("keep", box.Text);
        Assert.IsTrue(box.Clear()); Assert.IsTrue(box.Undo()); Assert.AreEqual("keep", box.Text);
        using var plain = new DrawingTextBox { Theme = null, Template = PlainTemplate(), Text = "third party", TextViewportInsets = new Thickness(20, 0, 20, 0) };
        f.Scene.Children.Add(plain); f.Paint(); Assert.AreEqual(new Thickness(20, 0, 20, 0), plain.TextViewportInsets);
        Assert.IsTrue(plain.Clear()); Assert.IsTrue(plain.Undo()); Assert.AreEqual("third party", plain.Text);
    }
    private static DrawingControlTemplate PlainTemplate() => new(_ => new DrawingTextBoxPresenter(), context => context.RegisterName("PART_TextPresenter", context.Root));

    public static void RenderGallery(string folder)
    {
        Directory.CreateDirectory(folder);
        using var f = new InputRasterFixture(); using var page = new RenderSampleInputs { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); page.Main.Focus(); f.Paint();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        { f.Scene.RequestedThemeVariant = theme; f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"input-WinForms-{theme}.png")); }
        for (var i = 0; i < 5; i++) f.Paint();
        var memory = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++) { page.Model.Value = "输入更新 " + i; f.Paint(); }
        watch.Stop(); Console.WriteLine($"Input native GDI 1100x1400 @125% binding+layout+paint: {watch.Elapsed.TotalMilliseconds / 30:F2} ms/frame, {(GC.GetTotalAllocatedBytes(false) - memory) / 30} allocated B/frame.");
    }
}
