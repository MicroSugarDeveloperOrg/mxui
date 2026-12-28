using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPopupUpdateContractTests
{
    private sealed class MeasuredPopup : DrawingPopup
    {
        public int Measures { get; private set; }
        public Size NaturalSize { get; set; } = new(150, 60);
        protected override Size MeasureOverride(Size constraint)
        { Measures++; return new(Math.Min(constraint.Width, NaturalSize.Width), Math.Min(constraint.Height, NaturalSize.Height)); }
    }

    private sealed class MeasuredMenuPresenter : DrawingMenuPresenter
    {
        public int Measures { get; private set; }
        protected override Size MeasureOverride(Size constraint)
        { Measures++; return base.MeasureOverride(constraint); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PendingPopupOpensAfterItsAnchorSubtreeSettles(bool cancelDuringAttach)
    {
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        using var host = new DrawingBorder();
        using var page = new DrawingStack();
        using var anchor = new DrawingButton { Width = 100, Height = 40 };
        using var editor = new DrawingTextBox();
        using var popup = new DrawingDrawer { PlacementTarget = anchor, Content = editor, IsOpen = true };
        page.Children.Add(anchor);
        scene.Children.Add(host);
        scene.Measure(480, 360);
        scene.Arrange(new Rect(0, 0, 480, 360));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);

        var openCount = 0;
        popup.Opened += (_, _) => openCount++;
        anchor.VisualRootChanged += (_, args) =>
        {
            if (!ReferenceEquals(args.NewRoot, scene)) return;
            Assert.IsNull(popup.VisualParent);
            Assert.AreEqual(0, openCount);
            if (cancelDuringAttach) popup.IsOpen = false;
        };

        host.Child = page;

        Assert.AreEqual(cancelDuringAttach ? 0 : 1, openCount);
        Assert.AreEqual(!cancelDuringAttach, popup.VisualParent is not null);
        if (!cancelDuringAttach)
        {
            Assert.IsNotNull(popup.TemplateRoot);
            Assert.IsTrue(popup.LayoutRect.Width > 0);
            popup.Close();
        }
    }

    [TestMethod]
    public void MenuArrangementReusesMeasuredItemsUntilWidthOrContentChanges()
    {
        using var presenter = new MeasuredMenuPresenter { Theme = null };
        using var item = new DrawingButton { Theme = null, Height = 40 };
        presenter.Children.Add(item);
        presenter.Measure(200, 80);
        presenter.Arrange(new Rect(0, 0, 200, 80));
        Assert.AreEqual(1, presenter.Measures, "Arrange must reuse the measured menu extent.");
        presenter.InvalidateArrange();
        presenter.Arrange(new Rect(0, 0, 200, 80));
        Assert.AreEqual(1, presenter.Measures, "Scrolling/arrange-only changes must not repeat menu measurement.");

        item.Height = 60;
        presenter.Measure(200, 80);
        presenter.Arrange(new Rect(0, 0, 200, 80));
        Assert.AreEqual(2, presenter.Measures);
        Assert.AreEqual(60d, item.LayoutRect.Height);
        presenter.Arrange(new Rect(0, 0, 120, 80));
        Assert.AreEqual(3, presenter.Measures, "A new wrapping width must still measure the items.");
        Assert.AreEqual(120d, item.LayoutRect.Width);
    }

    [TestMethod]
    public void PopupMetricBackfillKeepsRootLayoutValidButStillRepositionsAndClamps()
    {
        using var scene = new DrawingScene(null);
        using var anchor = new DrawingButton { Theme = null, Width = 100, Height = 40 };
        using var popup = new MeasuredPopup { Theme = null, PlacementTarget = anchor, MatchTargetWidth = false };
        var viewport = new Rect(0, 0, 480, 360);
        scene.Children.Add(anchor);
        scene.Measure(viewport.Width, viewport.Height); scene.Arrange(viewport);
        anchor.Arrange(new Rect(20, 20, 100, 40)); scene.OnLoaded();
        popup.IsOpen = true;
        scene.HitTest(new Point(30, 70));
        Assert.IsTrue(scene.IsLayoutValidFor(viewport));

        popup.NaturalSize = new Size(200, 80);
        popup.InvalidateMeasure();
        Assert.IsTrue(scene.IsLayoutValidFor(viewport), "Popup descendants must not invalidate the fixed viewport root.");
        scene.HitTest(new Point(30, 70));
        Assert.AreEqual(new Size(200, 80), popup.LayoutRect.Size);
        Assert.IsTrue(scene.IsLayoutValidFor(viewport));
        popup.InvalidateArrange();
        Assert.IsTrue(scene.IsLayoutValidFor(viewport));
        scene.HitTest(new Point(30, 70));

        scene.Arrange(new Rect(0, 0, 120, 100));
        scene.HitTest(new Point(30, 70));
        Assert.IsTrue(popup.LayoutRect.Right <= 120 && popup.LayoutRect.Bottom <= 100,
            "Viewport changes must still clamp popup placement.");
    }

    [TestMethod]
    public void StablePopupHitTestsReuseBudgetMeasureButContentResizeAndPlacementStayLive()
    {
        using var scene = new DrawingScene(null); using var anchor = new DrawingButton { Width = 100, Height = 40 };
        using var popup = new MeasuredPopup { PlacementTarget = anchor, MatchTargetWidth = false };
        scene.Children.Add(anchor); scene.Arrange(new Rect(0, 0, 480, 360)); anchor.Arrange(new Rect(200, 300, 100, 40));
        scene.OnLoaded();
        popup.IsOpen = true; scene.HitTest(new Point(210, 290));
        Assert.AreEqual(new Rect(200, 240, 150, 60), popup.LayoutRect);
        var measured = popup.Measures;
        for (var i = 0; i < 100; i++) scene.HitTest(new Point(210, 290));
        Assert.AreEqual(measured, popup.Measures, "Hit testing must not alternate budget and final viewport constraints.");

        popup.NaturalSize = new Size(200, 80); popup.InvalidateMeasure();
        scene.UpdateLayout(); // A prior final-viewport measure must not hide this revision.
        scene.HitTest(new Point(210, 290));
        Assert.AreEqual(new Size(200, 80), popup.LayoutRect.Size);
        Assert.IsTrue(popup.Measures > measured);
        measured = popup.Measures; popup.Placement = PopupPlacement.Relative; popup.HorizontalOffset = 10;
        scene.HitTest(new Point(210, 290)); Assert.AreEqual(210d, popup.LayoutRect.X);
        Assert.AreEqual(measured, popup.Measures, "Moving a popup alone must not remeasure its contents.");

        scene.Arrange(new Rect(0, 0, 120, 100)); anchor.Arrange(new Rect(20, 20, 100, 40));
        scene.HitTest(new Point(30, 30)); Assert.AreEqual(120d, popup.LayoutRect.Width);
        Assert.IsTrue(popup.LayoutRect.Right <= 120 && popup.LayoutRect.Bottom <= 100);
        popup.Close(false); popup.IsOpen = true; scene.HitTest(new Point(30, 30));
        Assert.IsTrue(popup.LayoutRect.Right <= 120 && popup.LayoutRect.Bottom <= 100);
        popup.MatchTargetWidth = true; scene.HitTest(new Point(30, 30)); Assert.AreEqual(100d, popup.LayoutRect.Width);
    }

    [TestMethod]
    public void PointerCallbackFailureReleasesUpdateBatchAndCancelsCapture()
    {
        using var scene = new DrawingScene(null); using var button = new DrawingRepeatButton();
        scene.Children.Add(button); scene.Arrange(new Rect(0, 0, 200, 100)); button.Arrange(new Rect(0, 0, 80, 40)); scene.OnLoaded();
        button.Click += (_, _) => throw new InvalidOperationException("Click callback");
        var notices = 0; scene.Invalidated += (_, _) => notices++;
        Assert.Throws<Exception>(() => scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 1, Button = MouseButton.Left }));
        Assert.AreEqual(0, scene.CaptureCount); Assert.IsFalse(button.IsPressed);
        notices = 0; scene.InvalidateVisual(); Assert.AreEqual(1, notices, "Exceptions must not leave host invalidations suspended.");
    }

    [TestMethod]
    public void MenuActivationBatchesTemplateAttachmentSelectionAndFocusChanges()
    {
        using var scene = new DrawingScene(null);
        using var menu = new DrawingMenu();
        using var top = new DrawingMenuItem { Header = "File" };
        using var first = new DrawingMenuItem { Header = "First" };
        using var second = new DrawingMenuItem { Header = "Second" };
        top.Items.Add(first); top.Items.Add(second); menu.Items.Add(top);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(menu); scene.Arrange(new Rect(0, 0, 480, 360));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var notifications = 0;
        var focused = false;
        scene.Invalidated += (_, _) => notifications++;
        first.GotFocus += (_, _) => focused = true;
        top.OnClick();
        Assert.IsTrue(top.IsSubMenuOpen);
        Assert.IsTrue(focused, "Focus callbacks remain synchronous within activation.");
        Assert.AreSame(first, scene.FocusedElement);
        Assert.IsTrue(notifications <= 3, "A single activation must not publish each intermediate focus-path change.");
        notifications = 0;
        top.OnClick();
        Assert.IsFalse(top.IsSubMenuOpen);
        Assert.IsTrue(notifications <= 3);
    }

    [TestMethod]
    public void PopupMountAndRemovalKeepAncestryCallbacksLiveButPublishSettledScene()
    {
        using var scene = new DrawingScene(null);
        using var anchor = new DrawingButton { Width = 100, Height = 40 };
        using var content = new DrawingStack();
        using var popup = new DrawingPopup { PlacementTarget = anchor, Content = content };
        anchor.LogicalOnlyChildren.Add(popup);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 480, 360));
        anchor.Arrange(new Rect(0, 0, 100, 40));
        scene.OnLoaded();
        var children = Enumerable.Range(0, 12).Select(index => new DrawingButton { Content = index.ToString() }).ToArray();
        try
        {
            foreach (var child in children) content.Children.Add(child);
            var notifications = 0;
            var ancestry = 0;
            var notificationsInsideAncestry = 0;
            var settled = false;
            scene.Invalidated += (_, _) =>
            {
                notifications++;
                if (popup.IsOpen) settled |= popup.LayoutRect.Width > 0 && popup.LayoutRect.Height > 0;
            };
            foreach (var child in children)
                child.AncestryChanged += (_, _) =>
                { ancestry++; notificationsInsideAncestry += notifications; };
            popup.IsOpen = true;
            Assert.IsTrue(ancestry >= children.Length, "Tree callbacks remain synchronous.");
            Assert.AreEqual(0, notificationsInsideAncestry, "Do not publish a partly attached popup.");
            Assert.IsTrue(settled, "The published scene must already contain the positioned popup.");
            Assert.IsTrue(notifications <= 3, "Scene invalidations must not scale with template part count.");

            notifications = ancestry = notificationsInsideAncestry = 0;
            popup.Close(false);
            Assert.IsTrue(ancestry >= children.Length);
            Assert.AreEqual(0, notificationsInsideAncestry);
            Assert.IsTrue(notifications <= 3);
            Assert.IsNull(popup.VisualParent);
            Assert.IsFalse(content.IsDisposed);
        }
        finally { foreach (var child in children) child.Dispose(); }
    }

    [TestMethod]
    public void FailedPopupAttachmentReleasesSceneUpdateScope()
    {
        using var scene = new DrawingScene(null);
        using var anchor = new DrawingButton();
        using var popup = new DrawingPopup { PlacementTarget = anchor };
        scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 480, 360));
        scene.OnLoaded();
        EventHandler fail = (_, _) => throw new InvalidOperationException("Ancestry callback");
        popup.AncestryChanged += fail;
        try { Assert.Throws<Exception>(() => popup.IsOpen = true); }
        finally { popup.AncestryChanged -= fail; }
        var changes = 0;
        scene.Invalidated += (_, _) => changes++;
        scene.InvalidateVisual();
        Assert.AreEqual(1, changes, "A failed attachment must not leave invalidations suspended.");
    }

    [TestMethod]
    public void SceneDisposalWithOpenPopupDoesNotStartAnUpdateOnDisposedScene()
    {
        using var scene = new DrawingScene(null);
        using var anchor = new DrawingButton();
        using var popup = new DrawingPopup { PlacementTarget = anchor };
        scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 480, 360));
        scene.OnLoaded();
        popup.IsOpen = true;
        Assert.IsNotNull(popup.VisualParent);
        scene.Dispose();
        Assert.IsNull(popup.VisualParent);
        Assert.IsFalse(popup.IsDisposed);
    }

    [TestMethod]
    public void NestedMenuStillSkipsDisabledItemsAndClosesBeforeCommand()
    {
        using var scene = new DrawingScene(null);
        using var menu = new DrawingMenu();
        using var top = new DrawingMenuItem { Header = "File" };
        using var branch = new DrawingMenuItem { Header = "Export" };
        using var disabled = new DrawingMenuItem { Header = "Disabled", IsEnabled = false };
        using var action = new DrawingMenuItem { Header = "Run" };
        branch.Items.Add(disabled); branch.Items.Add(action); top.Items.Add(branch); menu.Items.Add(top);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(menu); scene.Arrange(new Rect(0, 0, 480, 360)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        top.OpenSubMenu(); branch.OpenSubMenu();
        Assert.AreSame(action, scene.FocusedElement);
        var executed = false;
        action.Click += (_, _) =>
        {
            Assert.IsFalse(top.IsSubMenuOpen); Assert.IsFalse(branch.IsSubMenuOpen);
            Assert.AreNotSame(action, scene.FocusedElement, "Do not expose a detached focused leaf to command callbacks.");
            executed = true;
        };
        scene.OnKeyDown(new KeyEventArgs(Key.Return));
        Assert.IsTrue(executed);
    }
}
