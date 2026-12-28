using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using Point = MicroSugar.Mxui.Point;
namespace MicroSugar.Mxui.WinForms.Render.Tests;
public partial class AntDesignInputTests
{
    private static IEnumerable<IDrawingElement> SelectAncestors(IDrawingElement element) { for (var p = element.VisualParent; p is not null; p = p.VisualParent) yield return p; }
    private static void CapabilityPointer(InputRasterFixture f, IDrawingElement element, double fraction, PointerPhase phase)
    {
        double x = 5 + fraction * (element.LayoutRect.Width - 10), y = element.LayoutRect.Height / 2;
        for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        var args = new PointerEventArgs(phase, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left };
        if (phase == PointerPhase.Pressed) f.Scene.OnPointerPressed(args); else if (phase == PointerPhase.Released) f.Scene.OnPointerReleased(args); else f.Scene.OnPointerMoved(args);
    }
    [TestMethod]
    public void RangeSliderTwoEndsTrackDragTabAndIndependentTemplate()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntRanges(1) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var range = page.Children.OfType<DrawingSlider>().First(s => s.IsRangeEnabled && s.IsRangeDragEnabled);
        range.Focus(); range.ActiveThumb = DrawingSliderThumb.Lower;
        f.Scene.OnKeyDown(new(Key.Right)); Assert.AreEqual(25d, range.Value); Assert.AreEqual(25d, page.Model.Lower);
        f.Scene.OnKeyDown(new(Key.Tab)); Assert.AreSame(range, f.Scene.FocusedElement); Assert.AreEqual(DrawingSliderThumb.Upper, range.ActiveThumb);
        f.Scene.OnKeyDown(new(Key.Right)); Assert.AreEqual(75d, range.UpperValue); Assert.AreEqual(75d, page.Model.Upper);
        f.Scene.OnKeyDown(new(Key.Left) { IsComposing = true }); Assert.AreEqual(75d, range.UpperValue);
        f.Scene.OnKeyDown(new(Key.Tab, ModifierKeys.Shift)); Assert.AreEqual(DrawingSliderThumb.Lower, range.ActiveThumb);
        CapabilityPointer(f, range, .45, PointerPhase.Pressed); CapabilityPointer(f, range, .55, PointerPhase.Moved); CapabilityPointer(f, range, .55, PointerPhase.Released);
        Assert.AreEqual(35d, range.Value); Assert.AreEqual(85d, range.UpperValue); Assert.IsFalse(range.IsDragging);
        CapabilityPointer(f, range, .95, PointerPhase.Pressed); CapabilityPointer(f, range, .95, PointerPhase.Released); Assert.AreEqual(DrawingSliderThumb.Upper, range.ActiveThumb); Assert.AreEqual(95d, range.UpperValue);
        range.ActiveThumb = DrawingSliderThumb.Lower; range.SetInteractiveValue(100); Assert.AreEqual(95d, range.Value);
        range.UpperValue = 10; Assert.AreEqual(range.Value, range.UpperValue); range.Minimum = 96; Assert.IsTrue(range.Value >= 96 && range.UpperValue >= range.Value);
        range.IsEnabled = false; range.SetInteractiveUpperValue(100); Assert.AreEqual(96d, range.UpperValue);
        range.IsEnabled = true; range.Minimum = 0; range.Value = 30; range.UpperValue = 70;
        var old = range.TemplateRoot!; range.Template = new DrawingControlTemplate(_ => new DrawingRangePresenter(), c => c.RegisterName("PART_Track", c.Root)); f.Paint(); Assert.IsTrue(old.IsDisposed); Assert.AreEqual(.7, range.UpperRangeFraction, .001);
        range.ActiveThumb = DrawingSliderThumb.Upper; Assert.IsTrue(range.SetSemanticRangeValue(80)); Assert.AreEqual(80d, page.Model.Upper);
    }
    [TestMethod]
    public void NotificationStackHoverPauseProgressAndRetirement()
    {
        using var f = new InputRasterFixture(); using var anchor = new DrawingButton { Content = "background", Width = 120, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; f.Scene.Children.Add(anchor); f.Paint();
        var notices = new List<DrawingNotification>();
        try
        {
            for (var i = 0; i < 5; i++) { var n = new DrawingNotification { Title = "通知 " + i, Content = "正文", Duration = TimeSpan.FromSeconds(20), ShowProgress = true }; notices.Add(n); Assert.IsTrue(n.Show(anchor)); }
            f.Paint(); var newest = notices[4]; Assert.AreEqual(0, newest.StackIndex); Assert.AreEqual(5, newest.StackCount); Assert.IsTrue(newest.IsStackCollapsed);
            Assert.AreEqual(8d, notices[3].LayoutRect.Y - newest.LayoutRect.Y, .01); Assert.IsFalse(notices[0].IsStackItemVisible); Assert.IsFalse(notices[0].IsInputEnabled);
            Assert.AreEqual(0, DrawingSemanticTree.GetChildren(notices[0]).Count);
            newest.CollapsedVisibleCount = 1; f.Paint(); Assert.IsFalse(notices[3].IsStackItemVisible); newest.CollapsedVisibleCount = 3; f.Paint(); Assert.IsTrue(notices[3].IsStackItemVisible);
            var remaining = newest.RemainingProgress; f.Pointer(newest, PointerPhase.Moved); f.Paint(); Assert.IsFalse(newest.IsStackCollapsed);
            for (var i = 0; i < 6; i++) f.Paint(); Assert.AreEqual(remaining, newest.RemainingProgress, .002);
            var gapY = newest.LayoutRect.Bottom + newest.StackGap / 2;
            f.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = newest.LayoutRect.X + 30, Y = gapY }); f.Paint(); Assert.IsFalse(newest.IsStackCollapsed, "Crossing the visual gap must not collapse the stack");
            f.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 5, Y = 1200 }); f.Paint(); Assert.IsTrue(newest.IsStackCollapsed);
            newest.IsStackingEnabled = false; f.Paint(); Assert.IsFalse(newest.IsStackCollapsed); Assert.IsTrue(notices[3].LayoutRect.Y >= newest.LayoutRect.Bottom); newest.IsStackingEnabled = true; f.Paint();
            newest.IsStackExpanded = true; f.Paint(); Assert.IsFalse(newest.IsStackCollapsed); newest.IsStackExpanded = false; f.Paint(); Assert.IsTrue(newest.IsStackCollapsed);
            f.Scene.AnimationsEnabled = false; for (var i = 0; i < 8; i++) f.Paint(); Assert.IsTrue(newest.RemainingProgress < remaining);
            Assert.AreEqual(1, SelectWalk(newest).OfType<AntDesignNotificationProgress>().Count());
            foreach (var n in notices) n.IsStackingEnabled = false; f.Pointer(newest, PointerPhase.Moved); f.Paint();
            var newestPaused = newest.RemainingProgress; var otherRunning = notices[3].RemainingProgress;
            for (var i = 0; i < 8; i++) f.Paint(); Assert.AreEqual(newestPaused, newest.RemainingProgress); Assert.IsTrue(notices[3].RemainingProgress < otherRunning);
            f.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 5, Y = 1200 }); foreach (var n in notices) n.IsStackingEnabled = true; f.Paint();
            notices[0].Close(); notices[1].Close(); f.Paint(); Assert.AreEqual(3, newest.StackCount); Assert.IsFalse(newest.IsStackCollapsed);
            newest.Close(); Assert.IsTrue(newest.Show(anchor)); f.Paint(); Assert.IsFalse(newest.IsStackCollapsed);
            var root = newest.TemplateRoot!; newest.Template = new DrawingControlTemplate(_ => new DrawingBorder()); f.Paint(); Assert.IsTrue(root.IsDisposed);
            using var shortLived = new DrawingNotification { Title = "timer", Duration = TimeSpan.FromMilliseconds(80), ShowProgress = true }; shortLived.Show(anchor); for (var i = 0; i < 8; i++) f.Paint(); Assert.IsFalse(shortLived.IsOpen); Assert.AreEqual(0d, shortLived.RemainingProgress);
        }
        finally { foreach (var n in notices) n.Dispose(); }
    }
    [TestMethod]
    public void ProgressSuccessGradientFormsAndPublicPresentationOptions()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntRanges(2) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var progress = page.Progress!; progress.SuccessValue = 22; Assert.AreEqual(.22, progress.SuccessFraction, .001); progress.Value = 10; Assert.AreEqual(.1, progress.SuccessFraction, .001);
        progress.Foreground = new LinearGradientBrush(new GradientStop(0, MicroSugar.Mxui.Media.Color.FromHtml("#108ee9")), new GradientStop(1, MicroSugar.Mxui.Media.Color.FromHtml("#87d068")));
        foreach (var shape in new[] { ProgressShape.Line, ProgressShape.Circle, ProgressShape.Dashboard }) foreach (var cap in new[] { ProgressLineCap.Round, ProgressLineCap.Butt, ProgressLineCap.Square })
        { ProgressAssist.SetShape(progress, shape); ProgressAssist.SetLineCap(progress, cap); ProgressAssist.SetSteps(progress, 0); progress.Width = shape == ProgressShape.Line ? 500 : 120; progress.Height = shape == ProgressShape.Line ? 30 : 120; progress.Value = 75; f.Paint(); }
        progress.SuccessValue = null; progress.Value = 100; ProgressAssist.SetShape(progress, ProgressShape.Circle); ProgressAssist.SetLineCap(progress, ProgressLineCap.Butt); progress.Width = progress.Height = 120; f.Paint();
        double x = 0, y = 0; for (IDrawingElement? n = progress; n is not null; n = n.VisualParent) { x += n.LayoutRect.X; y += n.LayoutRect.Y; }
        var left = f.Bitmap.GetPixel((int)Math.Round((x + 3) * 1.25), (int)Math.Round((y + 60) * 1.25));
        var right = f.Bitmap.GetPixel((int)Math.Round((x + 117) * 1.25), (int)Math.Round((y + 60) * 1.25));
        Assert.IsTrue(left.B > right.B + 40 && right.G > left.G + 20, "The circular gradient must paint both sides through the brush contract");
        ProgressAssist.SetStrokeThickness(progress, 90); f.Paint(); ProgressAssist.SetStrokeThickness(progress, 0); progress.SuccessValue = 22; progress.Value = 75;
        ProgressAssist.SetSteps(progress, 20); ProgressAssist.SetGapDegrees(progress, 90); ProgressAssist.SetGapPosition(progress, ProgressGapPosition.Left); f.Paint();
        ProgressAssist.SetShape(progress, ProgressShape.Line); ProgressAssist.SetTextPosition(progress, ProgressTextPosition.InsideCenter); ProgressAssist.SetStrokeThickness(progress, 24); progress.Width = 500; progress.Height = 30; f.Paint();
        Assert.AreEqual(ProgressTextPosition.InsideCenter, ProgressAssist.GetTextPosition(progress)); Assert.AreEqual(75d, progress.Value);
        progress.Theme = null; progress.Template = new DrawingControlTemplate(_ => new DrawingRangePresenter()); f.Paint(); Assert.AreEqual(.22, progress.SuccessFraction, .001);
    }
    [TestMethod]
    public void MenuNavigationModesVmCollectionsKeysAndBorrowedNodes()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntMenus { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); var menu = page.InlineMenu;
        var group = (DrawingMenuItem)menu.Items[1]; var leaf = (DrawingMenuItem)group.Items[0]; var root = leaf.TemplateRoot;
        Assert.AreSame(group, leaf.LogicalParent); Assert.IsNotNull(leaf.VisualParent); Assert.IsTrue(group.IsExpanded);
        leaf.OnClick(); Assert.AreEqual("analysis", page.Model.SelectedKey); Assert.IsTrue(leaf.IsNavigationSelected); Assert.IsTrue(group.HasSelectedDescendant); Assert.IsTrue(group.IsExpanded);
        group.Focus(); f.Scene.OnKeyDown(new(Key.Down)); Assert.AreSame(leaf, f.Scene.FocusedElement);
        f.Scene.OnKeyDown(new(Key.Left)); Assert.AreSame(group, f.Scene.FocusedElement); f.Scene.OnKeyDown(new(Key.Left)); Assert.IsFalse(group.IsExpanded); Assert.IsNull(leaf.VisualParent);
        f.Scene.OnKeyDown(new(Key.Right)); f.Paint(); Assert.IsTrue(group.IsExpanded); Assert.AreSame(root, leaf.TemplateRoot);
        page.Model.Collapsed = true; f.Paint(); Assert.IsNull(leaf.VisualParent); Assert.IsTrue(group.IsExpanded); Assert.AreEqual(80d, menu.Width); Assert.AreEqual("工作空间", group.GetValue(DrawingToolTip.TipProperty));
        group.OnClick(); f.Paint(); Assert.IsTrue(group.IsSubMenuOpen); Assert.IsNotNull(leaf.VisualParent); group.IsSubMenuOpen = false;
        page.Model.Collapsed = false; f.Paint(); Assert.IsNotNull(leaf.VisualParent); Assert.AreSame(root, leaf.TemplateRoot);
        var before = group.Items.Count; page.Model.Update.Execute(null); f.Paint(); Assert.AreEqual(before + 1, group.Items.Count); Assert.AreEqual("工作空间 1", group.Header);
        var disabled = (DrawingMenuItem)menu.Items[2]; disabled.OnClick(); Assert.AreEqual("analysis", page.Model.SelectedKey);
        menu.Mode = DrawingMenuMode.Vertical; f.Paint(); Assert.IsNull(leaf.VisualParent); group.OnClick(); f.Paint(); Assert.IsTrue(group.IsSubMenuOpen); var popup = SelectAncestors(leaf).OfType<DrawingPopup>().First(); Assert.AreEqual(PopupPlacement.Right, popup.Placement);
        group.IsSubMenuOpen = false; menu.Mode = DrawingMenuMode.Inline; f.Paint();
        var horizontal = page.Children.OfType<DrawingMenu>().First(); var selected = (DrawingMenuItem)horizontal.Items[0];
        var indicator = selected.TemplateNameScope!.Get<AntDesignMenuSelectionIndicator>("PART_SelectedLine"); f.Scene.IsReducedMotionPreferred = false;
        page.Model.SelectedKey = "home"; Assert.IsTrue(indicator.Reveal < 1); for (var i = 0; i < 16; i++) f.Paint(); Assert.AreEqual(1d, indicator.Reveal);
        page.Model.SelectedKey = "analysis"; f.Scene.AnimationsEnabled = false; Assert.AreEqual(0d, indicator.Reveal);
        using var fixedMenu = new DrawingMenu { Mode = DrawingMenuMode.Inline, Width = 256 };
        using var fixedItem = new DrawingMenuItem { Header = "固定宽度下收起标题", Icon = "+" }; fixedMenu.Items.Add(fixedItem); page.Children.Add(fixedMenu); f.Paint();
        var fixedHeader = fixedItem.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter"); Assert.IsTrue(fixedHeader.LayoutRect.Width > 0);
        fixedMenu.IsInlineCollapsed = true; f.Paint(); Assert.AreEqual(256d, fixedMenu.Width); Assert.AreEqual(0d, fixedHeader.LayoutRect.Width);
        fixedMenu.IsInlineCollapsed = false; f.Paint(); Assert.IsTrue(fixedHeader.LayoutRect.Width > 0); page.Children.Remove(fixedMenu);
        using var automatic = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsInlineCollapsed = true }; page.Children.Add(automatic); f.Paint(); Assert.AreEqual(80d, automatic.Width); page.Children.Remove(automatic);
        var oldTemplate = menu.TemplateRoot!;
        menu.Template = new DrawingControlTemplate(_ => new DrawingMenuPresenter(), c => c.RegisterName("PART_ItemsPresenter", c.Root)); f.Paint(); Assert.IsTrue(oldTemplate.IsDisposed); Assert.IsFalse(leaf.IsDisposed); Assert.IsNotNull(leaf.VisualParent); Assert.AreEqual("analysis", menu.SelectedKey);
    }
    public static void RenderCapabilityGallery(string folder)
    {
        Directory.CreateDirectory(folder); using var f = new InputRasterFixture();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme;
            foreach (var section in new[] { 1, 2 }) { using var page = new RenderSampleAntRanges(section) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"Capability-Range-{section}-{theme}.png")); f.Scene.Children.Remove(page); }
            using var menus = new RenderSampleAntMenus { Margin = new Thickness(24) }; f.Scene.Children.Add(menus); f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"Capability-Menu-{theme}.png")); menus.Model.Collapsed = true; f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"Capability-Menu-Collapsed-{theme}.png")); f.Scene.Children.Remove(menus);
        }
        using var background = new RenderSampleAntMenus { Margin = new Thickness(24) }; f.Scene.Children.Add(background);
        using var anchor = new DrawingButton { Content = "背景页面", Width = 120, Height = 32, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left }; f.Scene.Children.Add(anchor); f.Paint();
        var stack = new List<DrawingNotification>();
        try
        {
            for (var i = 0; i < 5; i++) { var n = new DrawingNotification { Title = "通知 " + (i + 1), Content = "超过三条自动折叠，悬停展开；倒计时暂停。", ShowProgress = true, Duration = TimeSpan.FromSeconds(20), Kind = NotificationKind.Success }; stack.Add(n); n.Show(anchor); }
            f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Capability-Notification-Stack.png")); f.Pointer(stack[4], PointerPhase.Moved); f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Capability-Notification-Expanded.png"));
            f.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 5, Y = 1300 }); for (var i = 0; i < 6; i++) f.Paint();
            var noticeBytes = GC.GetTotalAllocatedBytes(true); var noticeWatch = Stopwatch.StartNew(); for (var i = 0; i < 40; i++) f.Paint(); noticeWatch.Stop();
            Console.WriteLine($"5 Notifications over actual Menu gallery GDI 1100x1400 @125% motion OFF, progress ON: {noticeWatch.Elapsed.TotalMilliseconds / 40:F2} ms/frame, {(GC.GetTotalAllocatedBytes(false) - noticeBytes) / 40} B/frame.");
        }
        finally { foreach (var n in stack) n.Dispose(); } f.Scene.Children.Remove(anchor); f.Scene.Children.Remove(background);
        using var pagePerf = new RenderSampleAntMenus { Margin = new Thickness(24) }; f.Scene.Children.Add(pagePerf); for (var i = 0; i < 8; i++) f.Paint();
        var bytes = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew(); double input = 0;
        for (var i = 0; i < 40; i++) { var tick = Stopwatch.GetTimestamp(); pagePerf.Model.SelectedKey = i % 2 == 0 ? "home" : "analysis"; input += (Stopwatch.GetTimestamp() - tick) * 1000d / Stopwatch.Frequency; f.Paint(); } watch.Stop();
        Console.WriteLine($"Menu actual gallery GDI 1100x1400 @125% motion OFF: {watch.Elapsed.TotalMilliseconds / 40:F2} ms/frame, binding {input / 40:F3} ms/update, {(GC.GetTotalAllocatedBytes(false) - bytes) / 40} B/frame.");
    }
}
