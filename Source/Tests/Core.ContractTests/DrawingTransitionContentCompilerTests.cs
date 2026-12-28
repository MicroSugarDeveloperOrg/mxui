using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTransitionContentCompilerTests
{
    [TestMethod]
    [DataRow("FromRight")] [DataRow("FromLeft")] [DataRow("FromBottom")]
    public void SlideEdgesGenerateStaticXamlAndCssWithoutRuntimeDiscovery(string edge)
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile($"<DrawingTransitionContentControl xmlns=\"urn:mxui:drawing\" PageTransition=\"Slide\" SlideEffect=\"{edge}\" />");
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "DrawingSlideNavigationTransitionEffect." + edge);
        var css = BuiltInCompilerMetadataContractTests.Compile($"DrawingTransitionContentControl {{ page-transition: slide; slide-effect: {edge}; }}", extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
        StringAssert.Contains(css.Generated, "SlideEffectProperty");
        StringAssert.Contains(css.Generated, "DrawingSlideNavigationTransitionEffect." + edge);
    }

    [TestMethod]
    public void InvalidSlideEdgeIsRejectedAtBuildTime()
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile("<DrawingTransitionContentControl xmlns=\"urn:mxui:drawing\" SlideEffect=\"Unknown\" />");
        Assert.AreNotEqual(0, xaml.Code);
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingTransitionContentControl { slide-effect: unknown; }", extension: ".mxcss");
        Assert.AreNotEqual(0, css.Code);
    }

    [TestMethod]
    public void UnifiedSampleExposesAllProfilesBackPreviewSpeedAndSuppression()
    {
        using var page = new RenderSampleTransitionContent();
        page.LeftSlideMode.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingSlideNavigationTransitionEffect.FromLeft, page.PageHost.SlideEffect);
        var first = page.PageHost.Content; page.PreviewForward.OnClick();
        Assert.AreNotSame(first, page.PageHost.Content); Assert.IsFalse(page.PageHost.IsTransitionReversed);
        page.PreviewBack.OnClick(); Assert.AreSame(first, page.PageHost.Content); Assert.IsTrue(page.PageHost.IsTransitionReversed);
        page.BottomSlideMode.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingSlideNavigationTransitionEffect.FromBottom, page.PageHost.SlideEffect);
        page.DrillMode.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingPageTransition.Drill, page.PageHost.PageTransition);
        page.FadeMode.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingPageTransition.Fade, page.PageHost.PageTransition);
        page.SuppressMode.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingPageTransition.None, page.PageHost.PageTransition);
        page.EntranceMode.OnClick(); page.ReduceMotion.OnClick();
        page.RightSlideMode.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingPageTransition.None, page.PageHost.PageTransition);
        page.ReduceMotion.OnClick(); Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingPageTransition.Slide, page.PageHost.PageTransition);
        page.ChangeDuration.OnClick(); Assert.AreEqual(TimeSpan.FromMilliseconds(600), page.PageHost.TransitionDuration);
    }
    [TestMethod]
    public void XamlAndCssProduceStaticTypedContentAndTransitionProperties()
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTransitionContentControl xmlns="urn:mxui:drawing" PageTransition="Drill" TransitionDuration="00:00:00.250" IsTransitionReversed="True" Padding="12">
              <DrawingTextBlock Text="Shared page" />
            </DrawingTransitionContentControl>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "DrawingPageTransition.Drill");
        StringAssert.Contains(xaml.Generated, "node0.Content = node1");
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingTransitionContentControl { page-transition: slide; transition-duration: time-span(00:00:00.250); is-transition-reversed: true; padding: 12; }", extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors); StringAssert.Contains(css.Generated, "DrawingPageTransition.Slide");
        StringAssert.Contains(css.Generated, "TransitionDurationProperty");
        var invalid = BuiltInCompilerMetadataContractTests.Compile("DrawingTransitionContentControl { page-transition: unknown; }", extension: ".mxcss");
        Assert.AreNotEqual(0, invalid.Code);
    }
    [TestMethod]
    public void UnifiedGalleryIncludesFrameworkControlSample()
    {
        using var page = new RenderSampleTransitionContent(); Assert.IsNotNull(page.PageHost.Content);
        Assert.IsTrue(RenderSampleGalleryPage.Categories.Contains("导航 / TransitionContentControl"));
        page.Next.OnClick(); page.Previous.OnClick(); page.ReduceMotion.OnClick();
        Assert.AreEqual(MicroSugar.Mxui.DrawControls.DrawingPageTransition.None, page.PageHost.PageTransition);
    }
}
