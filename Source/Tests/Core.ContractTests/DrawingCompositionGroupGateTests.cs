using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingCompositionGroupGateTests
{
    private static readonly IndependentDoubleAnimation[] Translation = [new(CompositionVisual.OffsetXProperty, 0, 20, TimeSpan.FromSeconds(1))];
    [TestMethod]
    [DataRow(IndependentCompositionExecution.PlatformClock)] [DataRow(IndependentCompositionExecution.DedicatedGpuThread)] [DataRow(IndependentCompositionExecution.UiThread)]
    public void TimingOnlyProductionContractAlwaysStaysShared(IndependentCompositionExecution execution)
    {
        var feature = new Feature(execution) { Groups = (IndependentCompositionGroupGuarantees)31 };
        Assert.AreEqual(IndependentCompositionRoute.Shared,
            IndependentCompositionSelection.SelectExactTranslationGroup(feature, feature, Translation).Route);
        Assert.AreEqual(0, feature.Creates);
        feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation;
        var route = IndependentCompositionSelection.SelectExactTranslationGroup(feature, feature, Translation).Route;
        Assert.AreEqual(execution == IndependentCompositionExecution.UiThread ? IndependentCompositionRoute.NativeUiThread : IndependentCompositionRoute.Independent, route);
        var scales = new[] { new IndependentDoubleAnimation(CompositionVisual.ScaleXProperty, .9, 1.1, TimeSpan.FromSeconds(1)) };
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTransformGroup(feature, feature, scales).Route);
        feature.Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform;
        Assert.AreEqual(route, IndependentCompositionSelection.SelectExactTransformGroup(feature, feature, scales).Route);
    }
    [TestMethod]
    [DataRow(IndependentCompositionExecution.PlatformClock)] [DataRow(IndependentCompositionExecution.DedicatedGpuThread)] [DataRow(IndependentCompositionExecution.UiThread)]
    public void UnreadyErroredOrInexactFeatureCannotStartAnExactGroup(IndependentCompositionExecution execution)
    {
        var feature = new Feature(execution) { Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform, IsReady = false };
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTranslationGroup(feature, feature, Translation).Route);
        feature.IsReady = true; feature.RenderError = new InvalidOperationException("initialization failed");
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTranslationGroup(feature, feature, Translation).Route);
        feature.RenderError = null;
        var nonlinear = new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 20, TimeSpan.FromSeconds(1), CompositionEasing.EaseOut) };
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTranslationGroup(feature, feature, nonlinear).Route);
        Assert.AreEqual(0, feature.Creates);
    }
    private sealed class Feature(IndependentCompositionExecution execution) : IRenderSurfaceIndependentCompositionFeature,
        IRenderSurfaceNativeCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature
    {
        internal int Creates; internal IndependentCompositionGroupGuarantees Groups;
        public string Backend => "capability gate fixture";
        public IndependentCompositionGroupGuarantees GroupGuarantees => Groups;
        public IndependentCompositionCapabilities IndependentCapabilities => new(execution);
        public bool IsReady { get; set; } = true;
        public Exception? RenderError { get; set; }
        public long PresentedFrames => 0;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) { Creates++; throw new InvalidOperationException("Selection must not allocate."); }
    }
}
