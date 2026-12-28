using Brushes = MicroSugar.Mxui.Media.Brushes;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.WinForms.Render.Tests;
public partial class AntDesignInputTests
{
    [TestMethod]
    public void GalleryOverviewPointerNavigationCoalescesRealizationAndReleasesOldPages()
    {
        var app = new GallerySampleApp();
        using var f = new InputRasterFixture(); f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(vm);
        f.Scene.Content = shell; f.Paint();
        var menu = SelectWalk(shell).OfType<DrawingMenu>().Single(m => m.Mode == DrawingMenuMode.Inline);
        var overview = menu.Items.OfType<DrawingMenuItem>().Single(m => Equals(m.Key, "overview"));
        var nodeCount = SelectWalk(shell).Count();
        var retired = new List<WeakReference>();
        var times = new List<double>(); var allocations = new List<long>();
        for (var i = 0; i < 5; i++)
        {
            vm.SelectedKey = "button"; f.Paint();
            var batches = 0;
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
            using (RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Styles.Batch.Flush") batches++; }))
            { f.Click(overview); f.Paint(); }
            watch.Stop(); times.Add(watch.Elapsed.TotalMilliseconds); allocations.Add(GC.GetAllocatedBytesForCurrentThread() - allocated);
            Assert.AreEqual("overview", vm.SelectedKey);
            Assert.AreEqual(nodeCount, SelectWalk(shell).Count());
            Assert.IsTrue(batches <= 12, $"One page transition flushed {batches} style batches.");
            retired.Add(CheckOverviewPage(shell));
        }
        vm.SelectedKey = "button"; f.Paint();
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsTrue(retired.All(reference => !reference.IsAlive), "Removed overview pages must be collectible without explicit disposal.");
        Console.WriteLine($"Gallery overview 1100x1400 DIP @125%: first {times[0]:F2}ms, warm median {times.Skip(1).OrderBy(value => value).ElementAt(2):F2}ms, warm allocated {allocations.Skip(1).Average() / 1048576d:F2}MiB");
    }

    // Keep an assertion's page local out of the GC check's JIT lifetime.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference CheckOverviewPage(GalleryShell shell)
    {
        var page = SelectWalk(shell).OfType<OverviewPage>().Single();
        Assert.IsTrue(page.LayoutRect.Height > 0);
        Assert.IsTrue(SelectWalk(page).OfType<DrawingTextBlock>().Any(text => text.Text == "Button 按钮"));
        return new WeakReference(page);
    }

    [TestMethod]
    public void MenuSchemesCollapseGroupedRootsAndKeepNavigationAndBorrowedNodes()
    {
        using var f = new InputRasterFixture();
        var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, Width = 256, IsNavigationEnabled = true, SelectedKey = "one" };
        var group = new DrawingMenuItem { Header = "Group", IsGroupHeader = true };
        var one = new DrawingMenuItem { Header = "One", Key = "one", Icon = "+" };
        var branch = new DrawingMenuItem { Header = "Branch", Icon = "B", IsExpanded = true };
        var leaf = new DrawingMenuItem { Header = "Leaf", Key = "leaf" };
        branch.Items.Add(leaf); group.Items.Add(one); group.Items.Add(branch); menu.Items.Add(group);
        f.Scene.Content = menu; f.Paint();
        Assert.AreEqual(Token(one, "primary"), one.Background); Assert.AreEqual(Brushes.White, one.Foreground);
        Assert.AreNotEqual(group.Foreground, branch.Foreground);
        Assert.AreEqual(group.Foreground, group.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")!.Foreground);
        var fullContent = one.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")!;
        var initialIndent = fullContent.LayoutRect.X;
        MenuAssist.SetGroupIndent(menu, 40); f.Paint();
        Assert.AreEqual(initialIndent + 24, fullContent.LayoutRect.X, .001);
        MenuAssist.SetGroupIndent(menu, 0); f.Paint();
        Assert.AreEqual(initialIndent - 16, fullContent.LayoutRect.X, .001);
        MenuAssist.SetGroupIndent(menu, 16); f.Paint();
        MenuAssist.SetColorScheme(menu, MenuColorScheme.Light); f.Paint();
        Assert.AreEqual(new SolidColorBrush(MicroSugar.Mxui.Media.Color.FromRgb(230, 244, 255)), one.Background);
        Assert.AreEqual(new SolidColorBrush(MicroSugar.Mxui.Media.Color.FromRgb(9, 88, 217)), one.Foreground);
        f.Scene.RequestedThemeVariant = ThemeVariant.Light; MenuAssist.SetColorScheme(menu, MenuColorScheme.Dark); f.Paint();
        Assert.AreEqual(Token(one, "primary"), one.Background); Assert.AreEqual(Brushes.White, one.Foreground);
        menu.IsInlineCollapsed = true; menu.Width = 80; f.Paint();
        Assert.IsNull(group.VisualParent); Assert.IsNotNull(one.VisualParent); Assert.IsNull(leaf.VisualParent);
        var content = one.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")!;
        Assert.AreEqual(0d, content.LayoutRect.Width);
        Assert.IsNotNull(DrawingToolTip.GetTip(one));
        branch.IsSubMenuOpen = true; f.Paint(); Assert.IsNotNull(leaf.VisualParent);
        leaf.OnClick(); f.Paint(); Assert.AreEqual("leaf", menu.SelectedKey);
        menu.IsInlineCollapsed = false; menu.Width = 256; f.Paint();
        Assert.IsNotNull(group.VisualParent); Assert.IsTrue(content.LayoutRect.Width > 0);
        Assert.AreEqual("leaf", menu.SelectedKey); Assert.IsFalse(one.IsDisposed);
        // Explicit item properties retain precedence over theme rules.
        one.Foreground = Brushes.Green; f.Paint(); Assert.AreEqual(Brushes.Green, one.Foreground);
        f.Scene.Content = null; Assert.IsFalse(menu.IsDisposed); f.Scene.Content = menu; f.Paint();
        Assert.AreEqual("leaf", menu.SelectedKey);
    }

    [TestMethod]
    public void GallerySearchUsesOrdinaryBindingsAndPublishesOneMenuPresentation()
    {
        var app = new GallerySampleApp();
        using var f = new InputRasterFixture(); f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell; f.Paint();
        var menu = SelectWalk(shell).OfType<DrawingMenu>().Single(m => m.Mode == DrawingMenuMode.Inline);
        var group = menu.Items.OfType<DrawingMenuItem>().First(item => item.IsGroupHeader);
        var child = group.Items.OfType<DrawingMenuItem>().First();
        Assert.AreNotEqual(group.Foreground, child.Foreground);
        Assert.AreEqual(group.Foreground, group.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")!.Foreground);
        var groupText = group.TemplateNameScope.Find<DrawingContentPresenter>("PART_ContentPresenter")!;
        var childText = child.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")!;
        Assert.IsTrue(childText.LayoutRect.X > groupText.LayoutRect.X);
        var themeSwitch = SelectWalk(shell).OfType<DrawingSwitch>().Single();
        vm.IsDarkTheme = true; f.Paint(); Assert.AreEqual(true, themeSwitch.IsChecked);
        Assert.AreEqual(Token(themeSwitch, "surface-elevated"), themeSwitch.TemplateNameScope!.Find<AntDesignSwitchPresenter>("PART_Switch")!.ThumbBrush);
        Assert.IsInstanceOfType<DrawingPathShape>(themeSwitch.CheckedContent);
        Assert.IsInstanceOfType<DrawingPathShape>(themeSwitch.UncheckedContent);
        f.Click(themeSwitch); f.Paint(); Assert.IsFalse(vm.IsDarkTheme); Assert.AreEqual(false, themeSwitch.IsChecked);
        var original = menu.Items.OfType<DrawingMenuItem>().ToArray();
        var input = SelectWalk(shell).OfType<DrawingTextBox>().Single(); input.Focus();
        var changes = 0;
        RenderPerformanceDiagnostics.Sink = Count;
        try { f.Scene.OnTextInput(new TextInputEventArgs("button")); f.Paint(); }
        finally { RenderPerformanceDiagnostics.Sink = null; }
        Assert.AreEqual("button", vm.SearchText); Assert.IsTrue(input.IsFocused);
        Assert.IsTrue(changes <= 3, $"Menu presentation refreshed {changes} times for one search.");
        CollectionAssert.AreEqual(original, menu.Items.OfType<DrawingMenuItem>().ToArray());
        Assert.IsTrue(original.All(item => !item.IsDisposed));
        var entries = original.Where(item => item.IsGroupHeader).SelectMany(item => item.Items.OfType<DrawingMenuItem>()).ToArray();
        var expected = GalleryCatalog.FilterGroups("button").SelectMany(item => item.Items).Select(item => item.Key).ToArray();
        CollectionAssert.AreEquivalent(expected, entries.Where(item => item.IsVisible).Select(item => (string)item.Key!).ToArray());
        Assert.AreEqual("overview", vm.SelectedKey);
        vm.SearchText = ""; f.Paint();
        Assert.IsTrue(entries.All(item => item.IsVisible && !item.IsDisposed));
        vm.IsNavigationCollapsed = true; f.Paint(); Assert.IsTrue(menu.IsInlineCollapsed); Assert.AreEqual(80d, menu.Width);
        vm.IsNavigationCollapsed = false; f.Paint(); Assert.AreEqual(240d, menu.Width);
        void Count(string stage, string subject, TimeSpan _) { if (stage == "Styles.Batch.Callback" && subject == "DrawingMenuPresentationContext") changes++; }
    }

    [TestMethod]
    public void RoundedBorderClipsChildFillToItsInnerContour()
    {
        using var f = new InputRasterFixture();
        var border = new DrawingBorder { Width = 120, Height = 80, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(16), BorderThickness = 3, BorderBrush = Brushes.White, Background = Brushes.Black,
            Child = new DrawingRectangle { Fill = Brushes.Red } };
        f.Scene.Content = border; f.Paint();
        var whiteAtTop = 0; var whiteAtBottom = 0;
        for (var y=2;y<20;y++) for (var x=2;x<20;x++)
        {
            var top=f.Bitmap.GetPixel(x,y); var bottom=f.Bitmap.GetPixel(x,99-y);
            if(top.R>150 && top.G>150 && top.B>150) whiteAtTop++;
            if(bottom.R>150 && bottom.G>150 && bottom.B>150) whiteAtBottom++;
        }
        Assert.IsTrue(whiteAtTop > 20); Assert.IsTrue(Math.Abs(whiteAtTop-whiteAtBottom)<15,$"Top={whiteAtTop}, bottom={whiteAtBottom}");
        border.ClipToBounds=false; f.Paint();
        var unprotectedWhite = 0;
        for (var y=2;y<20;y++) for (var x=2;x<20;x++)
        { var pixel=f.Bitmap.GetPixel(x,y); if(pixel.R>150 && pixel.G>150 && pixel.B>150) unprotectedWhite++; }
        Assert.IsTrue(unprotectedWhite < whiteAtTop-5, $"Clipped={whiteAtTop}, unclipped={unprotectedWhite}");
    }
}
