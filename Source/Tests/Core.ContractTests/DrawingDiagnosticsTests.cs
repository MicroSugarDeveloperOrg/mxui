using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingDiagnosticsTests
{
    [TestMethod]
    public void AppliedStylesComeWithTheirScopeAndFollowTheControl()
    {
        using var canvas = new DrawingCanvas();
        using var button = new DrawingButton();
        canvas.Children.Add(button);
        Assert.IsEmpty(DrawingDiagnostics.GetAppliedStyles(button));

        var rule = new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)]);
        using (new DrawingStyleSheet(new[] { rule }).AttachScope(canvas))
        {
            Assert.IsEmpty(DrawingDiagnostics.GetAppliedStyles(button));
            button.StyleClasses.Add("active");
            var applied = DrawingDiagnostics.GetAppliedStyles(button);
            Assert.HasCount(1, applied);
            Assert.AreSame(rule, applied[0].Rule);
            Assert.AreSame(canvas, applied[0].Scope);
        }
        Assert.IsEmpty(DrawingDiagnostics.GetAppliedStyles(button));
    }

    [TestMethod]
    public void LookingAtLocalResourcesDoesNotCreateThem()
    {
        using var button = new DrawingButton();
        Assert.IsNull(DrawingDiagnostics.GetLocalResources(button));
        Assert.IsNull(DrawingDiagnostics.GetLocalResources(button));
        button.Resources["key"] = 1;
        Assert.AreSame(button.Resources, DrawingDiagnostics.GetLocalResources(button));
    }

    [TestMethod]
    public void DeliveriesFollowTheRouteAndAFailingObserverChangesNothing()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Width = 40, Height = 20 };
        scene.Children.Add(button);
        scene.Arrange(new Rect(0, 0, 100, 100));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(button.Focus());

        var steps = new List<DrawingRoutedEventDelivery>();
        void Fail(DrawingRoutedEventDelivery _) => throw new InvalidOperationException();
        DrawingDiagnostics.RoutedEventDelivered += Fail;
        DrawingDiagnostics.RoutedEventDelivered += steps.Add;
        try { scene.OnKeyDown(new(Key.A)); }
        finally
        {
            DrawingDiagnostics.RoutedEventDelivered -= steps.Add;
            DrawingDiagnostics.RoutedEventDelivered -= Fail;
        }
        Assert.IsTrue(steps.Any(step => ReferenceEquals(step.Origin, button) && ReferenceEquals(step.Current, button)));
        var count = steps.Count;
        scene.OnKeyDown(new(Key.B));
        Assert.AreEqual(count, steps.Count, "Nothing is recorded without an observer.");
    }
}
