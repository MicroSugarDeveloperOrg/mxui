using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 structural parts: template-configurable track parts (Thumb / DecreaseTrack / IncreaseTrack).</summary>
[TestClass]
public class P4RangePartsContractTests
{
    private static (DrawingScene Scene, DrawingRangePresenter Track) Mount(DrawingRangeBase control, Action<DrawingRangePresenter> parts, double width = 220, double height = 30)
    {
        DrawingRangePresenter? track = null;
        control.Template = new DrawingControlTemplate(_ => { track = new DrawingRangePresenter { ThumbDiameter = 20 }; parts(track); return track; },
            names => names.RegisterName("PART_Track", names.Root));
        var scene = new DrawingScene();
        scene.Children.Add(control); scene.Arrange(new Rect(0, 0, 400, 200)); control.Arrange(new Rect(0, 0, width, height));
        scene.OnLoaded(); scene.UpdateLayout();
        return (scene, track!);
    }

    [TestMethod]
    public void SliderPartsFollowTheValue()
    {
        using var slider = new DrawingSlider { Minimum = 0, Maximum = 100, Value = 25 };
        var thumb = new DrawingBorder { Width = 20, Height = 20 }; var filled = new DrawingBorder(); var rest = new DrawingBorder();
        var (scene, track) = Mount(slider, t => { t.Thumb = thumb; t.DecreaseTrack = filled; t.IncreaseTrack = rest; });
        using (scene)
        {
            // Track 220 wide, thumb inset 10: the value 25 sits at 10 + 0.25 · 200 = 60.
            Assert.AreEqual(50, thumb.LayoutRect.X, 0.01); Assert.AreEqual(20, thumb.LayoutRect.Width, 0.01);
            Assert.AreEqual(10, filled.LayoutRect.X, 0.01); Assert.AreEqual(50, filled.LayoutRect.Width, 0.01);
            Assert.AreEqual(60, rest.LayoutRect.X, 0.01); Assert.AreEqual(150, rest.LayoutRect.Width, 0.01);
            slider.Value = 75; scene.UpdateLayout();
            Assert.AreEqual(150, thumb.LayoutRect.X, 0.01, "A value change re-arranges the parts.");
            Assert.AreEqual(160, rest.LayoutRect.X, 0.01);
            Assert.AreNotSame(thumb, scene.HitTest(new Point(160, 15)), "Parts are visual; the slider keeps the input.");
            track.Thumb = null; scene.UpdateLayout();
            Assert.IsNull(thumb.VisualParent, "Clearing a slot removes its element.");
        }
    }

    [TestMethod]
    public void RangeSliderPlacesBothThumbsAndTheSelectedRange()
    {
        using var slider = new DrawingSlider { Minimum = 0, Maximum = 100, IsRangeEnabled = true, Value = 20, UpperValue = 70 };
        var lower = new DrawingBorder { Width = 16, Height = 16 }; var upper = new DrawingBorder { Width = 16, Height = 16 }; var selected = new DrawingBorder();
        var (scene, _) = Mount(slider, t => { t.Thumb = lower; t.UpperThumb = upper; t.DecreaseTrack = selected; });
        using (scene)
        {
            Assert.AreEqual(10 + 40 - 8, lower.LayoutRect.X, 0.01);
            Assert.AreEqual(10 + 140 - 8, upper.LayoutRect.X, 0.01);
            Assert.AreEqual(50, selected.LayoutRect.X, 0.01); Assert.AreEqual(100, selected.LayoutRect.Width, 0.01);
        }
    }

