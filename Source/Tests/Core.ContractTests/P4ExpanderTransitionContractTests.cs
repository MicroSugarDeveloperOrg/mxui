using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: Expander content transition (standard ContentTransition as TransitionEffect / TransitionDuration).</summary>
[TestClass]
public class P4ExpanderTransitionContractTests
{
    private static (DrawingScene Scene, IDisposable Styles, DrawingExpander Expander, DrawingElement Content) Create(ExpanderTransitionEffect effect, ExpandDirection direction = ExpandDirection.Down)
    {
        var scene = new DrawingScene(); var styles = AntDesignStyles.Attach(scene);
        var expander = new DrawingExpander { Header = "Details", Content = "Body text", TransitionEffect = effect, ExpandDirection = direction };
        scene.Children.Add(expander); scene.Arrange(new Rect(0, 0, 400, 300)); expander.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded(); scene.UpdateLayout();
        return (scene, styles, expander, expander.TemplateNameScope!.Get<DrawingElement>("PART_ContentPresenter"));
    }

    [TestMethod]
    public void NoneShowsTheContentInstantly()
    {
        var (scene, styles, expander, content) = Create(ExpanderTransitionEffect.None);
        using (scene) using (styles) using (expander)
        {
            expander.IsExpanded = true;
            Assert.AreNotEqual(ValueSource.Animation, content.GetValueSource(DrawingElement.OpacityProperty));
        }
    }

    [TestMethod]
    public void FadeAndSlideAnimateTheContentFromTheHeaderSide()
    {
        var (scene, styles, expander, content) = Create(ExpanderTransitionEffect.Slide);
        using (scene) using (styles) using (expander)
        {
            expander.IsExpanded = true;
            Assert.AreEqual(ValueSource.Animation, content.GetValueSource(DrawingElement.OpacityProperty));
            Assert.IsTrue(content.Opacity < 0.01, "It starts transparent.");
            Assert.IsTrue(content.RenderTransform.OffsetY < 0, "Expanding down, the content enters from above (the header side).");
            expander.IsExpanded = false;
            Assert.AreNotEqual(ValueSource.Animation, content.GetValueSource(DrawingElement.OpacityProperty), "Collapsing stops the transition.");
        }
        var (scene2, styles2, right, content2) = Create(ExpanderTransitionEffect.Slide, ExpandDirection.Right);
        using (scene2) using (styles2) using (right)
        {
            right.IsExpanded = true;
            Assert.IsTrue(content2.RenderTransform.OffsetX < 0, "Expanding right, the content enters from the left.");
        }
    }

    [TestMethod, DataRow(ExpandDirection.Down), DataRow(ExpandDirection.Left)]
    public void DefaultThemeRevealsAndHidesTheBodyOnTheExpansionAxis(ExpandDirection direction)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var expander = new DrawingExpander
        {
            Header = "Details",
            Content = new DrawingTextBox { Text = "Draft", Width = 160, Height = 36 },
            ExpandDirection = direction,
        };
        scene.Content = expander;
        scene.OnLoaded();
        void Layout()
        {
            scene.Measure(400, 300);
            scene.Arrange(new Rect(0, 0, 400, 300));
            scene.UpdateLayout();
        }

        Layout();
        var body = expander.TemplateNameScope!.Get<AntDesignExpanderBody>("PART_Body");
        double Extent() => direction == ExpandDirection.Left ? body.DesiredSize.Width : body.DesiredSize.Height;
        Assert.IsFalse(body.IsVisible);

        expander.IsExpanded = true;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Layout();
        var openingExtent = Extent();
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Layout();
        var fullExtent = Extent();
        Assert.IsTrue(openingExtent > 0 && openingExtent < fullExtent);

        expander.IsExpanded = false;
        Assert.IsFalse(body.IsInputEnabled);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Layout();
        Assert.IsTrue(body.IsVisible && Extent() > 0 && Extent() < fullExtent);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Layout();
        Assert.IsFalse(body.IsVisible);
        Assert.AreEqual(0d, Extent());

        scene.IsReducedMotionPreferred = true;
        expander.IsExpanded = true;
        Layout();
        Assert.AreEqual(fullExtent, Extent(), 0.01);
        expander.IsExpanded = false;
        Layout();
        Assert.IsFalse(body.IsVisible);
    }
}
