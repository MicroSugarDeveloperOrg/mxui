using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard DragDrop.AllowDrop with an MVVM drop command.</summary>
[TestClass]
public sealed class DragDropAttachedTests
{
    private static readonly DataTransferPackage Text = new(new[] { new KeyValuePair<string, byte[]>("text/plain", "hi"u8.ToArray()) });

    [TestMethod]
    public void AllowDropWithACommandReceivesTheDropAtItsLocalPosition()
    {
        using var scene = new DrawingScene(null);
        var zone = new DrawingPanel { Background = new SolidColorBrush(Colors.White) }; scene.Children.Add(zone);
        var child = new DrawingButton { Theme = null, Background = new SolidColorBrush(Colors.Gray) }; zone.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 400, 300)); zone.Arrange(new Rect(100, 50, 200, 100)); child.Arrange(new Rect(0, 0, 50, 30));
        _ = scene.HitTest(Point.Zero); // complete layout before hit testing
        DrawingDropRequest? received = null; var accept = true;
        DrawingDragDrop.SetDropCommand(zone, new Command<DrawingDropRequest>(request => received = request, _ => accept));
        Assert.IsFalse(scene.CanDropData(Text, new Point(120, 70)), "AllowDrop is required.");
        DrawingDragDrop.SetAllowDrop(zone, true);
        Assert.IsTrue(scene.CanDropData(Text, new Point(120, 70)), "A drop on a child reaches the zone (AllowDrop inherits).");
        Assert.IsTrue(scene.DropData(Text, new Point(120, 70)));
        Assert.AreSame(Text, received!.Data);
        Assert.AreEqual(new Point(20, 20), received.Position, "Local to the zone.");
        accept = false;
        Assert.IsFalse(scene.CanDropData(Text, new Point(120, 70)), "CanExecute decides acceptance.");
    }

    private static DragEventArgs Drag(double x, double y) => new(new DragData { Data = Text }, x, y, modifiers: ModifierKeys.Ctrl);

    [TestMethod]
    public void DrawnElementsGetRoutedDragEvents()
    {
        using var scene = new DrawingScene(null); var host = (IDrawingDragHost)scene;
        var outer = new DrawingPanel { Background = Brushes.White }; var inner = new DrawingPanel { Background = Brushes.Gray }; var plain = new DrawingPanel { Background = Brushes.Blue };
        scene.Children.Add(outer); outer.Children.Add(inner); scene.Children.Add(plain);
        scene.Arrange(new Rect(0, 0, 400, 300)); outer.Arrange(new Rect(100, 50, 200, 100)); inner.Arrange(new Rect(10, 10, 50, 30)); plain.Arrange(new Rect(0, 200, 50, 50)); _ = scene.HitTest(Point.Zero);
        DrawingDragDrop.SetAllowDrop(outer, true); var log = new List<string>(); var handle = false;
        foreach (var (name, routed) in new[] { ("enter", DrawingDragRoutedEvents.DragEnter), ("over", DrawingDragRoutedEvents.DragOver), ("leave", DrawingDragRoutedEvents.DragLeave), ("drop", DrawingDragRoutedEvents.Drop) })
        {
            DrawingTree.AddHandler(outer, routed, (_, e) => log.Add("tunnel " + name), DrawingRoutingStrategy.Tunnel);
            DrawingTree.AddHandler(inner, routed, (_, e) => { log.Add("inner " + name); e.Handled = handle; e.Effect = DragEffect.Move; Assert.AreEqual(ModifierKeys.Ctrl, e.Modifiers); Assert.AreEqual(new Point(5, 6), e.GetPosition(inner)); });
            DrawingTree.AddHandler(outer, routed, (_, e) => log.Add("outer " + name));
        }
        var drag = Drag(115, 66); host.RouteDrag(DragPhase.Enter, drag); Assert.AreEqual(DragEffect.Move, drag.Effect); Assert.IsFalse(drag.Handled);
        CollectionAssert.AreEqual(new[] { "tunnel enter", "inner enter", "outer enter" }, log); log.Clear(); handle = true;
        host.RouteDrag(DragPhase.Over, drag = Drag(115, 66)); Assert.IsTrue(drag.Handled); CollectionAssert.AreEqual(new[] { "tunnel over", "inner over" }, log); log.Clear();
        host.RouteDrag(DragPhase.Drop, drag = Drag(115, 66)); CollectionAssert.AreEqual(new[] { "tunnel drop", "inner drop" }, log); log.Clear();
        host.RouteDrag(DragPhase.Leave, Drag(115, 66)); Assert.AreEqual(0, log.Count, "A drop ends the drag without a leave.");
        host.RouteDrag(DragPhase.Over, drag = Drag(10, 210)); Assert.AreEqual(0, log.Count, "AllowDrop is required."); Assert.IsTrue(drag.HasNoTarget);
    }

    [TestMethod]
    public void AControlThatTakesTheDataHandlesTheDropBeforeItsParents()
    {
        using var scene = new DrawingScene(null); var host = (IDrawingDragHost)scene;
        var outer = new DrawingPanel { Background = Brushes.White }; var box = new DrawingTextBox(); scene.Children.Add(outer); outer.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 400, 300)); outer.Arrange(new Rect(0, 0, 200, 100)); box.Arrange(new Rect(10, 10, 100, 30)); scene.OnLoaded(); _ = scene.HitTest(Point.Zero);
        DrawingDragDrop.SetAllowDrop(outer, true); var outside = 0; var block = false;
        DrawingTree.AddHandler(outer, DrawingDragRoutedEvents.Drop, (_, _) => outside++);
        DrawingTree.AddHandler(outer, DrawingDragRoutedEvents.Drop, (_, e) => e.Handled = block, DrawingRoutingStrategy.Tunnel);
        var drop = Drag(20, 20); host.RouteDrag(DragPhase.Drop, drop); Assert.AreEqual("hi", box.Text); Assert.AreEqual(DragEffect.Copy, drop.Effect); Assert.IsTrue(drop.Handled); Assert.AreEqual(0, outside);
        block = true; host.RouteDrag(DragPhase.Drop, Drag(20, 20)); Assert.AreEqual("hi", box.Text, "The tunnel phase comes before the control.");
        block = false; host.RouteDrag(DragPhase.Drop, Drag(150, 80)); Assert.AreEqual(1, outside);
    }
}
