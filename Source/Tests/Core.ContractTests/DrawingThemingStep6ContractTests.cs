using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Pagination HideOnSinglePage and carousel slide transitions are core behavior, usable by any theme.</summary>
[TestClass]
public class DrawingThemingStep6ContractTests
{
    [TestMethod]
    public void PaginationHidesItselfOnASinglePageWithoutATheme()
    {
        using var pager = new DrawingPagination { TotalItems = 5, PageSize = 10 };
        Assert.IsTrue(pager.IsVisible);
        pager.HideOnSinglePage = true;
        Assert.IsFalse(pager.IsVisible, "One page: hidden.");
        pager.TotalItems = 50;
        Assert.IsTrue(pager.IsVisible, "More pages: shown again.");
        pager.TotalItems = 3;
        Assert.IsFalse(pager.IsVisible);
        pager.IsVisible = true;
        Assert.IsTrue(pager.IsVisible, "An explicit IsVisible wins.");
        Assert.AreSame(DrawingPagination.HideOnSinglePageProperty, PaginationAssist.HideOnSinglePageProperty);
    }

    [TestMethod]
    public void CarouselTransitionIsCoreAndTheThemeHostsTheCoreViewport()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); scene.OnLoaded();
        using var carousel = new DrawingCarousel { ItemsSource = new[] { "A", "B", "C" }, Width = 300, Height = 160 };
        CarouselAssist.SetEffect(carousel, CarouselEffect.Fade); CarouselAssist.SetDuration(carousel, TimeSpan.FromMilliseconds(200));
        Assert.AreEqual(CarouselEffect.Fade, carousel.TransitionEffect, "CarouselAssist.Effect is the core property.");
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), carousel.TransitionDuration);
        scene.Children.Add(carousel); carousel.Arrange(new Rect(0, 0, 300, 160)); carousel.UpdateLayout();
        var viewport = DrawingChromeRegressionTests.Descendants(carousel).OfType<DrawingCarouselViewport>().Single();
        Assert.AreEqual(CarouselEffect.Fade, viewport.Effect, "The theme binds the core viewport to TransitionEffect.");
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), viewport.Duration);
        scene.Children.Remove(carousel);
    }
}
