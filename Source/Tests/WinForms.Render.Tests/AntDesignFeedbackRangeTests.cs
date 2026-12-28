using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using Brushes = MicroSugar.Mxui.Media.Brushes;
namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void RadioAndToggleAppearanceRetainGroupingAndMvvm()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntRanges(0) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var groups = SelectWalk(page).OfType<DrawingRadioGroup>().ToArray(); var radio = groups[0];
        var radios = radio.TemplateNameScope!.Get<DrawingRadioGroupPresenter>("PART_ItemsPresenter").Containers;
        f.Click(radios[2]); f.Paint(); Assert.AreEqual(2, page.Model.Selection); Assert.IsTrue(radios[2].IsSelected); Assert.IsFalse(radios[0].IsSelected);
        radio.Focus(); f.Scene.OnKeyDown(new KeyEventArgs(Key.Left)); f.Paint(); Assert.AreEqual(1, page.Model.Selection);
        page.Model.Next.Execute(null); Assert.IsTrue(radios[2].IsSelected);
        var disabled = SelectWalk(page).OfType<DrawingRadioButton>().First(r => !r.IsEnabled); f.Click(disabled); Assert.IsFalse(disabled.IsChecked);
        var button = groups[2].TemplateNameScope!.Get<DrawingRadioGroupPresenter>("PART_ItemsPresenter").Containers[2]; Assert.IsNull(SelectWalk(button).OfType<AntDesignRadioIndicator>().FirstOrDefault()); Assert.IsTrue(button.LayoutRect.Width < 150, "Button radios size to their labels");
        button.IsEnabled = false; Assert.AreEqual(Token(button, "text-disabled"), button.Foreground); button.IsEnabled = true; button.Background = Brushes.Gold; Assert.AreSame(Brushes.Gold, button.Background);
        var toggle = SelectWalk(page).OfType<DrawingToggleButton>().First(t => t is not DrawingRadioButton); f.Click(toggle); Assert.IsFalse(toggle.IsChecked);
    }
    [TestMethod]
    public void SliderValueGeometryKeyboardAndThemeMotionStayIndependent()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntRanges(1) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); var slider = page.Slider!;
        var track = slider.TemplateNameScope!.Get<AntDesignSliderPresenter>("PART_Track"); Assert.AreEqual(10d, track.ThumbDiameter); Assert.IsTrue(slider.IsMoveToPointEnabled);
        f.Click(slider); f.Paint(); Assert.AreEqual(slider.Value, page.Model.Value); Assert.IsTrue(slider.Value > 45 && slider.Value < 55);
        slider.Focus(); var before = slider.Value; f.Scene.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual(before + 1, slider.Value);
        f.Scene.IsReducedMotionPreferred = false; f.Pointer(slider, PointerPhase.Moved); f.Paint(); Assert.IsTrue(track.IsActive);
        Assert.AreEqual(10d, track.ThumbDiameter, "Visual hover growth must not change input travel");
        slider.FlowDirection = DrawingFlowDirection.RightToLeft; f.Scene.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual(before, slider.Value);
        slider.IsEnabled = false; slider.SetInteractiveValue(90); Assert.AreEqual(before, slider.Value);
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(track.IsMotionEnabled);
        var old = slider.TemplateRoot!; slider.Template = new DrawingControlTemplate(_ => new DrawingRangePresenter(), c => c.RegisterName("PART_Track", c.Root)); f.Paint(); Assert.IsTrue(old.IsDisposed);
    }
    [TestMethod]
    public void SwitchThumbLoadingSmallRtlAndRetirementHonorMotionPolicy()
    {
        using var f = new InputRasterFixture(); using var controls = new DrawingStack { Spacing = 20, Margin = new Thickness(24) }; using var control = new DrawingSwitch { CheckedContent = "开启", UncheckedContent = "关闭" };
        controls.Children.Add(control); f.Scene.Children.Add(controls); f.Paint(); Assert.AreEqual(22d, control.Height); Assert.IsTrue(control.LayoutRect.Width < 150, "An inline switch must not fill its parent");
        control.CheckedContent = "较长的开启说明"; f.Paint(); var stableWidth = control.LayoutRect.Width;
        var part = control.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch"); f.Scene.IsReducedMotionPreferred = false;
        f.Click(control); Assert.IsTrue(control.IsChecked); Assert.IsTrue(part.IsAnimating); f.Paint(); Assert.IsTrue(part.ThumbPosition > 0 && part.ThumbPosition < 1);
        for (var i = 0; i < 16; i++) f.Paint(); Assert.AreEqual(1d, part.ThumbPosition); Assert.AreEqual(stableWidth, control.LayoutRect.Width, .001);
        control.IsLoading = true; f.Paint(); Assert.IsTrue(part.IsAnimating); f.Click(control); Assert.IsTrue(control.IsChecked, "Loading blocks activation, not bound state");
        f.Scene.AnimationsEnabled = false; Assert.IsFalse(part.IsAnimating); control.IsChecked = false; Assert.AreEqual(0d, part.ThumbPosition);
        control.IsLoading = false; control.StyleClasses.Add("small"); control.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint(); Assert.AreEqual(16d, control.Height); Assert.AreEqual(28d, control.MinWidth);
        var old = control.TemplateRoot!; control.Template = new DrawingControlTemplate(_ => new DrawingSwitchPresenter()); f.Paint(); Assert.IsTrue(old.IsDisposed); Assert.IsFalse(part.IsAnimating); Assert.IsFalse(control.IsChecked);
    }
    [TestMethod]
    public void ProgressShapesInterpolationStepsAndPolicyLeaveBoundValueUntouched()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntRanges(2) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); var progress = page.Progress!;
        var part = (AntDesignProgressPresenter)progress.TemplateRoot!; f.Scene.IsReducedMotionPreferred = false; page.Model.Value = 85;
        Assert.AreEqual(85d, progress.Value); Assert.IsTrue(part.IsAnimating); f.Paint(); Assert.IsTrue(part.DisplayedFraction > .35 && part.DisplayedFraction < .85);
        f.Scene.AnimationsEnabled = false; Assert.AreEqual(.85, part.DisplayedFraction, .001); Assert.IsFalse(part.IsAnimating);
        ProgressAssist.SetShape(progress, ProgressShape.Dashboard); ProgressAssist.SetSteps(progress, 20); progress.Width = 160; progress.Height = 160; f.Paint(); Assert.AreEqual(ProgressShape.Dashboard, ProgressAssist.GetShape(progress));
        progress.Foreground = Brushes.Gold; page.Model.Value = 100; Assert.AreSame(Brushes.Gold, progress.Foreground); Assert.AreEqual(100d, page.Model.Value);
        var old = progress.TemplateRoot!; progress.Template = new DrawingControlTemplate(_ => new DrawingRangePresenter()); f.Paint(); Assert.IsTrue(old.IsDisposed); Assert.IsFalse(part.IsAnimating);
        using var plain = new DrawingProgressBar { Theme = null, Template = new DrawingControlTemplate(_ => new DrawingRangePresenter()), Value = 72 }; Assert.AreEqual(.72, plain.RangeFraction, .001);
    }
    [TestMethod]
    public void FeedbackOverlaysCloseRetargetAndReleaseWithoutLosingResults()
    {
        using var f = new InputRasterFixture(); using var anchor = new DrawingButton { Content = "open", Width = 120, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; f.Scene.Children.Add(anchor); f.Paint(); f.Scene.IsReducedMotionPreferred = false;
        using var drawer = new DrawingDrawer { Title = "Drawer", Content = "内容" };
        foreach (var edge in new[] { DrawerEdge.Left, DrawerEdge.Right, DrawerEdge.Top, DrawerEdge.Bottom })
        {
            drawer.Edge = edge; Assert.IsTrue(drawer.Show(anchor)); for (var i = 0; i < 22; i++) f.Paint(); drawer.CloseCommand.Execute(null); Assert.IsTrue(drawer.IsClosing); f.Paint(); drawer.Show(anchor); Assert.IsFalse(drawer.IsClosing); f.Scene.AnimationsEnabled = false; drawer.Close(); Assert.IsFalse(drawer.IsOpen); f.Scene.AnimationsEnabled = true;
        }
        anchor.Focus(); using var modal = new DrawingOverlayMessageBox { Title = "Modal", Content = "保留当前上下文", Buttons = MessageBoxButtons.OkCancel };
        var result = modal.ShowAsync(anchor); f.Paint(); Assert.IsFalse(modal.IsCentered); Assert.AreEqual(100d, modal.LayoutRect.Y, .1);
        Assert.IsFalse(modal.CompleteCommand.CanExecute(null)); Assert.IsTrue(modal.CompleteCommand.CanExecute(MessageBoxResult.Ok)); modal.CompleteCommand.Execute(MessageBoxResult.Ok); Assert.AreEqual(MessageBoxResult.Ok, result.GetAwaiter().GetResult()); Assert.IsTrue(modal.IsClosing);
        f.Scene.AnimationsEnabled = false; Assert.IsFalse(modal.IsOpen); Assert.IsFalse(modal.IsClosing); Assert.IsFalse(modal.CloseCommand.CanExecute(null)); Assert.AreSame(anchor, f.Scene.FocusedElement);
        using var notice = new DrawingNotification { Title = "通知", Content = "正文会自动换行", Duration = TimeSpan.Zero, Kind = NotificationKind.Warning, Position = NotificationPlacement.BottomLeft };
        Assert.IsTrue(notice.Show(anchor)); f.Paint(); Assert.AreEqual(24d, notice.LayoutRect.X, .1); Assert.AreEqual(24d, notice.ViewportMargin);
        var icon = notice.TemplateNameScope!.Get<AntDesignNotificationIndicator>("PART_Icon"); Assert.AreEqual(MessageKind.Warning, icon.Kind); notice.Kind = NotificationKind.Success; Assert.AreEqual(MessageKind.Success, icon.Kind); icon.Kind = MessageKind.Error; notice.Kind = NotificationKind.Information; Assert.AreEqual(MessageKind.Error, icon.Kind, "A local template glyph override retains priority");
        notice.Background = Brushes.Gold; f.Scene.RequestedThemeVariant = ThemeVariant.Light; Assert.AreSame(Brushes.Gold, notice.Background);
        f.Scene.AnimationsEnabled = true; notice.Close(); Assert.IsTrue(notice.IsClosing); var old = notice.TemplateRoot!; notice.Template = new DrawingControlTemplate(_ => new DrawingBorder()); Assert.IsTrue(old.IsDisposed); Assert.IsFalse(notice.IsOpen); Assert.IsFalse(notice.IsClosing);
        f.Scene.AnimationsEnabled = false; var messages = DrawingMessages.For(anchor); var message = messages.Loading("处理中", TimeSpan.Zero, "same"); f.Paint(); var updated = messages.Success("已完成", key: "same"); Assert.AreSame(message, updated); Assert.AreEqual(MessageKind.Success, message.Kind); messages.DestroyAll(); f.Paint(); Assert.IsFalse(message.IsOpen); var timed = messages.Information("短提示", TimeSpan.FromMilliseconds(50)); for (var i = 0; i < 6; i++) f.Paint(); Assert.IsTrue(timed.Completion.IsCompleted); Assert.IsTrue(timed.IsDisposed, "Disabling motion must not disable duration or service cleanup");
    }
    public static void RenderFeedbackRangeGallery(string folder)
    {
        Directory.CreateDirectory(folder); using var f = new InputRasterFixture();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        foreach (var section in new[] { 0, 1, 2 })
        {
            using var page = new RenderSampleAntRanges(section) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Scene.RequestedThemeVariant = theme; f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"Range-{section}-{theme}.png")); f.Scene.Children.Remove(page);
        }
        using var switches = new DrawingStack { Spacing = 20, Margin = new Thickness(24) }; foreach (var small in new[] { false, true }) foreach (var state in new[] { false, true }) { var sw = new DrawingSwitch { IsChecked = state, CheckedContent = "开启", UncheckedContent = "关闭" }; if (small) sw.StyleClasses.Add("small"); switches.Children.Add(sw); switches.Children.Add(new DrawingSwitch { IsChecked = state, IsLoading = true }); } f.Scene.Children.Add(switches); f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Switch-Dark.png")); f.Scene.Children.Remove(switches);
        using var anchor = new DrawingButton { Content = "背景页面", Width = 120, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; f.Scene.Children.Add(anchor);
        using var drawer = new DrawingDrawer { Title = "Drawer / 抽屉", Content = new DrawingTextBox { Text = "抽屉内容" } }; drawer.Show(anchor); f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Drawer-Dark.png")); drawer.Close();
        using var modal = new DrawingOverlayMessageBox { Title = "Modal / 确认", Content = "标题、正文与按钮区遵循统一的间距；Tab 焦点限定在当前弹层。", Buttons = MessageBoxButtons.OkCancel }; modal.Show(anchor); f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Modal-Dark.png")); modal.Close();
        using var notice = new DrawingNotification { Title = "保存成功", Content = "Notification 通知：这里显示详细说明，正文支持自动换行。", Kind = NotificationKind.Success, Duration = TimeSpan.Zero }; notice.Show(anchor); var message = DrawingMessages.For(anchor).Success("操作成功 / Message", TimeSpan.Zero); f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Feedback-Dark.png")); notice.Close(); DrawingMessages.For(anchor).DestroyAll();
        f.Scene.Children.Remove(anchor); using var performance = new RenderSampleAntRanges(2) { Margin = new Thickness(24) }; f.Scene.Children.Add(performance); for (var i = 0; i < 5; i++) f.Paint();
        var bytes = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew(); var input = 0d;
        for (var i = 0; i < 40; i++) { var tick = Stopwatch.GetTimestamp(); performance.Model.Value = i % 101; input += (Stopwatch.GetTimestamp() - tick) * 1000d / Stopwatch.Frequency; f.Paint(); } watch.Stop();
        Console.WriteLine($"Feedback/range actual Progress gallery native GDI 1100x1400 @125% motion OFF: {watch.Elapsed.TotalMilliseconds / 40:F2} ms/frame; binding {input / 40:F3} ms/update; {(GC.GetTotalAllocatedBytes(false) - bytes) / 40} allocated B/frame.");
        f.Scene.IsReducedMotionPreferred = false; performance.Model.Value = 80; var animatedBytes = GC.GetTotalAllocatedBytes(true); var animatedWatch = Stopwatch.StartNew(); for (var i = 0; i < 24; i++) { f.Paint(); if (i is 0 or 4 or 10 or 20) f.Bitmap.Save(Path.Combine(folder, $"Progress-motion-{i:00}.png")); }
        animatedWatch.Stop(); Console.WriteLine($"Progress actual gallery native GDI 1100x1400 @125% motion ON: {animatedWatch.Elapsed.TotalMilliseconds / 24:F2} ms/frame; {(GC.GetTotalAllocatedBytes(false) - animatedBytes) / 24} allocated B/frame (includes four PNG captures).");
        drawer.Show(performance); var drawerBytes = GC.GetTotalAllocatedBytes(true); var drawerWatch = Stopwatch.StartNew();
        for (var i = 0; i < 22; i++) f.Paint(); drawerWatch.Stop(); Console.WriteLine($"Drawer over actual Progress gallery native GDI 1100x1400 @125% motion ON: {drawerWatch.Elapsed.TotalMilliseconds / 22:F2} ms/frame; {(GC.GetTotalAllocatedBytes(false) - drawerBytes) / 22} allocated B/frame.");
        f.Scene.AnimationsEnabled = false; drawer.Close();

    }
}
