namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: converted Carousel page transitions (CrossFade / PageSlide / none) compile.</summary>
[TestClass]
public class P4CarouselTransitionContractTests
{
    [TestMethod]
    public void ConvertedCarouselTransitionsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing">
              <DrawingCarousel TransitionEffect="Fade" TransitionDuration="0:0:0.25" />
              <DrawingCarousel TransitionEffect="Scroll" TransitionDuration="0:0:0.4" />
              <DrawingCarousel TransitionDuration="0:0:0" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
