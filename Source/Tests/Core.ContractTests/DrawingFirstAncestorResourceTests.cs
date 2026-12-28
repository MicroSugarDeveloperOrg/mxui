using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFirstAncestorResourceTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FirstAncestorEntryUpdatesAttachedResourceConsumer(bool styleReference)
    {
        using var scene = new DrawingScene(null);
        using var scope = new DrawingPanel();
        using var container = new DrawingPanel();
        using var button = new DrawingButton { Theme = null };
        scene.Resources["caption"] = "outer";
        scene.Children.Add(scope);
        scope.Children.Add(container);
        container.Children.Add(button);

        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [
                new DrawingStyleSetter(DrawingButton.ContentProperty, new DrawingStyleResourceReference("caption"))])]);
        using var lease = styleReference ? sheet.Attach(button) : null;
        if (!styleReference)
            button.SetDynamicResource(DrawingButton.ContentProperty, "caption");

        Assert.AreEqual("outer", button.Content);
        scope.Resources["caption"] = "local";
        Assert.AreEqual("local", button.Content);
        scope.Resources["caption"] = "updated";
        Assert.AreEqual("updated", button.Content);
        scope.Resources.Remove("caption");
        Assert.AreEqual("outer", button.Content);
    }

    [TestMethod]
    public void FirstAncestorEntryReplacesImplicitThemeOfAttachedDescendant()
    {
        using var scene = new DrawingScene(null);
        using var scope = new DrawingPanel();
        using var container = new DrawingPanel();
        using var button = new DrawingButton();
        static DrawingControlTheme Theme(Brush background) => new(typeof(DrawingButton),
            new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingElement.BackgroundProperty, background)])]));

        scene.Resources[typeof(DrawingButton)] = Theme(Brushes.Blue);
        scene.Children.Add(scope);
        scope.Children.Add(container);
        container.Children.Add(button);
        Assert.AreEqual(Brushes.Blue, button.Background);
        scope.Resources[typeof(DrawingButton)] = Theme(Brushes.Red);
        Assert.AreEqual(Brushes.Red, button.Background);
        scope.Resources.Remove(typeof(DrawingButton));
        Assert.AreEqual(Brushes.Blue, button.Background);
    }
}
