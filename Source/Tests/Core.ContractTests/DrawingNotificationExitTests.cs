using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingNotificationExitTests
{
    [TestMethod]
    public void NotificationRetainsPaintAndStackSlotUntilItsExitFinishes()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var first = new DrawingNotification { Content = "first", Duration = TimeSpan.Zero };
        using var next = new DrawingNotification { Content = "next", Duration = TimeSpan.Zero };
        first.Show(anchor); next.Show(anchor); scene.Animations.Tick(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(next.LayoutRect.Y < first.LayoutRect.Y, "Newest notice is first.");
        var position = first.LayoutRect.Y; var closed = 0; next.Closed += (_, _) => closed++;
        next.Close(false); next.Close(false);
        Assert.IsFalse(next.IsOpen); Assert.IsTrue(next.IsClosing); Assert.IsNotNull(next.VisualParent);
        Assert.IsFalse(next.IsInputEnabled); Assert.AreEqual(0, closed);
        scene.HitTest(new Point(0, 0)); Assert.AreEqual(position, first.LayoutRect.Y);
        var border = MotionBorder(next);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(120));
        Assert.IsTrue(border.Opacity < 1 && border.Opacity > 0); Assert.AreNotEqual(DrawingTransform.Identity, border.RenderTransform);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(120));
        Assert.IsFalse(next.IsClosing); Assert.IsNull(next.VisualParent); Assert.AreEqual(1, closed);
        scene.HitTest(new Point(0, 0)); Assert.IsTrue(first.LayoutRect.Y < position);
        var stack = (AntDesignNotificationStackPresenter)first.TemplateRoot!;
        Assert.AreNotEqual(DrawingTransform.Identity, stack.RenderTransform);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(240)); Assert.AreEqual(DrawingTransform.Identity, stack.RenderTransform);
    }

    [TestMethod]
    public void ReopeningCancelsTheOldDeferralAndOldCompletionCannotRemoveTheNewNotice()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var notice = new DrawingNotification { Content = "reopen", Duration = TimeSpan.Zero };
        var closed = 0; notice.Closed += (_, _) => closed++;
        notice.Show(anchor); scene.Animations.Tick(TimeSpan.FromMilliseconds(200));
        notice.Close(false); scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.IsTrue(notice.Show(anchor)); Assert.IsFalse(notice.IsClosing);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(300));
        Assert.IsTrue(notice.IsOpen); Assert.IsNotNull(notice.VisualParent); Assert.AreEqual(0, closed);
        notice.CloseImmediately(); Assert.AreEqual(1, closed); Assert.IsNull(notice.VisualParent);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2), DataRow(3)]
    public void ExitCancellationAndTeardownNeverRetainAClosingNotice(int reason)
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        using var notice = new DrawingNotification { Content = "cancel", Duration = TimeSpan.Zero };
        notice.Show(anchor); scene.Animations.Tick(TimeSpan.FromMilliseconds(200));
        var retiringBorder = MotionBorder(notice);
        notice.Close(false); Assert.IsTrue(notice.IsClosing);
        if (reason == 0) MotionBorder(notice).MotionEnabled = false;
        if (reason == 1) scene.IsReducedMotionPreferred = true;
        if (reason == 2) notice.Template = new DrawingControlTemplate(_ => new DrawingBorder());
        if (reason == 3) scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(notice.IsClosing); Assert.IsNull(notice.VisualParent);
        Assert.IsFalse(scene.Animations.HasWorkFor(retiringBorder), "The retired notice must release its motion; unrelated focus transitions may remain.");
    }

    [TestMethod]
    public void AThirdPartyThemeCanDeferCloseWithoutDependingOnAntDesign()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var notice = new DrawingNotification { Content = "custom", Duration = TimeSpan.Zero };
        IDisposable? deferral = null; notice.Closing += (_, args) => deferral = args.GetDeferral();
        notice.Show(anchor); notice.Close(false);
        Assert.IsTrue(notice.IsClosing); Assert.IsNotNull(notice.VisualParent);
        deferral!.Dispose(); deferral.Dispose(); Assert.IsFalse(notice.IsClosing); Assert.IsNull(notice.VisualParent);
    }

    [TestMethod]
    public void LocalTransformOverrideCancelsExitAndCompletesRemoval()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var notice = new DrawingNotification { Content = "override", Duration = TimeSpan.Zero };
        notice.Show(anchor); scene.Animations.Tick(TimeSpan.FromMilliseconds(200)); notice.Close(false);
        var border = MotionBorder(notice);
        border.RenderTransform = DrawingTransform.Identity;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(1)); scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(notice.IsClosing); Assert.IsNull(notice.VisualParent);
        Assert.AreEqual(DrawingTransform.Identity, border.RenderTransform);
        Assert.IsFalse(scene.Animations.HasWorkFor(border));
    }

    [TestMethod]
    public void ClosingDuringOpenedIsAppliedAfterTheInitialPropertySetter()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var notice = new DrawingNotification { Content = "reentrant", Duration = TimeSpan.Zero };
        notice.Opened += (_, _) => notice.Close(false);
        notice.Show(anchor);
        Assert.IsFalse(notice.IsOpen);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(300));
        Assert.IsFalse(notice.IsClosing); Assert.IsNull(notice.VisualParent);
    }

    private static AntDesignOverlayBorder MotionBorder(DrawingNotification notice) =>
        (AntDesignOverlayBorder)((AntDesignNotificationStackPresenter)notice.TemplateRoot!).Child!;

    [TestMethod]
    public void LongNotificationStringsUseWrappingTemplatesAndPreserveUserOverrides()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var notice = new DrawingNotification { Title = "Long title", Content = new string('a', 180), Duration = TimeSpan.Zero };
        notice.Show(anchor);
        var body = notice.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        Assert.AreEqual(TextLayoutWrapping.Wrap, ((DrawingTextBlock)body.PresentedContent!).Wrapping);
        using var custom = new DrawingTextBlock { Text = "custom" };
        notice.ContentTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "custom", Wrapping = TextLayoutWrapping.NoWrap });
        Assert.AreEqual(TextLayoutWrapping.NoWrap, ((DrawingTextBlock)body.PresentedContent!).Wrapping);
    }

    [TestMethod]
    public void StackReflowKeepsVisualContinuityAndReducedMotionCancelsIt()
    {
        using var scene = new DrawingScene(); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var old = new DrawingNotification { Content = "old", Duration = TimeSpan.Zero }; old.Show(anchor);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(300)); var y = old.LayoutRect.Y;
        using var latest = new DrawingNotification { Content = "latest", Duration = TimeSpan.Zero }; latest.Show(anchor);
        var stack = (AntDesignNotificationStackPresenter)old.TemplateRoot!;
        Assert.AreEqual(y, old.LayoutRect.Y + stack.RenderTransform.OffsetY, .001);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.IsTrue(stack.RenderTransform.OffsetY < 0);
        scene.IsReducedMotionPreferred = true;
        Assert.AreEqual(DrawingTransform.Identity, stack.RenderTransform);
        Assert.IsFalse(scene.Animations.HasWorkFor(stack));
    }
}
