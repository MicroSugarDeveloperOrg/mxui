using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TemplatedControlBackgroundSizingTests
{
    [TestMethod]
    [DataRow(BackgroundSizing.OuterBorderEdge, 3, true)]
    [DataRow(BackgroundSizing.InnerBorderEdge, 7, false)]
    [DataRow(BackgroundSizing.CenterBorder, 7, true)]
    public void SelfPaintedBackgroundUsesTheBorderInset(BackgroundSizing sizing, int at, bool filled)
    {
        using var control = new DrawingTemplatedControl { Background = new SolidColorBrush(Colors.Red), BorderThickness = 10,
            BorderBrush = new SolidColorBrush(Colors.Transparent), BackgroundSizing = sizing };
        control.Arrange(new Rect(0, 0, 40, 40));
        var alpha = TestSnapshots.Capture(40, 40, ctx => control.Draw(ctx)).CopyRgba32Pixels()[(at * 40 + at) * 4 + 3];
        Assert.AreEqual(filled, alpha > 200, $"{sizing} at {at}: alpha {alpha}");
    }

    [TestMethod]
    public void AntTemplatesForwardItToTheirChrome()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Content = "button", BackgroundSizing = BackgroundSizing.InnerBorderEdge };
        using var content = new DrawingContentControl { Content = "content", BackgroundSizing = BackgroundSizing.CenterBorder };
        scene.Children.Add(button); scene.Children.Add(content);
        using var styles = AntDesignStyles.Attach(scene);
        Assert.AreEqual(BackgroundSizing.InnerBorderEdge, button.TemplateNameScope!.Get<DrawingBorder>("PART_Container").BackgroundSizing);
        Assert.IsTrue(Chrome(content).Any(presenter => presenter.BackgroundSizing == BackgroundSizing.CenterBorder));
        button.BackgroundSizing = BackgroundSizing.CenterBorder;
        Assert.AreEqual(BackgroundSizing.CenterBorder, button.TemplateNameScope!.Get<DrawingBorder>("PART_Container").BackgroundSizing);
    }

    [TestMethod]
    public void BorderAndContentPresenterShareOneProperty()
    {
        var boxShadowProperty = DrawingContentPresenter.BoxShadowProperty;
        var backgroundSizingProperty = DrawingContentPresenter.BackgroundSizingProperty;
        Assert.AreSame(boxShadowProperty, DrawingBorder.BoxShadowProperty);
        Assert.AreSame(backgroundSizingProperty, DrawingBorder.BackgroundSizingProperty);
        using var border = new DrawingBorder { BackgroundSizing = BackgroundSizing.InnerBorderEdge };
        Assert.AreEqual(BackgroundSizing.InnerBorderEdge, ((DrawingContentPresenter)border).GetValue(backgroundSizingProperty));
    }

    private static IEnumerable<DrawingContentPresenter> Chrome(DrawingTemplatedControl control)
    {
        var pending = new Stack<IDrawingElement>();
        if (control.TemplateRoot is { } root) pending.Push(root);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (element is DrawingContentPresenter presenter) yield return presenter;
            if (element is IDrawingContainer container) foreach (var child in container.Children) pending.Push(child);
        }
    }
}
