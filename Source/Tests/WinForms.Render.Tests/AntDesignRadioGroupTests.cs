using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private static DrawingRadioGroupPresenter RadioPresenter(DrawingRadioGroup group) => group.TemplateNameScope!.Get<DrawingRadioGroupPresenter>("PART_ItemsPresenter");
    [TestMethod]
    public void RadioGroupsJoinAutomaticallyAcrossSizesRtlVerticalAndCollectionChanges()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var stack = new DrawingStack { Spacing = 12, Margin = new Thickness(24) }; f.Scene.Content = stack;
        foreach (var size in new[] { DrawingRadioSize.Small, DrawingRadioSize.Medium, DrawingRadioSize.Large })
        {
            var source = new System.Collections.ObjectModel.ObservableCollection<string> { "A", "B", "C" };
            var group = new DrawingRadioGroup { ItemsSource = source, SelectedValue = "B", OptionType = DrawingRadioOptionType.Button, Size = size }; stack.Children.Add(group); f.Paint();
            var p = RadioPresenter(group); var first = p.Containers[0]; var middle = p.Containers[1]; var last = p.Containers[2];
            Assert.AreEqual(size == DrawingRadioSize.Small ? 24d : size == DrawingRadioSize.Large ? 40d : 32d, group.LayoutRect.Height);
            Assert.IsTrue(group.LayoutRect.Width > 60 && group.LayoutRect.Width < 220, $"Natural group width: {group.LayoutRect.Width}");
            Assert.AreEqual(-1d, p.Spacing); Assert.AreEqual(first.LayoutRect.Right - 1, middle.LayoutRect.X, .01);
            Assert.IsTrue(first.CornerRadius.TopLeft > 0); Assert.AreEqual(0d, first.CornerRadius.TopRight); Assert.AreEqual(new CornerRadius(0), middle.CornerRadius);
            Assert.AreEqual(0d, last.CornerRadius.TopLeft); Assert.IsTrue(last.CornerRadius.TopRight > 0);
            Assert.IsTrue(middle.ZIndex > first.ZIndex, "Selected border must paint over its neighbor's shared edge.");
            group.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint(); Assert.IsTrue(first.LayoutRect.X > last.LayoutRect.X);
            Assert.AreEqual(0d, first.CornerRadius.TopLeft); Assert.IsTrue(first.CornerRadius.TopRight > 0);
            group.FlowDirection = DrawingFlowDirection.LeftToRight; group.Orientation = Orientation.Vertical; f.Paint();
            Assert.AreEqual(0d, first.CornerRadius.BottomLeft); Assert.AreEqual(0d, last.CornerRadius.TopRight); Assert.IsTrue(last.CornerRadius.BottomLeft > 0);
            Assert.AreEqual(first.LayoutRect.Bottom - 1, middle.LayoutRect.Y, .01);
            source.RemoveAt(2); source.RemoveAt(1); f.Paint(); first = p.Containers[0];
            Assert.IsTrue(first.CornerRadius.TopLeft > 0 && first.CornerRadius.BottomRight > 0);
            group.Orientation = Orientation.Horizontal; group.IsBlock = true; f.Paint(); Assert.IsTrue(group.LayoutRect.Width > 900);
        }
    }

    [TestMethod]
    public void RadioGroupPointerKeyboardMvvmDynamicDataAndDisabledStylesStaySynchronized()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var page = new RenderSampleAntRanges(0) { Margin = new Thickness(24) }; f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
        var groups = SelectWalk(page).OfType<DrawingRadioGroup>().ToArray(); var normal = groups[0]; var outline = groups[1]; var solid = groups[2];
        f.Click(RadioPresenter(normal).Containers[2]); f.Paint(); Assert.AreEqual(2, page.Model.Selection); Assert.AreEqual(2, solid.SelectedIndex);
        f.Click(RadioPresenter(normal).Containers[2]); Assert.AreEqual(2, page.Model.Selection);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Left)); f.Paint(); Assert.AreEqual(1, page.Model.Selection); Assert.AreEqual(1, outline.SelectedIndex);
        var focus = SelectWalk(RadioPresenter(outline).Containers[1]).OfType<DrawingFocusAdorner>().Single();
        outline.Focus(); f.Scene.OnKeyDown(new KeyEventArgs(Key.Space)); f.Paint(); Assert.AreEqual(1d, focus.Opacity, "Keyboard focus must identify the selected choice.");
        page.Model.ToggleCity.Execute(null); f.Paint(); Assert.IsFalse(RadioPresenter(normal).Containers[2].IsInputEnabled);
        f.Click(RadioPresenter(normal).Containers[2]); Assert.AreEqual(1, page.Model.Selection);
        normal.Focus(); f.Scene.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual(0, page.Model.Selection);
        page.Model.ChangeCities.Execute(null); f.Paint(); Assert.AreEqual(4, RadioPresenter(outline).Containers.Count);
        var selected = RadioPresenter(solid).Containers[0]; Assert.AreEqual(Token(selected, "primary"), selected.Background);
        selected.IsEnabled = false; f.Paint(); Assert.AreEqual(Token(selected, "text-disabled"), selected.Foreground); Assert.AreEqual(Token(selected, "fill"), selected.Background);
        selected.IsEnabled = true; selected.Background = Brushes.Gold; normal.SelectedIndex = 1; normal.SelectedIndex = 0; f.Paint(); Assert.AreSame(Brushes.Gold, selected.Background);
    }

    [TestMethod]
    public void RadioGroupTransitionsRespectGlobalMotionAndTemplateRetirement()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false; f.Scene.AnimationsEnabled = true;
        var group = new DrawingRadioGroup { ItemsSource = new[] { "A", "B", "C" }, SelectedValue = "A", OptionType = DrawingRadioOptionType.Button,
            ButtonStyle = DrawingRadioButtonStyle.Solid, Margin = new Thickness(24) }; f.Scene.Content = group; f.Paint();
        var p = RadioPresenter(group); var target = p.Containers[1];
        var chrome = target.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Chrome"); var old = chrome.Background;
        group.SelectedValue = "B"; f.Paint(); f.Scene.Animations.Tick(TimeSpan.FromMilliseconds(60)); f.Paint();
        Assert.AreNotEqual(old, chrome.Background, "The styles layer must interpolate the new selected fill.");
        Assert.AreNotEqual(target.Background, chrome.Background, "An intermediate frame must precede the final fill.");
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.AreEqual(target.Background, chrome.Background); Assert.AreEqual("B", group.SelectedValue);
        group.Template = null; f.Paint(); Assert.IsTrue(p.IsDisposed); Assert.IsTrue(chrome.IsDisposed);
        group.SelectedValue = "C"; Assert.AreEqual(2, group.SelectedIndex);
    }

    public static void RenderRadioGroupGallery(string directory)
    {
        Directory.CreateDirectory(directory); using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme;
            var page = new RenderSampleAntRanges(0) { Margin = new Thickness(24) }; f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
            f.Bitmap.Save(Path.Combine(directory, $"radio-group-{theme}.png"));
        }
        var gallery = new RenderSampleGalleryPage(5, _ => { }); f.Scene.Content = new DrawingScrollViewer { Content = gallery };
        var watch = Stopwatch.StartNew(); f.Paint(); watch.Stop(); var first = watch.Elapsed.TotalMilliseconds;
        var radio = SelectWalk(gallery).OfType<DrawingRadioGroup>().First();
        var response = Stopwatch.StartNew();
        for (var i = 0; i < 40; i++) { radio.SelectedValue = i % 3; f.Scene.UpdateLayout(); }
        response.Stop();
        var allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        for (var i = 0; i < 40; i++) { radio.SelectedValue = i % 3; f.Paint(); }
        watch.Stop();
        Console.WriteLine($"Radio Gallery default GDI 1100x1400 @125%: first layout+paint={first:F2} ms; value+layout={response.Elapsed.TotalMilliseconds / 40:F2} ms/change; change+full redraw={watch.Elapsed.TotalMilliseconds / 40:F2} ms/frame; allocated={(GC.GetAllocatedBytesForCurrentThread() - allocated) / 40} B/frame.");
    }
}
