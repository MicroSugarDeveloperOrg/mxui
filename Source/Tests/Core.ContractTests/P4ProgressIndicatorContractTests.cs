using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 structural parts: ProgressBar PART_Indicator sized to the progress fraction of its container.</summary>
[TestClass]
public class P4ProgressIndicatorContractTests
{
    [TestMethod]
    public void IndicatorFollowsValueAndIndeterminatePhase()
    {
        using var scene = new DrawingScene();
        DrawingBorder? indicator = null;
        using var bar = new DrawingProgressBar
        {
            Minimum = 0, Maximum = 100, Value = 40,
            Template = new DrawingControlTemplate(_ =>
            {
                var track = new DrawingGrid();
                track.Children.Add(indicator = new DrawingBorder { HorizontalAlignment = HorizontalAlignment.Left });
                return track;
            }, names => names.RegisterName("PART_Indicator", indicator!))
        };
        scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 400, 100)); bar.Arrange(new Rect(0, 0, 200, 10));
        scene.OnLoaded(); scene.UpdateLayout();
        Assert.IsNotNull(indicator);
        Assert.AreEqual(80, indicator.Width, 0.01, "40% of a 200-wide track.");
        bar.Value = 75; scene.UpdateLayout();
        Assert.AreEqual(150, indicator.Width, 0.01);
        bar.IsIndeterminate = true;
        Assert.AreEqual(60, indicator.Width, 0.01, "Indeterminate: a 30% segment.");
        Assert.AreEqual(-60, indicator.RenderTransform.OffsetX, 0.01, "Phase 0 starts just before the track.");
        bar.IsIndeterminate = false;
        Assert.AreEqual(150, indicator.Width, 0.01);
        Assert.IsTrue(indicator.RenderTransform.IsIdentity);
    }
}
