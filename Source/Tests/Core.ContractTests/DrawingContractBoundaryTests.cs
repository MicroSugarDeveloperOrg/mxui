using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingContractBoundaryTests
{
    [TestMethod]
    public void DrawingContractsBelongToCoreWithoutImplementationDependencies()
    {
        var core = typeof(IView).Assembly;
        foreach (var type in new[] { typeof(IDrawingElement), typeof(IDrawingContainer),
            typeof(IDrawingControl), typeof(IDrawingButton), typeof(IDrawingRoot),
            typeof(IDrawingElementCollection), typeof(IStyleable), typeof(IDrawingContext),
            typeof(IDrawingState), typeof(IDrawingPath), typeof(DrawingPathCommand), typeof(DrawingTransform) })
            Assert.AreSame(core, type.Assembly, type.FullName);
        Assert.IsFalse(core.GetReferencedAssemblies().Any(a => a.Name is "Mxui.Render" or "Mxui.DrawControls" or "Mxui.Controls"));
        Assert.IsFalse(typeof(IStyleable).IsAssignableFrom(typeof(IView)));
        Assert.IsFalse(typeof(IStyleable).IsAssignableFrom(typeof(IButton)));
        Assert.AreEqual(typeof(IDrawingElementCollection), typeof(IDrawingContainer).GetProperty("Children")!.PropertyType);
        Assert.AreNotSame(core, typeof(DrawingPath).Assembly);
        Assert.AreNotSame(core, typeof(DrawingButton).Assembly);
    }

    private sealed class ForeignPath(params DrawingPathCommand[] commands) : IDrawingPath
    {
        public IReadOnlyList<DrawingPathCommand> Commands => commands;
    }

    [TestMethod]
    public void ForeignPathIsValidatedAndCopiedWhileManagedPathIsReused()
    {
        var commands = new[] { new DrawingPathCommand(DrawingPathCommandKind.MoveTo, new Point(1, 2)),
            new DrawingPathCommand(DrawingPathCommandKind.LineTo, new Point(3, 4)) };
        var snapshot = DrawingPath.FromPath(new ForeignPath(commands));
        commands[1] = new(DrawingPathCommandKind.LineTo, new Point(9, 9));
        Assert.AreEqual(3d, snapshot.Commands[1].P1.X);
        Assert.AreSame(snapshot, DrawingPath.FromPath(snapshot));
        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingPath.FromPath(null!));
        Assert.ThrowsExactly<ArgumentException>(() => DrawingPath.FromPath(new ForeignPath(new DrawingPathCommand((DrawingPathCommandKind)99))));
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingPath.FromPath(new ForeignPath(new DrawingPathCommand(DrawingPathCommandKind.LineTo))));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingPath.FromPath(new ForeignPath(new DrawingPathCommand(DrawingPathCommandKind.MoveTo, new Point(double.NaN, 0)))));
    }
}
