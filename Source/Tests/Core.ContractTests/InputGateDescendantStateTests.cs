using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Controls whose IsInputEnabled depends on more than IsEnabled must tell their descendants (content and
/// template parts) when that changes, so the descendants' :disabled styles re-match.</summary>
[TestClass]
public sealed class InputGateDescendantStateTests
{
    private sealed class Host : IDisposable
    {
        public DrawingScene Scene { get; } = new(null);
        private readonly IDisposable _styles;
        public Host(IDrawingElement content)
        {
            _styles = AntDesignStyles.Attach(Scene);
            var stack = new DrawingStack(); stack.Children.Add(content); Scene.Content = stack; Scene.OnLoaded(); Layout();
        }
        public void Layout() { Scene.Measure(600, 400); Scene.Arrange(new Rect(0, 0, 600, 400)); Scene.UpdateLayout(); }
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); }
    }

    // Records published :disabled transitions of one control.
    private sealed class DisabledLog
    {
        public readonly List<bool> Changes = new();
        public DisabledLog(DrawingControl control)
            => ((IStyleable)control).StyleChanged += (_, e) => { if (e is DrawingStyleStateChange change && change.Changes("disabled")) Changes.Add(!change.Previous.Contains("disabled")); };
    }

    [TestMethod, DataRow("alert"), DataRow("tag")]
    public void ClosingRepublishesTheCloseButtonState(string kind)
    {
        DrawingControl owner = kind == "alert" ? new DrawingAlert { Header = "Title", IsClosable = true } : new DrawingTag { Content = "Tag", IsClosable = true };
        using var host = new Host(owner);
        var close = DrawingTemplatedControl.EnumerateGeneratedTree(owner).OfType<DrawingButton>().First();
        var log = new DisabledLog(close); host.Layout();
        if (owner is DrawingAlert alert) alert.IsClosed = true; else ((DrawingTag)owner).IsClosed = true;
        host.Layout();
        CollectionAssert.AreEqual(new[] { true }, log.Changes, "A closed " + kind + " disables its close button.");
    }

    [TestMethod]
    public void ClosingPopupRepublishesItsControlsInputState()
    {
        var button = new DrawingButton { Content = "Inside" };
        var anchor = new DrawingButton { Content = "Anchor" };
        using var host = new Host(anchor); host.Scene.AnimationsEnabled = true; host.Scene.IsReducedMotionPreferred = false;
        var box = new DrawingOverlayMessageBox { Title = "t", Content = button, Buttons = MessageBoxButtons.Ok };
        Assert.IsTrue(box.Show(anchor)); host.Layout();
        var log = new DisabledLog(button); host.Layout();
        box.Close(false); host.Layout();
        Assert.IsTrue(box.IsClosing, "The overlay animates its exit.");
        CollectionAssert.AreEqual(new[] { true }, log.Changes, "A closing popup is input-disabled; content it does not own by IsEnabled must still publish :disabled.");
    }

    [TestMethod]
    public void DisablingAStepRepublishesItsItemState()
    {
        var first = new DrawingStep { Title = "One" }; var second = new DrawingStep { Title = "Two" };
        var steps = new DrawingSteps { ItemsSource = new[] { first, second } };
        using var host = new Host(steps);
        var item = DrawingTemplatedControl.EnumerateGeneratedTree(steps).OfType<DrawingStepsItem>().First(i => ReferenceEquals(i.Item, second));
        var log = new DisabledLog(item); host.Layout();
        second.IsEnabled = false; host.Layout();
        CollectionAssert.AreEqual(new[] { true }, log.Changes);
    }
}
