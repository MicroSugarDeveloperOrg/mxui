using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using Point = MicroSugar.Mxui.Point;
using Size = MicroSugar.Mxui.Size;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private static DrawingButton TipAnchor(InputRasterFixture f)
    {
        var canvas = new DrawingCanvas(); var anchor = new DrawingButton { Width = 200, Height = 40, Content = "提示锚点" };
        DrawingCanvas.SetLeft(anchor, 400); DrawingCanvas.SetTop(anchor, 220); canvas.Children.Add(anchor); f.Scene.Children.Add(canvas); f.Paint();
        DrawingToolTip.SetShowDelay(anchor, 0); return anchor;
    }
    private static DrawingToolTip? ActiveTip(DrawingElement anchor) => anchor.LogicalOnlyChildren.OfType<DrawingToolTip>().SingleOrDefault(tip => tip.IsOpen);
    private static AntDesignToolTipPresenter TipPart(DrawingToolTip tip) => tip.TemplateNameScope!.Get<AntDesignToolTipPresenter>("PART_ContentPresenter");

    [TestMethod]
    public void ToolTipEmptyContentLiveUpdateWrapPlacementAndCleanup()
    {
        using var f = new InputRasterFixture(); var anchor = TipAnchor(f); using var service = new DrawingToolTipService(f.Scene);
        DrawingToolTip.SetTip(anchor, ""); service.Track(anchor); service.Advance(); Assert.IsFalse(service.IsPending); Assert.IsNull(ActiveTip(anchor));
        DrawingToolTip.SetTip(anchor, "中文 / Tooltip"); service.Track(anchor); service.Advance(); f.Paint();
        var tip = ActiveTip(anchor)!; Assert.IsNotNull(tip); Assert.IsTrue(tip.LayoutRect.Height >= 32); Assert.AreEqual(500, tip.LayoutRect.X + tip.LayoutRect.Width / 2, .1);
        Assert.AreEqual(12, 220 - tip.LayoutRect.Bottom, .1);
        DrawingToolTip.SetTip(anchor, "实时更新"); f.Paint(); Assert.AreSame(tip, ActiveTip(anchor)); Assert.AreEqual("实时更新", tip.Content);
        DrawingToolTip.SetTip(anchor, string.Concat(Enumerable.Repeat("长文本 Unicode 中文自动换行，", 18))); f.Paint(); f.Paint(); f.Paint();
        Assert.IsTrue(tip.LayoutRect.Width <= 250.01, $"Width {tip.LayoutRect}, MaxWidth {tip.MaxWidth}"); Assert.IsTrue(tip.LayoutRect.Height > 60, $"Height {tip.LayoutRect}; wrap {((DrawingTextBlock)TipPart(tip).PresentedContent!).Wrapping}; font {((DrawingTextBlock)TipPart(tip).PresentedContent!).FontSize}"); Assert.AreEqual(TextLayoutWrapping.Wrap, ((DrawingTextBlock)TipPart(tip).PresentedContent!).Wrapping);
        var changes = 0; tip.PlacementChanged += (_, _) => changes++; var oldX = tip.LayoutRect.X;
        DrawingCanvas.SetLeft(anchor, 410); f.Paint(); Assert.IsTrue(changes > 0); Assert.AreEqual(oldX + 10, tip.LayoutRect.X, .1);
        service.Track(null); service.Advance(TimeSpan.FromMilliseconds(50)); Assert.IsTrue(tip.IsOpen);
        service.Track(anchor); service.Advance(TimeSpan.FromMilliseconds(100)); Assert.IsTrue(tip.IsOpen, "Reentry cancels leave delay");
        service.Track(null); service.Advance(TimeSpan.FromMilliseconds(100)); Assert.IsTrue(tip.IsDisposed); Assert.AreEqual(0, anchor.LogicalOnlyChildren.Count);
        DrawingToolTip.SetTip(anchor, 0); service.Track(anchor); service.Advance(); f.Paint(); Assert.IsNotNull(ActiveTip(anchor), "Numeric zero is content");
        DrawingToolTip.SetTip(anchor, ""); Assert.IsNull(ActiveTip(anchor)); Assert.AreEqual(0, anchor.LogicalOnlyChildren.Count);
        DrawingToolTip.SetTip(anchor, "恢复绑定内容"); service.Advance(); f.Paint(); Assert.IsNotNull(ActiveTip(anchor), "Content restoration while stationary must reopen");
    }

    [TestMethod]
    public void ToolTipTwelvePlacementsFlipShiftRtlAndTemplateIndependence()
    {
        using var tip = new DrawingToolTip { Theme = null, Content = "third party", Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)) };
        var policy = (IDrawingAnchoredPopupPlacement)tip; var anchor = new Rect(400, 300, 200, 40); var size = new Size(120, 34); var viewport = new Size(1100, 1400);
        foreach (var placement in Enum.GetValues<ToolTipPlacement>())
        {
            tip.TipPlacement = placement; var bounds = policy.PlaceAtAnchor(anchor, viewport, size, false);
            Assert.AreEqual(placement, tip.ActualPlacement);
            Assert.IsTrue(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= viewport.Width && bounds.Bottom <= viewport.Height);
            var side = (int)placement / 3;
            Assert.IsTrue(side switch { 0 => bounds.Bottom < anchor.Top, 1 => bounds.Top > anchor.Bottom, 2 => bounds.Right < anchor.Left, _ => bounds.Left > anchor.Right });
        }
        tip.TipPlacement = ToolTipPlacement.Top; policy.PlaceAtAnchor(new Rect(0, 0, 80, 40), viewport, size, false); Assert.AreEqual(ToolTipPlacement.Bottom, tip.ActualPlacement);
        tip.TipPlacement = ToolTipPlacement.Left; policy.PlaceAtAnchor(new Rect(0, 300, 80, 40), viewport, size, false); Assert.AreEqual(ToolTipPlacement.Right, tip.ActualPlacement);
        tip.TipPlacement = ToolTipPlacement.TopLeft; var normal = policy.PlaceAtAnchor(anchor, viewport, size, false); var mirrored = policy.PlaceAtAnchor(anchor, viewport, size, true);
        Assert.AreEqual(400d, normal.X); Assert.AreEqual(480d, mirrored.X);
        tip.PointAtCenter = true; var centered = policy.PlaceAtAnchor(anchor, viewport, size, false); Assert.AreEqual(500, centered.X + tip.AnchorPoint.X, .01);
        using var f = new InputRasterFixture(); var button = TipAnchor(f); Assert.IsTrue(tip.ShowAt(button)); f.Paint(); Assert.IsTrue(tip.IsOpen); Assert.AreEqual(4d, tip.PlacementGap); Assert.IsInstanceOfType<DrawingContentPresenter>(tip.TemplateRoot);
        using var ordinary = new DrawingFlyout { Content = "existing popup", Width = 120, Height = 40, Placement = PopupPlacement.Top, Theme = null };
        Assert.IsTrue(ordinary.ShowAt(button)); f.Paint(); Assert.AreEqual(button.LayoutRect.X, ordinary.LayoutRect.X, .01, "Ordinary Popup Top remains start-aligned");
        var moves = 0; ordinary.PlacementChanged += (_, _) => moves++; DrawingCanvas.SetLeft(button, 430); f.Paint(); Assert.IsTrue(moves > 0);
    }

    [TestMethod]
    public void ToolTipTriggersControlledBindingsColorsAndBorrowedLifetime()
    {
        using var f = new InputRasterFixture(); var anchor = TipAnchor(f);
        DrawingToolTip.SetTip(anchor, "focus"); DrawingToolTip.SetTrigger(anchor, ToolTipTrigger.Focus); anchor.Focus(); f.Paint(); Assert.IsNotNull(ActiveTip(anchor));
        DrawingToolTip.SetTrigger(anchor, ToolTipTrigger.Click); f.Click(anchor); f.Paint(); Assert.IsNotNull(ActiveTip(anchor)); f.Click(anchor); f.Paint(); Assert.IsNull(ActiveTip(anchor));
        DrawingToolTip.SetTrigger(anchor, ToolTipTrigger.ContextMenu); f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 500, Y = 240, Button = MouseButton.Right }); f.Paint(); Assert.IsNotNull(ActiveTip(anchor));
        DrawingToolTip.SetTrigger(anchor, ToolTipTrigger.Hover);
        using var service = new DrawingToolTipService(f.Scene); using var configured = new DrawingToolTip { Content = "yellow", Background = Brushes.Gold };
        DrawingToolTip.SetTip(anchor, configured); service.Track(anchor); service.Advance(); f.Paint(); Assert.AreSame(configured, ActiveTip(anchor)); Assert.AreEqual(Colors.Black, ((SolidColorBrush)configured.Foreground!).Color);
        configured.Foreground = Brushes.Purple; configured.Background = Brushes.White; Assert.AreSame(Brushes.Purple, configured.Foreground);
        service.Hide(); Assert.IsFalse(configured.IsDisposed); Assert.IsNull(configured.LogicalParent);
        configured.Content = ""; service.Track(anchor); Assert.IsFalse(service.IsPending); configured.Content = "恢复配置内容"; service.Advance(); f.Paint(); Assert.IsTrue(configured.IsOpen); configured.Content = ""; f.Paint(); Assert.IsNull(configured.VisualParent); configured.Content = "再次恢复"; f.Paint(); Assert.IsNotNull(configured.VisualParent); service.Hide();
        using var page = new RenderSampleToolTips(); f.Scene.Children.Add(page); f.Paint(); page.Model.IsOpen = true; f.Paint(); Assert.IsNotNull(page.ControlledTip.VisualParent);
        page.Model.Update.Execute(null); f.Paint(); Assert.AreEqual(page.Model.Text, page.ControlledTip.Content);
        page.Model.Clear.Execute(null); f.Paint(); Assert.IsNull(page.ControlledTip.VisualParent); Assert.IsTrue(page.Model.IsOpen);
        page.Model.Update.Execute(null); f.Paint(); Assert.IsNotNull(page.ControlledTip.VisualParent);
        page.ControlledTip.Close(false); Assert.IsFalse(page.Model.IsOpen);
    }

    [TestMethod]
    public void ToolTipMotionReentryPolicyAndTemplateRetirementReleaseDeferrals()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false; var anchor = TipAnchor(f);
        using var tip = new DrawingToolTip { Content = "animated tooltip" }; anchor.LogicalOnlyChildren.Add(tip);
        Assert.IsTrue(tip.ShowAt(anchor)); var part = TipPart(tip); Assert.AreEqual(.8, part.RenderTransform.M11, .001); Assert.AreEqual(0, part.Opacity, .001);
        f.Paint(); f.Paint(); Assert.IsTrue(part.Opacity > 0 && part.Opacity < 1);
        tip.Close(false); Assert.IsTrue(tip.IsClosing); Assert.IsNotNull(tip.VisualParent); f.Paint();
        Assert.IsTrue(tip.ShowAt(anchor)); Assert.IsFalse(tip.IsClosing); for (var i = 0; i < 9; i++) f.Paint(); Assert.IsTrue(tip.IsOpen); Assert.AreEqual(1d, part.Opacity); Assert.IsTrue(part.RenderTransform.IsIdentity);
        tip.Close(false); Assert.IsTrue(tip.IsClosing); f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(tip.IsClosing); Assert.IsNull(tip.VisualParent);
        Assert.IsTrue(tip.ShowAt(anchor)); f.Paint(); Assert.AreEqual(1d, TipPart(tip).Opacity);
        f.Scene.AnimationsEnabled = true; f.Scene.IsReducedMotionPreferred = true; tip.Close(false); Assert.IsFalse(tip.IsClosing);
        tip.ShowAt(anchor); f.Paint(); var old = tip.TemplateRoot!;
        tip.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)); f.Paint(); Assert.IsTrue(old.IsDisposed); Assert.AreEqual(4d, tip.PlacementGap);
        tip.Close(false); Assert.IsFalse(tip.IsClosing); Assert.IsNull(tip.VisualParent);
        DrawingToolTip.SetTip(anchor, "owned"); using var service = new DrawingToolTipService(f.Scene); f.Scene.IsReducedMotionPreferred = false;
        service.Track(anchor); service.Advance(); f.Paint(); var owned = ActiveTip(anchor)!; service.Hide(); Assert.IsTrue(owned.IsClosing); service.Track(anchor); service.Advance(); Assert.AreSame(owned, ActiveTip(anchor));
        service.Dispose(); Assert.IsTrue(owned.IsDisposed); Assert.IsFalse(owned.IsClosing);
    }

    public static void RenderToolTipGallery(string folder)
    {
        Directory.CreateDirectory(folder); using var f = new InputRasterFixture(); using var page = new RenderSampleToolTips { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var buttons = WalkTips(page).OfType<DrawingButton>().Where(button => DrawingToolTip.GetTip(button) is DrawingToolTip).Take(12).ToArray();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme; var tips = new List<DrawingToolTip>();
            foreach (var button in buttons.Take(1)) { var tip = (DrawingToolTip)DrawingToolTip.GetTip(button)!; if (tip.LogicalParent is null) button.LogicalOnlyChildren.Add(tip); tip.ShowAt(button); tips.Add(tip); }
            f.Paint(); f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"Tooltip-{theme}.png")); foreach (var tip in tips) tip.CloseImmediately();
        }
        f.Scene.IsReducedMotionPreferred = false; var motionTip = (DrawingToolTip)DrawingToolTip.GetTip(buttons[0])!; motionTip.ShowAt(buttons[0]);
        for (var i = 0; i < 20; i++) { if (i == 10) motionTip.Close(false); f.Paint(); f.Bitmap.Save(Path.Combine(folder, $"motion-{i:D2}.png")); }
        motionTip.ShowAt(buttons[0]); for (var i = 0; i < 10; i++) f.Paint();
        var memory = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 40; i++) { motionTip.Content = "实时更新 " + i; f.Paint(); }
        watch.Stop(); Console.WriteLine($"Tooltip native GDI actual gallery 1100x1400 @125% content+layout+paint: {watch.Elapsed.TotalMilliseconds / 40:F2} ms/frame; {(GC.GetTotalAllocatedBytes(false) - memory) / 40} allocated B/frame.");
        motionTip.CloseImmediately();
        foreach (var button in buttons.Take(2)) DrawingToolTip.SetShowDelay(button, 0);
        long inputTicks = 0; memory = GC.GetTotalAllocatedBytes(true); watch.Restart();
        for (var i = 0; i < 80; i++)
        {
            var start = Stopwatch.GetTimestamp(); f.Pointer(buttons[(i / 8) % 2], PointerPhase.Moved); inputTicks += Stopwatch.GetTimestamp() - start; f.Paint();
        }
        watch.Stop(); Console.WriteLine($"Tooltip native GDI actual gallery pointer+enter/leave motion+layout+paint: {watch.Elapsed.TotalMilliseconds / 80:F2} ms/frame; pointer dispatch {inputTicks * 1000d / Stopwatch.Frequency / 80:F3} ms/event; {(GC.GetTotalAllocatedBytes(false) - memory) / 80} allocated B/frame.");
        f.Scene.AnimationsEnabled = false; for (var i = 0; i < 8; i++) f.Paint();
        memory = GC.GetTotalAllocatedBytes(true); inputTicks = 0; watch.Restart();
        for (var i = 0; i < 80; i++)
        {
            var start = Stopwatch.GetTimestamp(); f.Pointer(buttons[(i / 8) % 2], PointerPhase.Moved); inputTicks += Stopwatch.GetTimestamp() - start; f.Paint();
        }
        watch.Stop(); Console.WriteLine($"Tooltip native GDI actual gallery same pointer workload, global motion OFF: {watch.Elapsed.TotalMilliseconds / 80:F2} ms/frame; pointer dispatch {inputTicks * 1000d / Stopwatch.Frequency / 80:F3} ms/event; {(GC.GetTotalAllocatedBytes(false) - memory) / 80} allocated B/frame.");
        f.Scene.OnPointerExited(); for (var i = 0; i < 16; i++) f.Paint();
        var longAnchor = WalkTips(page).OfType<DrawingButton>().Single(button => Equals(button.Content, "长文本自动换行"));
        using (var longTip = new DrawingToolTip { Content = DrawingToolTip.GetTip(longAnchor) })
        { longAnchor.LogicalOnlyChildren.Add(longTip); longTip.ShowAt(longAnchor); for (var i = 0; i < 9; i++) f.Paint(); f.Bitmap.Save(Path.Combine(folder, "Tooltip-wrap.png")); longTip.CloseImmediately(); }
        foreach (var tip in buttons.Select(button => (DrawingToolTip)DrawingToolTip.GetTip(button)!)) tip.Dispose();
    }
    private static IEnumerable<IDrawingElement> WalkTips(IDrawingElement root)
    { yield return root; if (root is IDrawingContainer container) foreach (var child in container.Children) foreach (var node in WalkTips(child)) yield return node; }
}











