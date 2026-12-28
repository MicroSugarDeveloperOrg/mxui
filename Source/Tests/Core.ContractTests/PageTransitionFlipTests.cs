using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Rotate3DTransition (as Flip / FlipVertical) and CompositePageTransition.</summary>
[TestClass]
public sealed class PageTransitionFlipTests
{
    private static string Compile(string transition)
    {
        var result = TemplatePartAliasContractTests.Compile($"""
            <DrawingTransitionContentControl xmlns="urn:mxui:drawing">
              <DrawingTransitionContentControl.PageTransition>{transition}</DrawingTransitionContentControl.PageTransition>
            </DrawingTransitionContentControl>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        return result.Generated;
    }

    [TestMethod]
    public void Rotate3DCompilesToAFlipOnItsAxis()
    {
        StringAssert.Contains(Compile("""<Rotate3DTransition Duration="0:0:0.3" />"""), "DrawingPageTransition.Flip");
        StringAssert.Contains(Compile("""<Rotate3DTransition Orientation="Vertical" Depth="500" />"""), "DrawingPageTransition.FlipVertical");
    }

    [TestMethod]
    public void CompositeOfFadeAndSlideIsASlide()
    {
        StringAssert.Contains(Compile("""<CompositePageTransition><CompositePageTransition.PageTransitions><CrossFade /><PageSlide Orientation="Vertical" /></CompositePageTransition.PageTransitions></CompositePageTransition>"""),
            "DrawingPageTransition.Slide");
    }

    [TestMethod]
    public void FlipValuesAreAccepted()
    {
        var control = new DrawingTransitionContentControl { PageTransition = DrawingPageTransition.FlipVertical };
        Assert.AreEqual(DrawingPageTransition.FlipVertical, control.PageTransition);
    }
}
