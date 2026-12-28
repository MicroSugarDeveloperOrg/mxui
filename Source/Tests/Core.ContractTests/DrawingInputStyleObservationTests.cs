using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingInputStyleObservationTests
{
    private sealed class ProbeControl : DrawingTemplatedControl { }
    private sealed class ActionCommand(Action execute) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void CommandCanObserveThePublicTemplateTreeBeforeReturning(bool keyboard)
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Theme = null, Width = 80, Height = 40 };
        using var probe = new ProbeControl();
        scene.Arrange(new Rect(0, 0, 400, 200));
        scene.Children.Add(button); button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(probe); probe.Arrange(new Rect(120, 0, 200, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var commands = 0;
        button.Command = new ActionCommand(() =>
        {
            commands++;
            probe.Theme = new DrawingControlTheme(typeof(ProbeControl),
                template: new DrawingControlTemplate(_ => new DrawingBorder { Theme = null }));
            // No TemplateRoot/property getter first: a public tree observation
            // inside third-party commands must not require a hidden flush call.
            Assert.AreEqual(1, probe.Children.Count);
        });
        if (keyboard) { scene.OnKeyDown(new(Key.Return)); scene.OnKeyUp(new(Key.Return)); }
        else
        {
            PointerEventArgs At(PointerPhase phase) => new(phase, PointerDeviceType.Mouse)
                { X = 20, Y = 20, PointerId = 1, Button = MouseButton.Left };
            scene.OnPointerPressed(At(PointerPhase.Pressed)); scene.OnPointerReleased(At(PointerPhase.Released));
        }
        Assert.AreEqual(1, commands); Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }
}
