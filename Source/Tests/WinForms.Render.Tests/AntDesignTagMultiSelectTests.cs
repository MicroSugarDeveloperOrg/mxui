using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void MultiSelectOptionLabelsPaintInBothThemesAndFollowRowState()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme;
            var page = new RenderSampleMultiSelects(); f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
            f.Click(page.Main.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton")); f.Paint();
            Check(0, "北京"); Check(1, "上海"); Check(2, "杭州"); Check(3, "深圳");
            var disabledInk = MultiRow(page.Main, 2).Foreground;
            page.Model.ToggleEnabled.Execute(null); f.Paint(); Check(2, "杭州");
            Assert.AreNotEqual(disabledInk, MultiRow(page.Main, 2).Foreground);
            page.Model.Rename.Execute(null); f.Paint(); Check(0, "北京（已更新）");
            page.Main.SearchText = "深圳"; f.Paint(); Check(0, "深圳");
            page.Main.SearchText = ""; f.Paint(); page.Main.DropDownList.ScrollIntoView(5); f.Paint(); Check(5, "成都");
            page.Main.IsDropDownOpen = false;
            var large = SelectWalk(page).OfType<DrawingMultiSelect>().Single(input => input.Candidates.Count == 5000);
            large.IsDropDownOpen = true; f.Paint(); large.DropDownList.ScrollIntoView(4999); f.Paint(); Check(4999, "Item 5000", large);
            Assert.IsTrue(SelectWalk(large.DropDownList).OfType<DrawingListBoxItem>().Count() < 40);
            large.SearchText = "Item 4999"; f.Paint(); Check(0, "Item 4999", large); large.IsDropDownOpen = false;

            void Check(int index, string expected, DrawingMultiSelect? input = null)
            {
                var row = MultiRow(input ?? page.Main, index); var label = SelectWalk(row).OfType<DrawingTextBlock>().Single();
                Assert.AreEqual(expected, label.Text); Assert.AreSame(row.Foreground, label.Foreground);
                Assert.IsTrue(label.Foreground is MicroSugar.Mxui.Media.SolidColorBrush brush && brush.Color.A > 0);
                var bounds = BoundsInScene(label); Assert.IsTrue(bounds.Width > 0 && bounds.Height > 0);
                using var painted = (System.Drawing.Bitmap)f.Bitmap.Clone();
                label.Opacity = 0; f.Paint(); var changed = 0;
                for (var y = Math.Max(0, (int)(bounds.Y * 1.25)); y < Math.Min(f.Bitmap.Height, (int)(bounds.Bottom * 1.25)); y++)
                for (var x = Math.Max(0, (int)(bounds.X * 1.25)); x < Math.Min(f.Bitmap.Width, (int)((bounds.X + Math.Min(bounds.Width, 160)) * 1.25)); x++)
                    if (painted.GetPixel(x, y) != f.Bitmap.GetPixel(x, y)) changed++;
                label.Opacity = 1; f.Paint();
                Assert.IsTrue(changed > 10, $"{theme}/{expected}: option label must emit visible pixels.");
            }
        }
    }
    [TestMethod]
    public void MultiSelectGalleryResponsiveLayoutSettlesAndPopupLeavesInputResponsive()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var page = new RenderSampleMultiSelects();
        f.Scene.Content = new DrawingScrollViewer { Content = page };
        for (var i = 0; i < 4; i++) f.Paint();
        var inputs = SelectWalk(page).OfType<DrawingMultiSelect>().ToArray();
        var responsive = inputs.Single(input => input.IsResponsiveTagCount);
        var changes = 0;
        TokensOf(responsive).PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingMultiSelectPresenter.OverflowText)) changes++; };
        for (var i = 0; i < 4; i++) f.Paint();
        Assert.AreEqual(0, changes, "A retained layout must not republish speculative overflow labels.");
        Assert.IsTrue(inputs.All(input => input.IsMeasureValid), "Explicit input widths must agree between measure and arrange.");
        f.Click(page.Main.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton")); f.Paint();
        Assert.IsTrue(page.Main.IsDropDownOpen);
        f.Click(MultiRow(page.Main, 0)); f.Paint();
        Assert.IsTrue(page.Main.IsDropDownOpen); Assert.IsFalse(page.Main.SelectedValues.Contains("beijing"));
        page.Main.IsDropDownOpen = false;
        var large = inputs.Single(input => input.Candidates.Count == 5000);
        large.IsDropDownOpen = true; f.Paint();
        Assert.IsTrue(SelectWalk(large.DropDownList).OfType<DrawingListBoxItem>().Count() < 40);
        large.SearchText = "Item 4999"; f.Paint(); Assert.AreEqual(1, large.Candidates.Count);
        large.IsDropDownOpen = false; f.Scene.Content = new DrawingButton { Content = "下一页" }; f.Paint();
        Assert.IsFalse(page.IsDisposed);
    }
    private static DrawingMultiSelectPresenter TokensOf(DrawingMultiSelect select) => select.TemplateNameScope!.Get<DrawingMultiSelectPresenter>("PART_SelectionPresenter");
    private static DrawingListBoxItem MultiRow(DrawingMultiSelect select, int index) => SelectWalk(select.DropDownList).OfType<DrawingListBoxItem>().Single(item => item.ItemIndex == index);
    [TestMethod]
    public void TagsCloseCheckAndMultiSelectPointerKeepPopupAndSelectionSynchronized()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var tag = new DrawingTag { Content = "Tag", IsClosable = true, Margin = new Thickness(24) }; f.Scene.Content = tag; f.Paint();
        f.Click(tag.TemplateNameScope!.Get<DrawingButton>("PART_CloseButton")); f.Paint(); Assert.IsTrue(tag.IsClosed); Assert.IsFalse(tag.IsVisible);
        tag.IsClosed = false; tag.IsCheckable = true; f.Paint(); f.Click(tag); f.Paint(); Assert.IsTrue(tag.IsChecked);
        Assert.IsTrue(tag.LayoutRect.Width < 120, "A standalone tag sizes to its label.");
        var select = new DrawingMultiSelect { Width = 420, ItemsSource = new[] { "A", "B", "C" }, Margin = new Thickness(24) }; f.Scene.Content = select; f.Paint();
        f.Click(select.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton")); f.Paint(); Assert.IsTrue(select.IsDropDownOpen);
        f.Click(MultiRow(select, 0)); f.Paint(); Assert.AreEqual("A", select.SelectedValues[0]); Assert.IsTrue(select.IsDropDownOpen);
        f.Click(MultiRow(select, 1)); f.Paint(); Assert.AreEqual(2, select.SelectionCount);
        var first = TokensOf(select).Tags[0]; f.Click(first.TemplateNameScope!.Get<DrawingButton>("PART_CloseButton")); f.Paint();
        Assert.AreEqual(1, select.SelectionCount); Assert.AreEqual("B", select.SelectedValues[0]); Assert.IsTrue(select.IsDropDownOpen);
        f.Click(select.TemplateNameScope.Get<DrawingButton>("PART_ClearButton")); f.Paint(); Assert.AreEqual(0, select.SelectionCount); Assert.IsTrue(select.IsDropDownOpen);
        select.IsDropDownOpen = false; select.IsSearchEnabled = false; select.IsDropDownOpen = true; f.Paint();
        select.DropDownList.Focus(); select.DropDownList.SelectedIndex = 0; f.Scene.OnKeyDown(new KeyEventArgs(Key.Return)); f.Paint();
        Assert.AreEqual(1, select.SelectionCount, "Popup keyboard activation must commit once.");
    }
    [TestMethod]
    public void TagsKeyboardImeResponsiveOverflowAndLargeListsUseNormalInput()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var select = new DrawingMultiSelect { Width = 320, Mode = DrawingMultiSelectMode.Tags, ItemsSource = new[] { "Alpha", "Beta" }, TokenSeparators = new[] { ",", ";" }, Margin = new Thickness(24) }; f.Scene.Content = select; f.Paint();
        var editor = (DrawingTextBox)select.EditorPart!; editor.Focus(); f.Scene.OnTextInput(new TextInputEventArgs("Alpha,新标签;草稿")); f.Paint();
        Assert.AreEqual(2, select.SelectionCount); Assert.AreEqual("草稿", select.SearchText);
        editor.OnTextComposition(new TextCompositionEventArgs("中")); f.Scene.OnKeyDown(new KeyEventArgs(Key.Return) { IsComposing = true }); Assert.AreEqual(2, select.SelectionCount);
        editor.OnTextComposition(new TextCompositionEventArgs("")); f.Scene.OnKeyDown(new KeyEventArgs(Key.Return)); f.Paint(); Assert.AreEqual(3, select.SelectionCount);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Back)); f.Paint(); Assert.AreEqual(2, select.SelectionCount);
        select.SelectedValues = new object?[] { "One long label", "Second long label", "Third", "Fourth" }; select.IsResponsiveTagCount = true; select.Width = 180; f.Paint();
        var presenter = TokensOf(select); Assert.IsTrue(presenter.HiddenCount > 0); var hidden = presenter.HiddenCount;
        select.Width = 700; f.Paint(); Assert.IsTrue(presenter.HiddenCount < hidden); Assert.AreEqual(4, select.SelectionCount);
        select.ItemsSource = Enumerable.Range(0, 5000).Select(i => "Item " + i).ToArray(); select.SearchText = ""; select.IsDropDownOpen = true; f.Paint();
        Assert.IsTrue(SelectWalk(select.DropDownList).OfType<DrawingListBoxItem>().Count() < 40);
        select.SearchText = "Item 4999"; f.Paint(); Assert.AreEqual(1, select.Candidates.Count);
        var old = presenter; select.Template = null; f.Paint(); Assert.IsTrue(old.IsDisposed); Assert.IsFalse(select.IsDropDownOpen);
    }
    [TestMethod]
    public void MultiSelectSizesVariantsRtlAndDisabledTagsFollowTheme()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        {
            var select = new DrawingMultiSelect { Width = 500, ItemsSource = new[] { "A", "B" }, SelectedValues = new object?[] { "A" }, Margin = new Thickness(24) }; MultiSelectAssist.SetSize(select, size); f.Scene.Content = select; f.Paint();
            Assert.AreEqual(size == InputSize.Small ? 24d : size == InputSize.Large ? 40d : 32d, select.LayoutRect.Height);
            select.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint(); Assert.IsTrue(select.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton").LayoutRect.X < 30);
            select.IsEnabled = false; f.Paint(); Assert.IsFalse(TokensOf(select).Tags[0].CanClose); Assert.IsFalse(select.Clear());
        }
    }
    public static void RenderTagMultiSelectGallery(string directory)
    {
        Directory.CreateDirectory(directory); using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme; f.Scene.Content = new DrawingScrollViewer { Content = new RenderSampleTags { Margin = new Thickness(24) } }; f.Paint(); f.Bitmap.Save(Path.Combine(directory, $"tags-{theme}.png"));
            f.Scene.Content = new DrawingScrollViewer { Content = new RenderSampleMultiSelects { Margin = new Thickness(24) } }; f.Paint(); f.Bitmap.Save(Path.Combine(directory, $"multi-{theme}.png"));
        }
        var page = new RenderSampleMultiSelects { Margin = new Thickness(24) }; f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
        var watch = Stopwatch.StartNew(); page.Main.IsDropDownOpen = true; f.Paint(); watch.Stop(); var open = watch.Elapsed.TotalMilliseconds;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        for (var i = 0; i < 20; i++) { page.Model.Values = i % 2 == 0 ? new object?[] { "beijing" } : new object?[] { "beijing", "shanghai" }; f.Paint(); }
        watch.Stop(); Console.WriteLine($"MultiSelect GDI 1100x1400 @125% full sample: first popup+paint={open:F2} ms; selection+full paint={watch.Elapsed.TotalMilliseconds / 20:F2} ms/frame; allocated={(GC.GetAllocatedBytesForCurrentThread() - allocated) / 20} B/frame");
    }
    public static void ProfileMultiSelectInput()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var watch = Stopwatch.StartNew(); var page = new RenderSampleMultiSelects(); var construct = watch.Elapsed.TotalMilliseconds;
        watch.Restart(); f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint(); var enter = watch.Elapsed.TotalMilliseconds;
        for (var i = 0; i < 4; i++) f.Paint();
        watch.Restart(); f.Click(page.Main.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton")); var open = watch.Elapsed.TotalMilliseconds;
        watch.Restart(); f.Paint(); var firstPaint = watch.Elapsed.TotalMilliseconds;
        page.Main.IsDropDownOpen = false;
        for (var i = 0; i < 4; i++) { f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100)); f.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); f.Paint(); }
        watch.Restart(); for (var i = 0; i < 30; i++) f.Pointer(page.Main, PointerPhase.Moved); var hover = watch.Elapsed.TotalMilliseconds / 30;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart(); for (var i = 0; i < 20; i++) f.Paint();
        Console.WriteLine($"MultiSelect actual sample 1100x1400 DIP @125%: construct={construct:F2} ms, mount+first full paint={enter:F2} ms, pointer open={open:F2} ms, popup first full paint={firstPaint:F2} ms, hover={hover:F2} ms/event, retained full paint={watch.Elapsed.TotalMilliseconds / 20:F2} ms/frame, {(GC.GetAllocatedBytesForCurrentThread() - allocated) / 20} B/frame");
        Assert.IsTrue(SelectWalk(page).OfType<DrawingMultiSelect>().All(input => input.IsMeasureValid));
    }
}
