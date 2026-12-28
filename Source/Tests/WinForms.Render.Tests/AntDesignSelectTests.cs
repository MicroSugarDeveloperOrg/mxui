using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;
using Brushes = MicroSugar.Mxui.Media.Brushes;
namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void DropdownMotionUsesPresentedAnchorAfterAncestorTranslation()
    {
        using var f=new InputRasterFixture();f.Scene.IsReducedMotionPreferred=false;
        using var panel=new DrawingPanel {RenderTransform=DrawingTransform.Translation(0,-300)};
        using var combo=new DrawingComboBox {Width=250,Height=32,Margin=new Thickness(0,400,0,0),ItemsSource=new[]{"Alpha","Alpine"}};
        panel.Children.Add(combo);f.Scene.Children.Add(panel);f.Paint();combo.IsDropDownOpen=true;
        var presenter=(AntDesignSelectPopupPresenter)combo.DropDownPopup.TemplateRoot!;
        Assert.AreEqual(.8,presenter.RenderTransform.M22,.001);
        Assert.AreEqual(0d,presenter.RenderTransform.OffsetY,.001,"A popup below the presented anchor must expand downwards, even if the untransformed layout is lower.");
    }

    private static T SelectPart<T>(DrawingComboBox combo, string name) where T : class, IDrawingElement => combo.TemplateNameScope!.Get<T>(name);
    private static DrawingListBoxItem SelectRow(DrawingComboBox combo, int index) => SelectWalk(combo.DropDownList).OfType<DrawingListBoxItem>().Single(row => row.ItemIndex == index);

    [TestMethod]
    public void SelectSizesVariantsStatusesAndThemeOverrides()
    {
        using var f = new InputRasterFixture();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        foreach (var variant in new[] { InputVariant.Outlined, InputVariant.Filled, InputVariant.Borderless, InputVariant.Underlined })
        foreach (var status in new[] { InputStatus.None, InputStatus.Error, InputStatus.Warning })
        {
            f.Scene.RequestedThemeVariant = theme; using var combo = new DrawingComboBox { Width = 300, ItemsSource = new[] { "北京", "杭州" }, PlaceholderText = "请选择" };
            SelectAssist.SetSize(combo, size); SelectAssist.SetVariant(combo, variant); SelectAssist.SetStatus(combo, status); f.Scene.Children.Add(combo); combo.Measure(400, 100);
            Assert.AreEqual(size == InputSize.Small ? 24d : size == InputSize.Large ? 40d : 32d, combo.Height); Assert.AreEqual(size == InputSize.Large ? 16d : 14d, combo.FontSize);
            Assert.AreEqual(variant == InputVariant.Underlined, SelectPart<AntDesignInteractionBorder>(combo, "PART_SelectChrome").IsUnderlined);
            combo.Background = Brushes.Gold; combo.IsEnabled = false; Assert.AreSame(Brushes.Gold, combo.Background); Assert.IsFalse(combo.OpenCommand.CanExecute(null));
            f.Scene.Children.Remove(combo);
        }
    }

    [TestMethod]
    public void SelectPointerKeyboardCommitDisabledClearAndModelUpdates()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleSelects { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        page.Model.Replace.Execute(null); f.Paint(); var combo = page.Main; Assert.AreSame(page.Model.Selected, combo.SelectedItem);
        f.Click(combo); f.Paint(); Assert.IsTrue(combo.IsDropDownOpen); Assert.AreEqual(0d, combo.DropDownList.BorderThickness); Assert.AreEqual(4d, combo.DropDownPopup.Padding.Top);
        Assert.IsFalse(SelectRow(combo, 1).IsInputEnabled); f.Click(SelectRow(combo, 1)); f.Paint(); Assert.AreSame(page.Model.Options[2], combo.SelectedItem); Assert.IsTrue(combo.IsDropDownOpen);
        var disabledLabel = SelectWalk(SelectRow(combo, 1)).OfType<DrawingTextBlock>().Single(); Assert.IsNotNull(disabledLabel.Foreground); Assert.AreEqual(SelectRow(combo, 1).Foreground, disabledLabel.Foreground);
        combo.SelectedIndex = 0; combo.IsDropDownOpen = false; combo.IsDropDownOpen = true; f.Paint(); f.Scene.OnKeyDown(new KeyEventArgs(Key.Down));
        Assert.AreEqual(2, combo.DropDownList.SelectedIndex); Assert.AreEqual(0, combo.SelectedIndex, "Navigation must not commit");
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Escape)); f.Paint(); Assert.AreEqual(0, combo.SelectedIndex); Assert.IsFalse(combo.IsDropDownOpen);
        combo.IsDropDownOpen = true; f.Paint(); f.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); f.Scene.OnKeyDown(new KeyEventArgs(Key.Return)); f.Paint();
        Assert.AreSame(page.Model.Options[2], combo.SelectedItem); Assert.AreSame(combo.SelectedItem, page.Model.Selected);
        page.Model.Rename.Execute(null); f.Paint(); Assert.IsTrue(combo.SelectionBoxItem!.ToString()!.StartsWith("更新城市"));
        f.Pointer(combo, PointerPhase.Moved); f.Paint(); var clear = SelectPart<DrawingButton>(combo, "PART_ClearButton"); Assert.IsTrue(clear.IsVisible); f.Click(clear); f.Paint();
        Assert.AreEqual(-1, combo.SelectedIndex); Assert.IsNull(page.Model.Selected); Assert.IsFalse(combo.IsDropDownOpen, "Clear must not toggle the parent");
        page.Model.Add.Execute(null); combo.IsDropDownOpen = true; f.Paint(); Assert.AreEqual(page.Model.Options.Count, combo.DropDownList.ItemsSource!.Cast<object?>().Count());
    }

    [TestMethod]
    public void SelectSearchSeparatesQueryFromValueShowsEmptyAndPreservesFreeText()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleSelects { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var combo = page.Search; combo.SelectedIndex = 2; combo.IsDropDownOpen = true; f.Paint(); var editor = (DrawingTextBox)combo.EditorPart!; Assert.IsTrue(editor.IsFocused);
        f.Scene.OnTextInput(new TextInputEventArgs("HZ")); f.Paint(); Assert.AreEqual("HZ", combo.SearchText); Assert.AreEqual("HZ", page.Model.Query); Assert.AreSame(page.Model.Options[2], combo.SelectedItem);
        Assert.AreEqual(1, combo.Suggestions.Count); Assert.AreSame(page.Model.Options[4], combo.Suggestions[0]);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Return)); f.Paint(); Assert.AreSame(page.Model.Options[4], combo.SelectedItem); Assert.AreEqual("", combo.SearchText); Assert.IsFalse(combo.IsDropDownOpen);
        combo.IsDropDownOpen = true; f.Paint(); f.Scene.OnTextInput(new TextInputEventArgs("no match")); f.Paint(); Assert.AreEqual(0, combo.Suggestions.Count); Assert.IsTrue(combo.IsDropDownOpen); Assert.IsFalse(combo.DropDownList.IsVisible); Assert.IsNotNull(combo.DropDownPopup.VisualParent);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Escape)); f.Paint(); Assert.AreSame(page.Model.Options[4], combo.SelectedItem); Assert.AreEqual("", combo.SearchText);
        combo.SelectedIndex = -1; f.Paint(); Assert.AreEqual("", editor.Text);
        using var free = new DrawingAutoCompleteBox { ItemsSource = new[] { "Alpha", "Alpine" }, Text = "al" }; CollectionAssert.AreEqual(new object?[] { "Alpha", "Alpine" }, free.Suggestions.ToArray()); free.Text = "unlisted"; Assert.AreEqual("unlisted", free.Text); Assert.AreEqual(-1, free.SelectedIndex); Assert.IsFalse(free.IsSearchEnabled);
        combo.IsDropDownOpen = true; f.Paint(); editor.OnTextComposition(new TextCompositionEventArgs("中")); var before = combo.SelectedItem;
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Down) { IsComposing = true }); Assert.AreSame(before, combo.SelectedItem); Assert.IsFalse(combo.ClearCommand.CanExecute(null)); editor.OnTextComposition(new TextCompositionEventArgs(""));
    }

    [TestMethod]
    public void SelectMotionRtlPlacementVirtualizationAndTemplateRetirement()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleSelects { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); var combo = page.Main;
        using var prefix = new DrawingTextBlock { Text = "用户前缀" }; SelectAssist.SetPrefix(combo, prefix); combo.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
        var leading = SelectPart<DrawingContentPresenter>(combo, "PART_Prefix"); var arrow = SelectPart<AntDesignInputGlyph>(combo, "PART_Arrow"); Assert.IsTrue(leading.LayoutRect.X > arrow.LayoutRect.X);
        f.Scene.IsReducedMotionPreferred = false; combo.IsDropDownOpen = true; var part = (AntDesignSelectPopupPresenter)combo.DropDownPopup.TemplateRoot!; Assert.AreEqual(.8, part.RenderTransform.M22, .001);
        f.Paint(); f.Paint(); combo.IsDropDownOpen = false; Assert.IsTrue(combo.DropDownPopup.IsClosing); combo.IsDropDownOpen = true; Assert.IsFalse(combo.DropDownPopup.IsClosing); for (var i = 0; i < 16; i++) f.Paint(); Assert.IsTrue(combo.IsDropDownOpen); Assert.AreEqual(1d, part.Opacity);
        combo.IsDropDownOpen = false; f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(combo.DropDownPopup.IsClosing); Assert.IsNull(combo.DropDownPopup.VisualParent);
        page.BigData.IsDropDownOpen = true; f.Paint(); Assert.IsTrue(SelectWalk(page.BigData.DropDownList).OfType<DrawingListBoxItem>().Count() < 40, "5,000 rows must remain virtualized"); page.BigData.IsDropDownOpen = false;
        var old = combo.TemplateRoot!; combo.Template = new DrawingControlTemplate(_ => new DrawingPanel()); f.Paint(); Assert.IsTrue(old.IsDisposed); Assert.IsFalse(prefix.IsDisposed); Assert.IsNull(prefix.VisualParent); Assert.AreEqual(0d, combo.DropDownGap);
        combo.OpenCommand.Execute(null); f.Paint(); Assert.IsTrue(combo.IsDropDownOpen, "Functional popup still works with a third-party selector template");
        var policy = (IDrawingAnchoredPopupPlacement)combo.DropDownPopup; combo.DropDownPlacement = SelectPopupPlacement.TopEnd;
        var placed = policy.PlaceAtAnchor(new Rect(400, 300, 200, 32), new Size(1100, 1400), new Size(120, 100), false); Assert.AreEqual(480d, placed.X); Assert.AreEqual(200d, placed.Y);
    }

    public static void RenderSelectGallery(string folder)
    {
        Directory.CreateDirectory(folder); using var f = new InputRasterFixture(); using var page = new RenderSampleSelects { Margin = new Thickness(24) }; f.Scene.Children.Add(page); page.Model.Replace.Execute(null); f.Paint();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark }) { f.Scene.RequestedThemeVariant = theme; f.Paint(); page.Main.IsDropDownOpen = true; f.Paint(); f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"Select-{theme}.png")); page.Main.IsDropDownOpen = false; }
        page.Search.IsDropDownOpen = true; page.Search.SearchText = "none"; f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Select-empty.png")); page.Search.IsDropDownOpen = false;
        f.Scene.IsReducedMotionPreferred = false; page.Main.IsDropDownOpen = true;
        for (var i = 0; i < 32; i++) { if (i == 16) page.Main.IsDropDownOpen = false; f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"motion-{i:D2}.png")); }
        f.Scene.AnimationsEnabled = false; page.Main.IsDropDownOpen = true; for (var i = 0; i < 5; i++) f.Paint();
        var allocated = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew(); long inputTicks = 0;
        for (var i = 0; i < 40; i++) { var start = Stopwatch.GetTimestamp(); f.Pointer(page.Main, PointerPhase.Moved); inputTicks += Stopwatch.GetTimestamp() - start; page.Model.Options[2].Name = "实时标签 " + i; f.Paint(); }
        watch.Stop(); Console.WriteLine($"Select native GDI actual gallery 1100x1400 @125%, pointer+model notification+layout+paint, motion OFF: {watch.Elapsed.TotalMilliseconds / 40:F2} ms/frame, pointer {inputTicks * 1000d / Stopwatch.Frequency / 40:F3} ms/event, {(GC.GetTotalAllocatedBytes(false) - allocated) / 40} allocated B/frame.");
    }
}
