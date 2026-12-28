using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: Carousel IsSwipeEnabled / IsSwiping.</summary>
[TestClass]
public class P4CarouselSwipeContractTests
{
    [TestMethod]
    public void SwipesPastTheThresholdChangeTheItem()
    {
        using var scene = new DrawingScene();
        using var carousel = new DrawingCarousel { ItemsSource = new[] { "a", "b", "c" } };
        scene.Children.Add(carousel); scene.Arrange(new Rect(0, 0, 400, 200)); carousel.Arrange(new Rect(0, 0, 300, 150)); scene.OnLoaded(); scene.UpdateLayout();
        Assert.AreEqual(SwipeAxes.None, DrawingGestures.GetSwipeAxes(carousel));
        carousel.IsSwipeEnabled = true;
        Assert.AreEqual(SwipeAxes.Horizontal, DrawingGestures.GetSwipeAxes(carousel));
        var start = carousel.SelectedIndex;

        carousel.RaiseGesture(new SwipeGestureEventArgs(new Point(-30, 0), SwipeDirection.Left));
        Assert.IsTrue(carousel.IsSwiping);
        carousel.RaiseGesture(new SwipeGestureEventArgs(new Point(-30, 2), SwipeDirection.Left));
        carousel.RaiseSwipeGestureEnded();
        Assert.IsFalse(carousel.IsSwiping);
        Assert.AreEqual(start + 1, carousel.SelectedIndex, "A 60 px leftward swipe (> 15% of 300) moves to the next item.");

        carousel.RaiseGesture(new SwipeGestureEventArgs(new Point(-10, 0), SwipeDirection.Left)); carousel.RaiseSwipeGestureEnded();
        Assert.AreEqual(start + 1, carousel.SelectedIndex, "A short swipe changes nothing.");
        carousel.RaiseGesture(new SwipeGestureEventArgs(new Point(80, 0), SwipeDirection.Right)); carousel.RaiseSwipeGestureEnded();
        Assert.AreEqual(start, carousel.SelectedIndex, "A rightward swipe goes back.");

        carousel.Orientation = Orientation.Vertical;
        Assert.AreEqual(SwipeAxes.Vertical, DrawingGestures.GetSwipeAxes(carousel));
        carousel.IsSwipeEnabled = false;
        Assert.AreEqual(SwipeAxes.None, DrawingGestures.GetSwipeAxes(carousel));
    }
}
