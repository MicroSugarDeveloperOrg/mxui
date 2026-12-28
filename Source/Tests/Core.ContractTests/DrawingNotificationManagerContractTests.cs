using MicroSugar.Mxui.Headless;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML WindowNotificationManager / NotificationCard on DrawingNotification.</summary>
[TestClass]
public class DrawingNotificationManagerContractTests
{
    [TestMethod]
    public void ManagerShowsCardsCapsThemAndDisposesClosedOnes()
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene);
        var manager = new DrawingNotificationManager { Position = NotificationPlacement.BottomLeft, MaxItems = 2 };
        scene.Children.Add(manager);
        scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
        var closed = 0;
        var first = manager.Show("One", NotificationKind.Success, TimeSpan.Zero, onClose: () => closed++);
        Assert.IsNotNull(first);
        Assert.IsTrue(first.IsOpen); Assert.AreEqual(NotificationPlacement.BottomLeft, first.Position);
        Assert.AreEqual(NotificationKind.Success, first.NotificationType);
        CollectionAssert.Contains(first.StyleStates.ToList(), "success");
        Assert.IsFalse(first.IsClosed);

        var second = manager.Show("Two", expiration: TimeSpan.Zero)!;
        var third = manager.Show("Three", expiration: TimeSpan.Zero)!;
        Assert.AreEqual(2, manager.OpenNotifications.Count, "MaxItems closes the oldest card.");
        Assert.IsTrue(first.IsClosed); Assert.AreEqual(1, closed, "onClose runs when the card closes.");
        CollectionAssert.AreEqual(new[] { second, third }, manager.OpenNotifications.ToList());

        manager.Show("Four", expiration: TimeSpan.Zero);
        Assert.IsTrue(first.IsDisposed, "Closed cards are disposed by the manager on the next Show.");
        manager.CloseAll();
        Assert.AreEqual(0, manager.OpenNotifications.Count);
    }

    [TestMethod]
    public void CenteredPositionsPlaceCardsInTheMiddleOfTheTopOrBottomEdge()
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene);
        var manager = new DrawingNotificationManager { Position = NotificationPlacement.TopCenter };
        scene.Children.Add(manager);
        scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
        CollectionAssert.Contains(manager.StyleStates.ToList(), "top");
        var top = manager.Show("Top", expiration: TimeSpan.Zero)!;
        var rect = top.PlaceInViewport(new Size(800, 600), 0);
        Assert.AreEqual(400, rect.X + rect.Width / 2, 0.5, "Standard TopCenter centres the card horizontally.");
        Assert.IsTrue(rect.Y < 300, "TopCenter sits at the top edge.");
        manager.Position = NotificationPlacement.BottomCenter;
        CollectionAssert.Contains(manager.StyleStates.ToList(), "bottom");
        var bottom = manager.Show("Bottom", expiration: TimeSpan.Zero)!;
        rect = bottom.PlaceInViewport(new Size(800, 600), 0);
        Assert.AreEqual(400, rect.X + rect.Width / 2, 0.5);
        Assert.IsTrue(rect.Bottom > 300, "BottomCenter sits at the bottom edge.");
        Assert.AreEqual(NotificationPlacement.BottomCenter, bottom.Position);
    }

    [TestMethod]
    public void CardRaisesNotificationClosedAndClosesOnClick()
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
        using var card = new DrawingNotification { Content = "Hi", CloseOnClick = true, Duration = TimeSpan.Zero, NotificationType = NotificationKind.Warning };
        var raised = false; card.NotificationClosed += (_, _) => raised = true;
        Assert.IsTrue(card.Show(anchor));
        CollectionAssert.Contains(card.StyleStates.ToList(), "warning");
        card.OnPointerReleased(new MicroSugar.Mxui.Input.PointerEventArgs(MicroSugar.Mxui.Input.PointerPhase.Released, MicroSugar.Mxui.Input.PointerDeviceType.Mouse));
        Assert.IsFalse(card.IsOpen, "CloseOnClick closes the card.");
        Assert.IsTrue(card.IsClosed); Assert.IsTrue(raised);
    }

    [TestMethod]
    [Timeout(10000)]
    public void FourthCardDoesNotWaitForAnimatedExit()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        using var manager = new DrawingNotificationManager { MaxItems = 3 };
        scene.Content = manager;
        using var host = new HeadlessSceneHost(scene, new Size(800, 600));
        var closed = 0;
        var closing = 0;
        var first = manager.Show("1", NotificationKind.Success, TimeSpan.FromSeconds(3), "Title", onClose: () => closed++)!;
        first.Closing += (_, _) => Assert.AreEqual(1, ++closing);
        var second = manager.Show("2", NotificationKind.Success, TimeSpan.FromSeconds(3), "Title")!;
        var third = manager.Show("3", NotificationKind.Success, TimeSpan.FromSeconds(3), "Title")!;
        var fourth = manager.Show("4", NotificationKind.Success, TimeSpan.FromSeconds(3), "Title")!;
        CollectionAssert.AreEqual(new[] { second, third, fourth }, manager.OpenNotifications.ToList());
        Assert.IsTrue(first.IsClosing);
        Assert.AreEqual(0, closed);
        host.Advance(TimeSpan.FromMilliseconds(400));
        Assert.AreEqual(1, closing);
        Assert.AreEqual(1, closed);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(10000)]
    public void CancelingExitRestoresOriginalOrderWithoutRetrying(bool reducedMotion)
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = reducedMotion };
        using var theme = AntDesignStyles.Attach(scene);
        using var manager = new DrawingNotificationManager { MaxItems = 2 };
        scene.Content = manager;
        using var host = new HeadlessSceneHost(scene, new Size(800, 600));
        var first = manager.Show("1")!;
        var second = manager.Show("2")!;
        var count = 0;
        first.Closing += (_, _) =>
        {
            Assert.IsFalse(manager.OpenNotifications.Contains(first));
            Assert.AreEqual(1, ++count);
            first.IsOpen = true;
        };
        var third = manager.Show("3")!;
        host.Advance(TimeSpan.FromMilliseconds(400));
        Assert.IsTrue(first.IsOpen);
        Assert.IsTrue(second.IsClosed);
        CollectionAssert.AreEqual(new[] { first, third }, manager.OpenNotifications.ToList());
    }

    [TestMethod]
    public void LoweringLimitRetiresCollapsedCardsAndDisposesPendingExits()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        using var manager = new DrawingNotificationManager { MaxItems = 12 };
        scene.Content = manager;
        using var host = new HeadlessSceneHost(scene, new Size(800, 600));
        var cards = Enumerable.Range(1, 12).Select(i => manager.Show(i.ToString())!).ToArray();
        foreach (var card in cards) card.IsStackingEnabled = true;
        host.Advance(TimeSpan.FromMilliseconds(300));
        Assert.IsTrue(cards.Last().IsStackCollapsed);
        cards[0].Close();
        manager.MaxItems = 2;
        CollectionAssert.AreEqual(cards.Skip(10).ToArray(), manager.OpenNotifications.ToArray());
        Assert.IsTrue(cards.Take(10).All(card => card.IsClosing));
        manager.Dispose();
        Assert.IsTrue(cards.All(card => card.IsDisposed));
    }

    [TestMethod]
    public void CloseAllAllowsNewCardsDuringAndAfterClosing()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        using var manager = new DrawingNotificationManager();
        scene.Content = manager;
        using var host = new HeadlessSceneHost(scene, new Size(800, 600));
        var first = manager.Show("1", onClose: () => manager.Show("after"))!;
        first.Closing += (_, _) => manager.Show("during");
        manager.Show("2");
        manager.CloseAll();
        host.Advance(TimeSpan.FromMilliseconds(400));
        CollectionAssert.AreEqual(new[] { "during", "after" }, manager.OpenNotifications.Select(c => c.Content).ToArray());
    }

    [TestMethod]
    public void MessageLimitImmediatelyRemovesEvenADeferredMessage()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        using var host = new HeadlessSceneHost(scene, new Size(800, 600));
        scene.Messages.MaxCount = 1;
        var first = scene.Messages.Success("1");
        first.Close();
        Assert.IsTrue(first.IsClosing);
        var second = scene.Messages.Success("2");
        Assert.AreSame(second, scene.Messages.Messages.Single());
        Assert.IsFalse(first.IsClosing);
    }
}
