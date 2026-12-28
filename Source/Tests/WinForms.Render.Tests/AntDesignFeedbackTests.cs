using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void BreadcrumbIndependentDropdownUsesPointerKeyboardAndObservableCandidates(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.AnimationsEnabled = false;
        var page = new FeedbackPage("breadcrumb"); f.Scene.Content = page; f.Paint();
        var breadcrumb = SelectWalk(page).OfType<DrawingBreadcrumb>().Last();
        var item = (DrawingBreadcrumbItem)breadcrumb.ItemContainers[^1].TemplateRoot!;
        Assert.IsTrue(item.IsCurrent); var arrow = item.TemplateNameScope!.Get<DrawingButton>("PART_SecondaryButton");
        f.Click(arrow); f.Paint(); var menu = (DrawingMenuFlyout)item.DropDownFlyout!;
        Assert.IsTrue(menu.IsOpen); Assert.AreEqual(2, menu.Items.Count);
        SaveFeedbackArtifact(f, "breadcrumb-dropdown-" + (skia ? "skia" : "gdi"));
        f.Click((DrawingMenuItem)menu.Items[1]); f.Paint(); Assert.IsFalse(menu.IsOpen);
        Assert.AreEqual("项目成员", item.Content!.ToString()); Assert.AreEqual(-1, breadcrumb.CurrentIndex);
        f.Click(SelectWalk(page).OfType<DrawingButton>().Single(button => Equals(button.Content, "追加下拉候选"))); f.Paint();
        Assert.AreEqual(3, ((System.Collections.ICollection)item.MenuItemsSource!).Count);
        item.Focus(); f.Scene.OnKeyDown(new(MicroSugar.Mxui.Input.Key.F4)); f.Paint(); Assert.IsTrue(menu.IsOpen);
        f.Scene.OnKeyDown(new(MicroSugar.Mxui.Input.Key.Escape)); f.Paint(); Assert.IsFalse(menu.IsOpen);
        f.Click(SelectWalk(page).OfType<DrawingButton>().Single(button => Equals(button.Content, "替换下拉集合"))); f.Paint();
        f.Click(arrow); f.Paint(); Assert.AreEqual(1, menu.Items.Count);
        f.Scene.Content = new DrawingTextBlock { Text = "已移出" }; f.Paint(); Assert.IsFalse(menu.IsOpen);
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void AlertMotionReversesAndReleasesTemplateVisibilityContribution(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.IsReducedMotionPreferred = false;
        var alert = new DrawingAlert { Header = "状态", IsClosable = true }; f.Scene.Content = alert; f.Paint();
        var border = alert.TemplateNameScope!.Get<AntDesignAlertBorder>("PART_AlertBorder");
        Assert.IsTrue(alert.Close()); f.Paint(); var closingProgress = border.VisibleProgress;
        Assert.IsTrue(closingProgress is > 0 and < 1);
        alert.IsClosed = false; f.Paint(); Assert.IsTrue(border.VisibleProgress > closingProgress);
        alert.IsClosed = true; f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(alert.IsVisible);
        alert.Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "第三方模板" }); f.Paint();
        Assert.IsTrue(border.IsDisposed); Assert.IsFalse(border.IsAnimating); Assert.IsTrue(alert.IsVisible);
        Assert.IsTrue(alert.IsClosed, "Removing a theme must not rewrite business state.");
        alert.IsClosed = false; f.Paint(); Assert.IsTrue(alert.IsInputEnabled);
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void EmptyAndAlertRenderSlotsAndCloseThroughOrdinaryInput(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.IsReducedMotionPreferred = false;
        var page = new FeedbackPage(true); f.Scene.Content = page; f.Paint();
        SaveFeedbackArtifact(f, skia ? "alert-skia" : "alert-gdi");
        var alert = SelectWalk(page).OfType<DrawingAlert>().Single(item => item.IsClosable);
        var border = alert.TemplateNameScope!.Get<AntDesignAlertBorder>("PART_AlertBorder");
        var close = alert.TemplateNameScope.Get<DrawingButton>("PART_CloseButton");
        var height = alert.DesiredSize.Height; Assert.IsTrue(height > 0);
        f.Click(close); f.Paint(); Assert.IsTrue(alert.IsClosed); Assert.IsTrue(border.IsAnimating);
        Assert.IsTrue(border.VisibleProgress is > 0 and < 1); Assert.IsTrue(alert.DesiredSize.Height < height);
        for (var i = 0; i < 16; i++) f.Paint();
        Assert.AreEqual(0d, border.VisibleProgress); Assert.AreEqual(0d, alert.DesiredSize.Height); Assert.IsFalse(border.IsAnimating);
        f.Click(SelectWalk(page).OfType<DrawingButton>().Single(button => Equals(button.Content, "重新显示提示"))); f.Paint();
        Assert.IsFalse(alert.IsClosed); Assert.IsTrue(border.VisibleProgress > 0);
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.AreEqual(1d, border.VisibleProgress); Assert.IsFalse(border.IsAnimating);
        f.Click(close); f.Paint(); Assert.AreEqual(0d, border.VisibleProgress); Assert.IsFalse(border.IsAnimating);
        f.Scene.Content = new FeedbackPage(false); f.Paint();
        SaveFeedbackArtifact(f, skia ? "empty-skia" : "empty-gdi");
        var emptyStates = SelectWalk(f.Scene.Content).OfType<DrawingEmpty>().ToArray(); Assert.AreEqual(3, emptyStates.Length);
        Assert.IsTrue(emptyStates.All(empty => empty.TemplateRoot is not null));
        Assert.IsTrue(SelectWalk(f.Scene.Content).OfType<DrawingTextBlock>().Any(text => text.Text == "未找到匹配结果"));
        foreach (var text in SelectWalk(f.Scene.Content).OfType<DrawingTextBlock>().Where(text => text.Text is "暂无数据" or "未找到匹配结果" or "尝试其他搜索条件"))
        {
            Assert.IsNotNull(text.Foreground, text.Text);
            Assert.IsTrue(text.LayoutRect.Width > 0 && text.LayoutRect.Height > 0, text.Text);
        }
    }

    [TestMethod]
    public void BreadcrumbAndResultUseTheDefaultThemeAndOrdinaryPointerActions()
    {
        using var f = new InputRasterFixture(); var page = new FeedbackPage("breadcrumb"); f.Scene.Content = page; f.Paint();
        var breadcrumb = SelectWalk(page).OfType<DrawingBreadcrumb>().First();
        var items = breadcrumb.ItemContainers.Select(container => (DrawingBreadcrumbItem)container.TemplateRoot!).ToArray(); Assert.AreEqual(4, items.Length);
        Assert.IsTrue(items[^1].IsCurrent); Assert.IsFalse(items[^1].HasSeparator);
        Assert.IsTrue(items.All(item => item.Foreground is not null));
        foreach (var item in items)
            Assert.AreEqual(item.Foreground, SelectWalk(item).OfType<DrawingTextBlock>().Single(text => text.Text == item.Content?.ToString()).Foreground);
        SaveFeedbackArtifact(f, "breadcrumb-gdi");
        f.Click(items[0]); f.Paint(); Assert.AreEqual(0, breadcrumb.CurrentIndex);
        foreach (var item in items)
            Assert.AreEqual(item.Foreground, SelectWalk(item).OfType<DrawingTextBlock>().Single(text => text.Text == item.Content?.ToString()).Foreground);
        Assert.IsTrue(SelectWalk(page).OfType<DrawingTextBlock>().Any(text => text.Text == "已导航：首页"));
        f.Click(SelectWalk(page).OfType<DrawingButton>().Single(button => Equals(button.Content, "增加层级"))); f.Paint();
        Assert.AreEqual(-1, breadcrumb.CurrentIndex); Assert.AreEqual(5, breadcrumb.ItemContainers.Count);
        f.Click(SelectWalk(page).OfType<DrawingButton>().Single(button => Equals(button.Content, "切换分隔符"))); f.Paint(); Assert.AreEqual(">", breadcrumb.Separator);
        f.Scene.Content = new FeedbackPage("result"); f.Paint();
        SaveFeedbackArtifact(f, "result-gdi");
        var results = SelectWalk(f.Scene.Content).OfType<DrawingResult>().ToArray(); Assert.AreEqual(7, results.Length);
        Assert.IsTrue(results.All(result => result.TemplateRoot is not null));
        Assert.IsTrue(SelectWalk(f.Scene.Content).OfType<DrawingTextBlock>().Any(text => text.Text == "404"));
    }

    [TestMethod]
    public void GalleryComponentPagesOpenThroughSearchAndMenuWithoutPlaceholders()
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture();
        f.Scene.Resources.MergedDictionaries.Add(app.Resources); using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var model = new MicroSugar.Mxui.GallerySample.ViewModels.GalleryWindowViewModel();
        var shell = new GalleryShell(); shell.Attach(model); f.Scene.Content = shell; f.Paint();
        foreach (var key in new[] { "menu", "pagination", "date-picker", "multi-select", "dropdown", "header-content", "empty", "alert", "result", "breadcrumb" })
        {
            model.SearchText = GalleryCatalog.Find(key)!.Chinese; f.Paint();
            var item = SelectWalk(shell).OfType<DrawingMenuItem>().Single(node => Equals(node.Key, key));
            f.Click(item); f.Paint(); Assert.AreEqual(key, model.SelectedKey);
            Assert.AreEqual(1, shell.PageHost.Children.Count); Assert.IsFalse(shell.PageHost.Children[0] is PlaceholderPage, key);
        }
    }
    private static void SaveFeedbackArtifact(InputRasterFixture fixture, string name)
    {
        var folder = Environment.GetEnvironmentVariable("MXUI_FEEDBACK_ARTIFACTS");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder); fixture.Bitmap.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }
}
