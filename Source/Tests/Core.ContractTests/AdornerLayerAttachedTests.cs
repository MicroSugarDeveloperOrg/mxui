using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard AdornerLayer.Adorner / IsClipEnabled attached properties and the scene's adorner layer.</summary>
[TestClass]
public sealed class AdornerLayerAttachedTests
{
    private static (DrawingScene Scene, DrawingStack Stack, DrawingButton Target) Mount()
    {
        var scene = new DrawingScene(null);
        var target = new DrawingButton { Width = 80, Height = 30, Margin = new Thickness(20, 40, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var stack = new DrawingStack(); stack.Children.Add(target);
        scene.Content = stack; Layout(scene); scene.OnLoaded();
        return (scene, stack, target);
    }
    private static void Layout(DrawingScene scene) { scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.HitTest(new Point(1, 1)); }
    private static DrawingAdornerLayer? SceneLayer(DrawingScene scene) => scene.Children.OfType<DrawingAdornerLayer>().SingleOrDefault();

    [TestMethod]
    public void SceneWithoutAttachedAdornersHasNoLayer()
    {
        var (scene, _, target) = Mount();
        using (scene)
        {
            Assert.IsNull(SceneLayer(scene));
            Assert.IsNull(DrawingAdornerLayer.GetAdornerLayer(target));
        }
    }

    [TestMethod]
    public void DeclaredAdornerFollowsTheElementAndInheritsItsDataContext()
    {
        var (scene, stack, target) = Mount();
        using (scene)
        {
            using var content = new DrawingTextBlock { Text = "badge" };
            target.DataContext = "model";
            DrawingAdornerLayer.SetAdorner(target, content);
            Layout(scene);
            var layer = SceneLayer(scene);
            Assert.IsNotNull(layer, "The scene layer is created on first use.");
            Assert.AreSame(layer, DrawingAdornerLayer.GetAdornerLayer(target));
            var adorner = layer.GetAdorners(target).Single();
            Assert.AreSame(content, ((DrawingDecorator)adorner).Child);
            Assert.AreEqual("model", content.DataContext, "Inherited from the adorned element, not the layer.");
            Assert.IsTrue(content.IsVisible);

            // Leaving the tree removes it; the application's element survives and comes back with the element.
            stack.Children.Remove(target);
            Assert.AreEqual(0, layer.GetAdorners(target).Count);
            Assert.IsTrue(adorner.IsDisposed, "The framework wrapper is released.");
            Assert.IsFalse(content.IsDisposed); Assert.IsNull(content.VisualParent);
            stack.Children.Add(target); Layout(scene);
            Assert.AreSame(content, ((DrawingDecorator)layer.GetAdorners(target).Single()).Child);

            // Replacing or clearing the value withdraws the previous adorner.
            using var replacement = new DrawingAdorner();
            DrawingAdornerLayer.SetAdorner(target, replacement);
            Assert.AreSame(replacement, layer.GetAdorners(target).Single());
            Assert.AreSame(target, replacement.AdornedElement);
            Assert.IsNull(content.VisualParent);
            DrawingAdornerLayer.SetAdorner(target, null);
            Assert.AreEqual(0, layer.GetAdorners(target).Count);
            Assert.IsFalse(replacement.IsDisposed, "An application DrawingAdorner is never disposed here.");
            stack.Children.Remove(target); target.Dispose();
        }
    }

    [TestMethod]
    public void AdornerDeclaredBeforeMountingAppearsWhenTheElementJoinsTheScene()
    {
        using var scene = new DrawingScene(null);
        var target = new DrawingButton { Width = 50, Height = 20 };
        using var content = new DrawingTextBlock { Text = "early" };
        DrawingAdornerLayer.SetAdorner(target, content); // as XAML does, before the page is shown
        Assert.IsNull(content.VisualParent);
        scene.Content = target; Layout(scene); scene.OnLoaded(); Layout(scene);
        Assert.AreEqual(1, SceneLayer(scene)!.GetAdorners(target).Count);
        scene.Content = null;
        Assert.IsNull(content.VisualParent);
        target.Dispose();
    }

    [TestMethod]
    public void NearestDecoratorWinsOverTheSceneLayer()
    {
        using var scene = new DrawingScene(null);
        using var scope = new DrawingAdornerDecorator();
        var target = new DrawingButton { Width = 50, Height = 20 };
        scope.Child = target; scene.Content = scope; Layout(scene); scene.OnLoaded();
        using var content = new DrawingTextBlock { Text = "x" };
        DrawingAdornerLayer.SetAdorner(target, content);
        Assert.AreEqual(1, scope.AdornerLayer.GetAdorners(target).Count);
        Assert.IsNull(SceneLayer(scene));
        DrawingAdornerLayer.SetAdorner(target, null); scope.Child = null; target.Dispose();
    }

    [TestMethod]
    public void AdornerContentIsHitButItsWrapperIsNot()
    {
        var (scene, _, target) = Mount();
        using (scene)
        {
            using var handle = new DrawingButton { Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            DrawingAdornerLayer.SetAdorner(target, handle);
            Layout(scene);
            Assert.AreSame(handle, scene.HitTest(new Point(25, 45)), "The adorner's own control receives input.");
            Assert.AreSame(target, scene.HitTest(new Point(80, 60)), "Empty adorner space falls through to the element.");
            DrawingAdornerLayer.SetAdorner(target, null);
        }
    }

    [TestMethod]
    public void IsClipEnabledClipsToTheElementsClippingAncestors()
    {
        using var scene = new DrawingScene(null);
        var viewport = new DrawingBorder { Width = 100, Height = 50, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var target = new DrawingButton { Width = 60, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        viewport.Child = target; scene.Content = viewport; Layout(scene); scene.OnLoaded();
        using var adorner = new DrawingAdorner();
        DrawingAdornerLayer.SetAdorner(target, adorner);
        Layout(scene);
        var slot = (DrawingElement)adorner.VisualParent!;
        Assert.IsNull(slot.Clip, "Off by default: the layer keeps its previous behavior.");

        DrawingAdornerLayer.SetIsClipEnabled(adorner, true); Layout(scene);
        Assert.IsNotNull(slot.Clip);
        Assert.IsTrue(slot.ContainsClipPoint(new Point(95, 45)) && !slot.ContainsClipPoint(new Point(105, 10)), "Clipped to the 100x50 viewport.");

        target.Margin = new Thickness(0, 200, 0, 0); Layout(scene); // moved out of the viewport
        Assert.IsFalse(slot.ContainsClipPoint(new Point(5, 5)), "Nothing over the element can show or be hit.");
        Assert.IsTrue(slot.ContainsClipPoint(new Point(5, -195)), "The clip stays in the viewport's place.");
        DrawingAdornerLayer.SetIsClipEnabled(adorner, false); target.Margin = default; Layout(scene);
        Assert.IsNull(slot.Clip); Assert.IsTrue(slot.IsVisible);
        DrawingAdornerLayer.SetAdorner(target, null);
    }
}
