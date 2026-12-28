using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingOverlayControlsTests
{
    [TestMethod]
    public void DrawerPlacesOnEachViewportEdgeAndRetainsBorrowedContent()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var anchor = new DrawingButton { Content = "open" };
        using var body = new DrawingTextBox { Text = "borrowed" };
        using var drawer = new DrawingDrawer { Title = "Drawer", Content = body, Extent = 240 };
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded();
        Assert.IsTrue(drawer.Show(anchor));
        Assert.AreEqual(Color.FromArgb(115, 0, 0, 0), ((SolidColorBrush)drawer.MaskBrush!).Color);
        Assert.AreEqual(new Rect(560, 0, 240, 600), drawer.LayoutRect);
        drawer.Edge = DrawerEdge.Left; scene.HitTest(new Point(10, 10));
        Assert.AreEqual(new Rect(0, 0, 240, 600), drawer.LayoutRect);
        drawer.Edge = DrawerEdge.Bottom; scene.HitTest(new Point(10, 10));
        Assert.AreEqual(new Rect(0, 360, 800, 240), drawer.LayoutRect);
        drawer.Close(); Assert.IsFalse(drawer.IsOpen); Assert.IsFalse(body.IsDisposed);
        drawer.Dispose(); Assert.IsFalse(body.IsDisposed);
    }

    [TestMethod]
    public void DrawerAndMaskStartTogetherAndKeepTheirProgressWhenReversed()
    {
        using var scene = new DrawingScene();
        using var anchor = new DrawingButton();
        using var drawer = new DrawingDrawer { Edge = DrawerEdge.Left, Extent = 240 };
        scene.Children.Add(anchor);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded();

        Assert.IsTrue(drawer.Show(anchor));
        var panel = (AntDesignOverlayBorder)drawer.TemplateRoot!;
        var mask = scene.FindPopupBackdrop(drawer)!;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(350));
        Assert.AreEqual(-240d, panel.RenderTransform.OffsetX);
        Assert.AreEqual(0d, mask.MaskOpacity);

        scene.Animations.Tick(TimeSpan.FromMilliseconds(75));
        var opening = mask.MaskOpacity;
        Assert.IsTrue(opening > 0 && opening < 1);
        void AssertInSync() => Assert.AreEqual(240d * (mask.MaskOpacity - 1), panel.RenderTransform.OffsetX, 1e-8);
        AssertInSync();

        drawer.Close();
        scene.Animations.Tick(TimeSpan.FromMilliseconds(350));
        Assert.AreEqual(opening, mask.MaskOpacity, 1e-8);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(75));
        Assert.IsTrue(mask.MaskOpacity > 0 && mask.MaskOpacity < opening);
        AssertInSync();
        var closing = mask.MaskOpacity;
        drawer.IsOpen = true;
        Assert.AreEqual(closing, mask.MaskOpacity, 1e-8);
        AssertInSync();
        scene.Animations.Tick(TimeSpan.Zero);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(300));
        Assert.AreEqual(1d, mask.MaskOpacity);
        Assert.AreEqual(0d, panel.RenderTransform.OffsetX);

        drawer.Close();
        scene.Animations.Tick(TimeSpan.Zero);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(300));
        Assert.IsNull(scene.FindPopupBackdrop(drawer));
    }

    [TestMethod]
    public void NotificationsStackReflowAndExpireWithoutStealingFocus()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton { Content = "anchor" };
        scene.AnimationsEnabled = true;
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var first = new DrawingNotification { Title = "First", Content = "one", Duration = TimeSpan.FromSeconds(1) };
        using var second = new DrawingNotification { Title = "Second", Content = "two", Duration = TimeSpan.Zero };
        Assert.IsTrue(first.Show(anchor)); Assert.IsTrue(second.Show(anchor));
        Assert.AreSame(anchor, scene.FocusedElement);
        Assert.IsTrue(first.LayoutRect.Height > 0 && first.LayoutRect.Height < 300, "A short notification must use natural height.");
        Assert.IsTrue(first.LayoutRect.Y >= second.LayoutRect.Bottom + first.StackGap, "Newest notifications are placed first.");
        var oldFirst = first.LayoutRect.Y;
        second.Close(false); scene.HitTest(new Point(0, 0)); Assert.AreEqual(oldFirst, first.LayoutRect.Y);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(200));
        scene.HitTest(new Point(0, 0)); Assert.IsTrue(first.LayoutRect.Y < oldFirst);
        anchor.Focus(); scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1.1)); Assert.IsFalse(first.IsOpen);
        Assert.AreSame(anchor, scene.FocusedElement);
    }
    [TestMethod]
    [Timeout(10000)]
    public async Task ModalBlocksBackgroundTrapsTabAndCompletesAllClosePaths()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton { Content = "anchor" };
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var box = new DrawingOverlayMessageBox { Title = "Confirm", Content = "Continue?", Buttons = MessageBoxButtons.YesNoCancel };
        var result = box.ShowAsync(anchor);
        Assert.IsFalse(result.IsCompleted); Assert.IsTrue(box.IsYesVisible); Assert.IsFalse(box.IsOkVisible);
        // The scene's own host consumes presses outside the non-dismissable modal.
        var clicked = 0; anchor.Click += (_, _) => clicked++;
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { Button = MouseButton.Left, X = 2, Y = 2 });
        Assert.AreEqual(0, clicked); Assert.IsTrue(box.IsOpen);
        scene.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.IsTrue(DrawingFocus.IsFocusWithin(box), $"Scene focused: {scene.IsFocused}, focused element: {scene.FocusedElement?.GetType().Name}, modal: {box.IsModal}, children: {box.Children.Count}");
        box.TemplateNameScope!.Get<DrawingButton>("PART_YesButton").OnClick();
        Assert.AreEqual(MessageBoxResult.Yes, await result); Assert.AreSame(anchor, scene.FocusedElement);
        var second = box.ShowAsync(anchor); box.Close(); Assert.AreEqual(MessageBoxResult.None, await second);
        var third = box.ShowAsync(anchor); box.Dispose(); Assert.AreEqual(MessageBoxResult.None, await third);
    }
    [TestMethod]
    public void StandaloneOverlayInheritsTriggerResourcesAndReleasesBorrowedTitleAndContext()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton();
        using var title = new DrawingTextBlock { Text = "custom title" };
        using var drawer = new DrawingDrawer { Title = title };
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        anchor.Resources["antd.surface-elevated"] = Brushes.Gold;
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        Assert.IsTrue(drawer.Show(anchor));
        Assert.AreEqual(Color.FromArgb(115, 0, 0, 0), ((SolidColorBrush)drawer.MaskBrush!).Color); Assert.IsNotNull(drawer.TemplateRoot);
        Assert.AreSame(anchor, drawer.LogicalParent); Assert.AreSame(drawer, title.LogicalParent);
        Assert.AreSame(Brushes.Gold, drawer.Background);
        var oldClose = drawer.TemplateNameScope!.Get<DrawingButton>("PART_CloseButton");
        drawer.Template = new DrawingControlTemplate(_ => new DrawingBorder());
        Assert.IsTrue(oldClose.IsDisposed); Assert.IsFalse(title.IsDisposed);
        oldClose.OnClick(); Assert.IsTrue(drawer.IsOpen, "A retired close button must not retain its subscription.");
        drawer.Close(); Assert.IsNull(drawer.LogicalParent);
        Assert.IsFalse(anchor.LogicalOnlyChildren.Contains(drawer));
        drawer.Dispose(); Assert.IsFalse(title.IsDisposed); Assert.IsNull(title.LogicalParent);
    }
    [TestMethod]
    [Timeout(10000)]
    public async Task NotificationAboveModalDoesNotBreakEscapeAndSceneFocusLossKeepsPendingDialog()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton();
        using var box = new DrawingOverlayMessageBox { Content = "modal" };
        using var notice = new DrawingNotification { Content = "notice", Duration = TimeSpan.Zero };
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var result = box.ShowAsync(anchor); Assert.IsTrue(notice.Show(anchor));
        scene.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.IsTrue(DrawingFocus.IsFocusWithin(box));
        scene.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.AreEqual(MessageBoxResult.None, await result); Assert.IsTrue(notice.IsOpen);
        // Switching to another application is not an answer: the dialog and the notice stay, and the
        // dialog still takes the keyboard when the window is activated again.
        result = box.ShowAsync(anchor); scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(result.IsCompleted); Assert.IsTrue(box.IsOpen); Assert.IsTrue(notice.IsOpen);
        scene.OnGotFocus(EventArgs.Empty); scene.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.IsTrue(DrawingFocus.IsFocusWithin(box));
        scene.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.AreEqual(MessageBoxResult.None, await result); Assert.IsTrue(notice.IsOpen);
    }
    [TestMethod]
    public void SceneFocusLossClosesLightDismissPopupsOnly()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton();
        using var flyout = new DrawingFlyout { Content = new DrawingTextBlock { Text = "menu" } };
        using var dialog = new DrawingOverlayPopup { IsModal = true, IsLightDismissEnabled = false, Content = "dialog", Width = 300, Height = 200 };
        using var loading = new DrawingOverlayPopup { IsModal = false, IsLightDismissEnabled = false, Content = "loading" };
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(dialog.Show(anchor)); Assert.IsTrue(loading.Show(anchor)); Assert.IsTrue(flyout.ShowAt(anchor));
        var closing = 0; dialog.Closing += (_, _) => closing++;
        scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(flyout.IsOpen, "menus, drop-downs and flyouts are light-dismissed by deactivation");
        Assert.IsTrue(dialog.IsOpen); Assert.IsTrue(loading.IsOpen); Assert.AreEqual(0, closing);
        scene.Messages.Information("saved", TimeSpan.FromMinutes(1));
        scene.OnGotFocus(EventArgs.Empty); scene.OnLostFocus(EventArgs.Empty);
        Assert.AreEqual(1, scene.Messages.Messages.Count, "messages keep their own lifetime across deactivation");
        Assert.IsTrue(scene.Messages.Messages[0].IsOpen);
    }
    [TestMethod]
    public void RejectedTemplateCannotLeaveOverlayOpenOrRetainItsResourceContext()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton();
        using var drawer = new DrawingDrawer(); scene.Children.Add(anchor);
        using var resources = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var borrowed = new DrawingTextBlock();
        var invalid = new DrawingControlTemplate(_ => new DrawingBorder(), context =>
            context.Bind(borrowed, DrawingElement.WidthProperty, DrawingElement.WidthProperty));
        anchor.Resources[typeof(DrawingDrawer)] = new DrawingControlTheme(typeof(DrawingDrawer), template: invalid);
        Assert.Throws<Exception>(() => drawer.Show(anchor));
        Assert.IsFalse(drawer.IsOpen); Assert.IsNull(drawer.LogicalParent); Assert.IsNull(drawer.VisualParent);
        Assert.IsFalse(anchor.LogicalOnlyChildren.Contains(drawer)); Assert.IsFalse(borrowed.IsDisposed);
    }
}