    [TestMethod]
    public void ScrollBarPageRegionsSurroundTheThumb()
    {
        using var bar = new DrawingScrollBar { Minimum = 0, Maximum = 100, ViewportSize = 25, Value = 0 };
        var thumb = new DrawingBorder(); var before = new DrawingBorder(); var after = new DrawingBorder();
        var (scene, track) = Mount(bar, t => { t.Thumb = thumb; t.DecreaseTrack = before; t.IncreaseTrack = after; }, 200, 12);
        using (scene)
        {
            var length = track.ThumbDiameter;
            Assert.AreEqual(0, thumb.LayoutRect.X, 0.01); Assert.AreEqual(length, thumb.LayoutRect.Width, 0.01);
            Assert.AreEqual(0, before.LayoutRect.Width, 0.01);
            Assert.AreEqual(length, after.LayoutRect.X, 0.01); Assert.AreEqual(200 - length, after.LayoutRect.Width, 0.01);
            bar.Value = 100; scene.UpdateLayout();
            Assert.AreEqual(200 - length, thumb.LayoutRect.X, 0.01);
            Assert.AreEqual(200 - length, before.LayoutRect.Width, 0.01);
        }
    }

    [TestMethod]
    public void SwitchKnobElementFollowsTheCheckedState()
    {
        foreach (var presenter in new DrawingSwitchPresenter[] { new(), new MicroSugar.Mxui.DrawControls.Styles.AntDesignSwitchPresenter { IsReducedMotionPreferred = true } })
        {
            using var scene = new DrawingScene();
            var knob = new DrawingBorder();
            presenter.Knob = knob; presenter.Width = 44; presenter.Height = 22;
            scene.Children.Add(presenter); scene.Arrange(new Rect(0, 0, 200, 100)); presenter.Arrange(new Rect(0, 0, 44, 22));
            scene.OnLoaded(); scene.UpdateLayout();
            var inset = knob.LayoutRect.X;
            Assert.IsTrue(inset >= 0 && inset <= 4, presenter.GetType().Name);
            Assert.AreEqual(22 - inset * 2, knob.LayoutRect.Width, 0.01, "A knob without its own size takes the rail height.");
            presenter.IsChecked = true; scene.UpdateLayout();
            Assert.AreEqual(44 - knob.LayoutRect.Width - inset, knob.LayoutRect.X, 0.01, presenter.GetType().Name + ": on side.");
            Assert.AreSame(knob.VisualParent, presenter);
            presenter.Knob = null;
            Assert.IsNull(knob.VisualParent);
            presenter.Dispose();
        }
    }

    [TestMethod]
    public void TrackPartsCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingRangePresenter xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ThumbDiameter="18">
              <DrawingRangePresenter.DecreaseTrack><DrawingBorder Background="#1677ff" Height="4" /></DrawingRangePresenter.DecreaseTrack>
              <DrawingRangePresenter.IncreaseTrack><DrawingBorder Background="#d9d9d9" Height="4" /></DrawingRangePresenter.IncreaseTrack>
              <DrawingBorder Width="18" Height="18" CornerRadius="9" Background="White" />
            </DrawingRangePresenter>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void ConvertedTrackTemplateCompiles()
    {
        // Converter output for an inline standard slider template (Track with DecreaseButton / IncreaseButton and a Thumb):
        // hoisted into the page resources with a generated key and the owner type as TargetType.
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingStack.Resources>
                <ControlTemplate x:Key="ConvertedTemplate1" TargetType="DrawingSlider">
                  <DrawingGrid>
                    <DrawingRangePresenter x:Name="PART_Track">
                      <DrawingRangePresenter.DecreaseTrack><DrawingRepeatButton x:Name="PART_DecreaseButton" Background="Blue" /></DrawingRangePresenter.DecreaseTrack>
                      <DrawingRangePresenter.IncreaseTrack><DrawingRepeatButton x:Name="PART_IncreaseButton" Background="Gray" /></DrawingRangePresenter.IncreaseTrack>
                      <DrawingThumb Width="16" Height="16" />
                    </DrawingRangePresenter>
                  </DrawingGrid>
                </ControlTemplate>
              </DrawingStack.Resources>
              <DrawingSlider Minimum="0" Maximum="100" Value="30" Template="{StaticResource ConvertedTemplate1}" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
