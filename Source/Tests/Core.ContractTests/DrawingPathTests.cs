using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPathTests
{
    [TestMethod]
    public void BuildCreatesImmutableIndependentSnapshots()
    {
        var builder = new DrawingPathBuilder();
        Assert.AreEqual(0, builder.Build().Commands.Count);
        var first = builder.MoveTo(1, 2).Build();
        var second = builder.CubicTo(3, 4, 5, 6, 7, 8).Close().Build();
        Assert.AreEqual(1, first.Commands.Count);
        Assert.AreEqual(3, second.Commands.Count);
        Assert.AreEqual(new Point(7, 8), second.Commands[1].P3);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<DrawingPathCommand>)first.Commands).Clear());
    }

    [TestMethod]
    public void FiguresMustStartWithMoveAndClosedFiguresCannotContinue()
    {
        var builder = new DrawingPathBuilder();
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.LineTo(1, 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.CubicTo(1, 1, 2, 2, 3, 3));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Close());
        builder.MoveTo(0, 0).Close();
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.LineTo(1, 1));
        builder.MoveTo(2, 2).LineTo(3, 3);
        Assert.AreEqual(4, builder.Build().Commands.Count);
    }

    [TestMethod]
    public void InvalidCoordinatesDoNotMutateBuilder()
    {
        var builder = new DrawingPathBuilder().MoveTo(0, 0);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.MoveTo(double.NaN, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.LineTo(0, double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.CubicTo(1, 2, 3, 4, double.NegativeInfinity, 6));
        Assert.AreEqual(1, builder.Build().Commands.Count);
        builder.LineTo(2, 2).Close();
        Assert.AreEqual(3, builder.Build().Commands.Count);
    }

    [TestMethod]
    public void QuadraticToStoresExactCubicEquivalentAndBounds()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).QuadraticTo(6, 12, 12, 0).Build();

        Assert.AreEqual(2, path.Commands.Count);
        var command = path.Commands[1];
        Assert.AreEqual(DrawingPathCommandKind.CubicTo, command.Kind);
        Assert.AreEqual(new Point(4, 8), command.P1);
        Assert.AreEqual(new Point(8, 8), command.P2);
        Assert.AreEqual(new Point(12, 0), command.P3);
        Assert.AreEqual(new Rect(0, 0, 12, 6), path.Bounds);
    }

    [TestMethod]
    public void QuadraticToMatchesManualCubicGeometryAndPreservesClosure()
    {
        var quadratic = new DrawingPathBuilder()
            .MoveTo(0, 0).QuadraticTo(6, 12, 12, 0).LineTo(12, 10).Close().Build();
        var cubic = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(4, 8, 8, 8, 12, 0).LineTo(12, 10).Close().Build();

        Assert.AreEqual(cubic.Commands.Count, quadratic.Commands.Count);
        for (var i = 0; i < cubic.Commands.Count; i++)
        {
            Assert.AreEqual(cubic.Commands[i].Kind, quadratic.Commands[i].Kind);
            Assert.AreEqual(cubic.Commands[i].P1, quadratic.Commands[i].P1);
            Assert.AreEqual(cubic.Commands[i].P2, quadratic.Commands[i].P2);
            Assert.AreEqual(cubic.Commands[i].P3, quadratic.Commands[i].P3);
        }
        Assert.AreEqual(cubic.Bounds, quadratic.Bounds);
        Assert.AreEqual(cubic.GetLength(0.01), quadratic.GetLength(0.01));
        foreach (var point in new[] { new Point(6, 3), new Point(6, 8), new Point(11, 2) })
            Assert.AreEqual(cubic.FillContains(point), quadratic.FillContains(point));
    }

    [TestMethod]
    public void QuadraticToValidatesStateAndCoordinatesWithoutMutatingBuilder()
    {
        var builder = new DrawingPathBuilder();
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.QuadraticTo(1, 2, 3, 4));
        builder.MoveTo(double.MaxValue, 0);
        var originalCommands = builder.Build().Commands.Count;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.QuadraticTo(double.NaN, 0, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.QuadraticTo(1, 1, double.PositiveInfinity, 0));
        Assert.AreEqual(originalCommands, builder.Build().Commands.Count);

        var extreme = builder.QuadraticTo(-double.MaxValue, double.MaxValue,
            double.MaxValue, -double.MaxValue).Close().Build();
        var curve = extreme.Commands[1];
        Assert.IsFalse(double.IsInfinity(curve.P1.X));
        Assert.IsFalse(double.IsInfinity(curve.P1.Y));
        Assert.IsFalse(double.IsInfinity(curve.P2.X));
        Assert.IsFalse(double.IsInfinity(curve.P2.Y));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.QuadraticTo(1, 2, 3, 4));
    }

    [TestMethod]
    public void ArcToConvertsPositiveAndNegativeQuarterCirclesToCubics()
    {
        var clockwise = new DrawingPathBuilder()
            .MoveTo(10, 0).ArcTo(0, 0, 10, 0, Math.PI / 2).Build();
        var counterClockwise = new DrawingPathBuilder()
            .MoveTo(10, 0).ArcTo(0, 0, 10, 0, -Math.PI / 2).Build();
        var factor = 40d / 3d * Math.Tan(Math.PI / 8);

        Assert.AreEqual(2, clockwise.Commands.Count);
        Assert.AreEqual(DrawingPathCommandKind.CubicTo, clockwise.Commands[1].Kind);
        Assert.AreEqual(10, clockwise.Commands[1].P1.X, 1e-12);
        Assert.AreEqual(factor, clockwise.Commands[1].P1.Y, 1e-12);
        Assert.AreEqual(factor, clockwise.Commands[1].P2.X, 1e-12);
        Assert.AreEqual(10, clockwise.Commands[1].P2.Y, 1e-12);
        Assert.AreEqual(new Point(0, 10), clockwise.Commands[1].P3);
        Assert.AreEqual(new Rect(0, 0, 10, 10), clockwise.Bounds);

        Assert.AreEqual(-factor, counterClockwise.Commands[1].P1.Y, 1e-12);
        Assert.AreEqual(new Point(0, -10), counterClockwise.Commands[1].P3);
        Assert.AreEqual(new Rect(0, -10, 10, 10), counterClockwise.Bounds);
    }

    [TestMethod]
    public void ArcToConnectsStartAndEllipticalArcAppliesRotation()
    {
        var connected = new DrawingPathBuilder()
            .MoveTo(0, 0).ArcTo(10, 0, 5, 0, Math.PI / 2).Build();
        Assert.AreEqual(3, connected.Commands.Count);
        Assert.AreEqual(DrawingPathCommandKind.LineTo, connected.Commands[1].Kind);
        Assert.AreEqual(new Point(15, 0), connected.Commands[1].P1);
        Assert.AreEqual(new Point(10, 5), connected.Commands[2].P3);

        var rotated = new DrawingPathBuilder()
            .MoveTo(0, 10)
            .EllipticalArcTo(0, 0, 10, 5, Math.PI / 2, 0, Math.PI / 2)
            .Build();
        Assert.AreEqual(2, rotated.Commands.Count);
        Assert.AreEqual(DrawingPathCommandKind.CubicTo, rotated.Commands[1].Kind);
        Assert.AreEqual(new Point(-5, 0), rotated.Commands[1].P3);
    }

    [TestMethod]
    public void ArcToSupportsFullCircleAndZeroSweepWithoutNewCommandKinds()
    {
        var circle = new DrawingPathBuilder()
            .MoveTo(10, 0).ArcTo(0, 0, 10, 0, Math.PI * 2).Close().Build();

        Assert.AreEqual(6, circle.Commands.Count);
        Assert.AreEqual(4, circle.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(DrawingPathCommandKind.Close, circle.Commands[^1].Kind);
        Assert.AreEqual(new Point(10, 0), circle.Commands[^2].P3);
        Assert.AreEqual(new Rect(-10, -10, 20, 20), circle.Bounds);
        Assert.IsTrue(circle.FillContains(new Point(0, 0), flatteningTolerance: 0.01));
        Assert.IsFalse(circle.FillContains(new Point(11, 0), flatteningTolerance: 0.01));

        var noOp = new DrawingPathBuilder().MoveTo(1, 2);
        Assert.AreSame(noOp, noOp.ArcTo(0, 0, 10, 0, 0));
        Assert.AreEqual(1, noOp.Build().Commands.Count);
    }

    [TestMethod]
    public void ArcToRejectsInvalidAndOverflowingGeometryWithoutPartialMutation()
    {
        var unopened = new DrawingPathBuilder();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            unopened.ArcTo(0, 0, 1, 0, Math.PI));

        var builder = new DrawingPathBuilder().MoveTo(0, 0);
        var count = builder.Build().Commands.Count;
        var radiusError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.ArcTo(0, 0, 0, 0, Math.PI));
        Assert.AreEqual("radius", radiusError.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.EllipticalArcTo(0, 0, 1, -1, 0, 0, Math.PI));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.ArcTo(0, 0, 1, double.NaN, Math.PI));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.ArcTo(0, 0, 1, 0, Math.PI * 2 + 0.001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.ArcTo(double.MaxValue, 0, double.MaxValue, 0, Math.PI / 2));
        Assert.AreEqual(count, builder.Build().Commands.Count);

        builder.LineTo(1, 1).Close();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            builder.ArcTo(0, 0, 1, 0, Math.PI));
    }

    [TestMethod]
    public void ShapeHelpersAddIndependentClosedRectangleAndEllipseFigures()
    {
        var builder = new DrawingPathBuilder()
            .MoveTo(-5, -5).LineTo(-4, -5)
            .AddRectangle(new Rect(0, 0, 10, 6));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.LineTo(1, 1));
        var rectangle = builder.Build();
        Assert.AreEqual(2, rectangle.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.MoveTo));
        Assert.AreEqual(1, rectangle.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.Close));
        Assert.IsTrue(rectangle.FillContains(new Point(5, 3)));
        Assert.IsFalse(rectangle.FillContains(new Point(11, 3)));

        var ellipse = new DrawingPathBuilder().AddEllipse(new Rect(2, 4, 12, 8)).Build();
        Assert.AreEqual(6, ellipse.Commands.Count);
        Assert.AreEqual(4, ellipse.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(new Rect(2, 4, 12, 8), ellipse.Bounds);
        Assert.IsTrue(ellipse.FillContains(new Point(8, 8), flatteningTolerance: 0.01));
        Assert.IsFalse(ellipse.FillContains(new Point(1.9, 8), flatteningTolerance: 0.01));
    }

    [TestMethod]
    public void RoundedRectangleScalesOversizedRadiiAndExcludesCorners()
    {
        var rounded = new DrawingPathBuilder()
            .AddRoundedRectangle(new Rect(0, 0, 10, 6), 8)
            .Build();

        Assert.AreEqual(new Point(3, 0), rounded.Commands[0].P1);
        Assert.AreEqual(new Point(7, 0), rounded.Commands[1].P1);
        Assert.AreEqual(4, rounded.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(new Rect(0, 0, 10, 6), rounded.Bounds);
        Assert.IsTrue(rounded.FillContains(new Point(5, 3), flatteningTolerance: 0.01));
        Assert.IsFalse(rounded.FillContains(new Point(0, 0), flatteningTolerance: 0.01));
        Assert.IsTrue(rounded.FillContains(new Point(5, 0), flatteningTolerance: 0.01));
    }

    [TestMethod]
    public void RoundedRectangleNormalizesNegativeAndZeroCornerRadii()
    {
        var bounds = new Rect(0, 0, 20, 10);
        var rectangle = new DrawingPathBuilder().AddRectangle(bounds).Build();
        var zeroRounded = new DrawingPathBuilder()
            .AddRoundedRectangle(bounds, CornerRadius.Zero).Build();
        Assert.AreEqual(rectangle.Commands.Count, zeroRounded.Commands.Count);
        for (var i = 0; i < rectangle.Commands.Count; i++)
        {
            Assert.AreEqual(rectangle.Commands[i].Kind, zeroRounded.Commands[i].Kind);
            Assert.AreEqual(rectangle.Commands[i].P1, zeroRounded.Commands[i].P1);
        }

        var mixed = new DrawingPathBuilder().AddRoundedRectangle(bounds,
            new CornerRadius(-2, 3, -4, 5)).Build();
        Assert.AreEqual(new Point(0, 0), mixed.Commands[0].P1);
        Assert.AreEqual(2, mixed.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(bounds, mixed.Bounds);
    }

    [TestMethod]
    public void ShapeHelpersRejectInvalidGeometryWithoutMutatingBuilder()
    {
        var builder = new DrawingPathBuilder().MoveTo(0, 0);
        var count = builder.Build().Commands.Count;
        var boundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.AddRectangle(new Rect(0, 0, 0, 10)));
        Assert.AreEqual("bounds", boundsError.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.AddEllipse(new Rect(0, 0, -1, 10)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.AddEllipse(new Rect(double.MaxValue, 0, double.MaxValue, 10)));
        var cornerRadiusError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.AddRoundedRectangle(new Rect(0, 0, 10, 10),
                new CornerRadius(double.NaN)));
        Assert.AreEqual("cornerRadius", cornerRadiusError.ParamName);
        var radiusError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            builder.AddRoundedRectangle(new Rect(0, 0, 10, 10), double.PositiveInfinity));
        Assert.AreEqual("radius", radiusError.ParamName);
        Assert.AreEqual(count, builder.Build().Commands.Count);
        builder.LineTo(1, 1);
    }

    [TestMethod]
    public void BoundsDistinguishEmptyAndDegeneratePaths()
    {
        Assert.IsNull(new DrawingPathBuilder().Build().Bounds);
        Assert.AreEqual(new Rect(4, 7, 0, 0),
            new DrawingPathBuilder().MoveTo(4, 7).Build().Bounds);
    }

    [TestMethod]
    public void BoundsCombineFiguresAndClosedEdges()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(8, 3).LineTo(12, -4).Close()
            .MoveTo(-5, 10).LineTo(2, 6)
            .Build();

        Assert.AreEqual(new Rect(-5, -4, 17, 14), path.Bounds);
    }

    [TestMethod]
    public void CubicBoundsUseCurveExtremaInsteadOfControlPointBox()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0)
            .CubicTo(0, 100, 100, 100, 100, 0)
            .Build();

        var bounds = path.Bounds!.Value;
        Assert.AreEqual(0d, bounds.X, 1e-10);
        Assert.AreEqual(0d, bounds.Y, 1e-10);
        Assert.AreEqual(100d, bounds.Width, 1e-10);
        Assert.AreEqual(75d, bounds.Height, 1e-10);
    }

    [TestMethod]
    public void CubicBoundsIncludeBothInteriorAxisExtrema()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0)
            .CubicTo(100, 120, -100, 120, 0, 0)
            .Build();

        var bounds = path.Bounds!.Value;
        Assert.AreEqual(-28.8675134594813, bounds.X, 1e-10);
        Assert.AreEqual(57.7350269189626, bounds.Width, 1e-10);
        Assert.AreEqual(90d, bounds.Height, 1e-10);
    }

    [TestMethod]
    public void FillContainsImplicitlyClosesOpenFiguresAndIncludesBoundary()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10)
            .Build();

        Assert.IsTrue(path.FillContains(new Point(5, 5)));
        Assert.IsTrue(path.FillContains(new Point(0, 5)));
        Assert.IsTrue(path.FillContains(new Point(10, 10)));
        Assert.IsFalse(path.FillContains(new Point(-0.01, 5)));
    }

    [TestMethod]
    public void FillContainsAppliesNonZeroAndEvenOddAcrossFigures()
    {
        var sameDirection = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(12, 0).LineTo(12, 12).LineTo(0, 12).Close()
            .MoveTo(3, 3).LineTo(9, 3).LineTo(9, 9).LineTo(3, 9).Close()
            .Build();

        Assert.IsTrue(sameDirection.FillContains(new Point(6, 6), DrawingFillRule.NonZero));
        Assert.IsFalse(sameDirection.FillContains(new Point(6, 6), DrawingFillRule.EvenOdd));

        var oppositeDirection = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(12, 0).LineTo(12, 12).LineTo(0, 12).Close()
            .MoveTo(3, 3).LineTo(3, 9).LineTo(9, 9).LineTo(9, 3).Close()
            .Build();

        Assert.IsFalse(oppositeDirection.FillContains(new Point(6, 6), DrawingFillRule.NonZero));
    }

    [TestMethod]
    public void FillContainsFlattensCubicsWithoutChangingThePath()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0)
            .CubicTo(0, 10, 10, 10, 10, 0)
            .Build();

        Assert.IsTrue(path.FillContains(new Point(5, 7), flatteningTolerance: 0.01));
        Assert.IsTrue(path.FillContains(new Point(5, 7.5), flatteningTolerance: 0.01));
        Assert.IsFalse(path.FillContains(new Point(5, 8), flatteningTolerance: 0.01));
        Assert.AreEqual(2, path.Commands.Count);
    }

    [TestMethod]
    public void FillContainsPreservesACollinearCubicReversal()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0)
            .CubicTo(100, 0, -100, 0, 10, 0)
            .LineTo(10, 10).LineTo(0, 10).Close()
            .Build();

        // t = 0.25 lies on the forward excursion beyond the endpoint chord.
        Assert.IsTrue(path.FillContains(new Point(28.28125, 0), flatteningTolerance: 0.001));
    }

    [TestMethod]
    public void FillContainsIgnoresFiguresWithoutAnArea()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(1, 1).LineTo(5, 1).LineTo(9, 1)
            .Build();

        Assert.IsFalse(path.FillContains(new Point(5, 1)));
        Assert.IsFalse(new DrawingPathBuilder().MoveTo(2, 3).Build().FillContains(new Point(2, 3)));
    }

    [TestMethod]
    public void FillContainsRejectsInvalidArguments()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(1, 0).LineTo(0, 1).Close()
            .Build();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.FillContains(new Point(double.NaN, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.FillContains(new Point(0, 0), (DrawingFillRule)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.FillContains(new Point(0, 0), flatteningTolerance: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.FillContains(new Point(0, 0), flatteningTolerance: double.PositiveInfinity));
    }

    [TestMethod]
    public void StrokeContainsUsesCenteredWidthAndFlatCaps()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        var style = new DrawingStrokeStyle(4);

        Assert.IsTrue(path.StrokeContains(new Point(5, 2), style));
        Assert.IsTrue(path.StrokeContains(new Point(0, 0), style));
        Assert.IsFalse(path.StrokeContains(new Point(-0.01, 0), style));
        Assert.IsFalse(path.StrokeContains(new Point(5, 2.01), style));
    }

    [TestMethod]
    public void StrokeContainsAppliesRoundAndSquareOpenCaps()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();

        Assert.IsTrue(path.StrokeContains(new Point(-1.5, 1),
            new DrawingStrokeStyle(4, DrawingLineCap.Round)));
        Assert.IsTrue(path.StrokeContains(new Point(-2, 2),
            new DrawingStrokeStyle(4, DrawingLineCap.Square)));
        Assert.IsFalse(path.StrokeContains(new Point(-2.01, 0),
            new DrawingStrokeStyle(4, DrawingLineCap.Square)));
    }

    [TestMethod]
    public void StrokeContainsDistinguishesRoundAndBevelJoins()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10)
            .Build();
        var point = new Point(11.5, -1);

        Assert.IsTrue(path.StrokeContains(point,
            new DrawingStrokeStyle(4, join: DrawingLineJoin.Round)));
        Assert.IsFalse(path.StrokeContains(point,
            new DrawingStrokeStyle(4, join: DrawingLineJoin.Bevel)));
        Assert.IsTrue(path.StrokeContains(new Point(11, -1),
            new DrawingStrokeStyle(4, join: DrawingLineJoin.Bevel)));
    }

    [TestMethod]
    public void StrokeContainsAppliesDashPatternAndOffset()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(20, 0).Build();
        var unshifted = new DrawingStrokeStyle(2, dashPattern: new[] { 4d, 4d });
        var shifted = new DrawingStrokeStyle(2, dashPattern: new[] { 4d, 4d }, dashOffset: 2);

        Assert.IsTrue(path.StrokeContains(new Point(2, 0.5), unshifted));
        Assert.IsFalse(path.StrokeContains(new Point(6, 0), unshifted));
        Assert.IsFalse(path.StrokeContains(new Point(3, 0), shifted));
        Assert.IsTrue(path.StrokeContains(new Point(7, 0), shifted));
    }

    [TestMethod]
    public void StrokeContainsFlattensCubicCenterlines()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 10, 10, 10, 10, 0)
            .Build();
        var style = new DrawingStrokeStyle(2);

        Assert.IsTrue(path.StrokeContains(new Point(5, 8.5), style, 0.01));
        Assert.IsFalse(path.StrokeContains(new Point(5, 8.51), style, 0.01));
    }

    [TestMethod]
    public void DashedClosedSeamOnlyJoinsContinuousPaintedSides()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close()
            .Build();
        var continuous = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
            dashPattern: new[] { 100d, 1d });
        var interrupted = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
            dashPattern: new[] { 5d, 100d });

        Assert.IsTrue(path.StrokeContains(new Point(-1, -1), continuous));
        Assert.IsFalse(path.StrokeContains(new Point(-1, -1), interrupted));
    }

    [TestMethod]
    public void StrokeContainsOnlyClosesExplicitlyClosedFigures()
    {
        var open = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10)
            .Build();
        var closed = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Close()
            .Build();
        var style = new DrawingStrokeStyle(2);

        Assert.IsFalse(open.StrokeContains(new Point(5, 5), style));
        Assert.IsTrue(closed.StrokeContains(new Point(5, 5), style));
    }

    [TestMethod]
    public void StrokeContainsRejectsInvalidArguments()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(1, 0).Build();
        var style = new DrawingStrokeStyle();

        Assert.ThrowsExactly<ArgumentNullException>(() => path.StrokeContains(new Point(), null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.StrokeContains(new Point(double.NaN, 0), style));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.StrokeContains(new Point(), style, 0));
    }

    [TestMethod]
    public void LengthMeasuresSegmentsAndOnlyExplicitClosure()
    {
        var open = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(3, 4).LineTo(3, 6)
            .Build();
        var closed = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(3, 4).LineTo(3, 6).Close()
            .Build();

        Assert.AreEqual(7d, open.GetLength(), 1e-10);
        Assert.AreEqual(7d + Math.Sqrt(45), closed.GetLength(), 1e-10);
    }

    [TestMethod]
    public void LengthUsesAdaptiveCubicFlattening()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 10, 10, 10, 10, 0)
            .Build();

        var coarse = path.GetLength(1);
        var fine = path.GetLength(0.001);
        Assert.IsTrue(coarse > 10d);
        Assert.IsTrue(fine > coarse);
        Assert.AreEqual(20d, fine, 0.001);
    }

    [TestMethod]
    public void PointAtDistanceTraversesFiguresWithoutMeasuringMoveJumps()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(3, 0)
            .MoveTo(10, 0).LineTo(10, 4)
            .Build();

        var start = path.GetPointAtDistance(0);
        Assert.AreEqual(new Point(0, 0), start.Position);
        Assert.AreEqual(new Point(1, 0), start.Tangent);
        Assert.AreEqual(0, start.FigureIndex);

        var boundary = path.GetPointAtDistance(3);
        Assert.AreEqual(new Point(3, 0), boundary.Position);
        Assert.AreEqual(new Point(1, 0), boundary.Tangent);
        Assert.AreEqual(0, boundary.FigureIndex);

        var second = path.GetPointAtDistance(3.5);
        Assert.AreEqual(new Point(10, 0.5), second.Position);
        Assert.AreEqual(new Point(0, 1), second.Tangent);
        Assert.AreEqual(1, second.FigureIndex);
        Assert.AreEqual(3.5, second.Distance);
    }

    [TestMethod]
    public void PointAtDistanceIncludesExplicitClosingSegment()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(3, 0).LineTo(3, 4).Close()
            .Build();

        var sample = path.GetPointAtDistance(10);
        Assert.AreEqual(1.2, sample.Position.X, 1e-10);
        Assert.AreEqual(1.6, sample.Position.Y, 1e-10);
        Assert.AreEqual(-0.6, sample.Tangent.X, 1e-10);
        Assert.AreEqual(-0.8, sample.Tangent.Y, 1e-10);
    }

    [TestMethod]
    public void PathMeasurementRejectsInvalidOrUnavailableDistances()
    {
        var empty = new DrawingPathBuilder().MoveTo(1, 2).Build();
        var line = new DrawingPathBuilder().MoveTo(0, 0).LineTo(1, 0).Build();

        Assert.AreEqual(0d, empty.GetLength());
        Assert.ThrowsExactly<InvalidOperationException>(() => empty.GetPointAtDistance(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line.GetPointAtDistance(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line.GetPointAtDistance(1.01));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line.GetLength(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line.GetPointAtDistance(double.NaN));
    }

    [TestMethod]
    public void TransformCreatesAnIndependentPathAndPreservesCommands()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(1, 2)
            .CubicTo(2, 3, 4, 5, 6, 7)
            .LineTo(8, 9)
            .Close()
            .Build();
        var transform = DrawingTransform.Translation(10, 20)
            .Concat(DrawingTransform.Scaling(2, 3));

        var result = source.Transform(transform);

        Assert.AreNotSame(source, result);
        Assert.AreEqual(source.Commands.Count, result.Commands.Count);
        Assert.AreEqual(new Point(12, 26), result.Commands[0].P1);
        Assert.AreEqual(new Point(14, 29), result.Commands[1].P1);
        Assert.AreEqual(new Point(18, 35), result.Commands[1].P2);
        Assert.AreEqual(new Point(22, 41), result.Commands[1].P3);
        Assert.AreEqual(new Point(26, 47), result.Commands[2].P1);
        Assert.AreEqual(DrawingPathCommandKind.Close, result.Commands[3].Kind);
        Assert.AreEqual(new Point(1, 2), source.Commands[0].P1);
    }

    [TestMethod]
    public void TransformRecomputesBoundsAndRetainsGeometryCapabilities()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(4, 0).LineTo(4, 2).LineTo(0, 2).Close()
            .Build();
        var transformed = source.Transform(DrawingTransform.Rotation(Math.PI / 2));

        var bounds = transformed.Bounds!.Value;
        Assert.AreEqual(-2d, bounds.X, 1e-10);
        Assert.AreEqual(0d, bounds.Y, 1e-10);
        Assert.AreEqual(2d, bounds.Width, 1e-10);
        Assert.AreEqual(4d, bounds.Height, 1e-10);
        Assert.IsTrue(transformed.FillContains(new Point(-1, 2)));
        Assert.AreEqual(12d, transformed.GetLength(), 1e-10);
    }

    [TestMethod]
    public void TransformRejectsSingularAndNonFiniteResults()
    {
        var path = new DrawingPathBuilder().MoveTo(double.MaxValue, 0).LineTo(1, 1).Build();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.Transform(default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            path.Transform(DrawingTransform.Scaling(2, 1)));
    }

    [TestMethod]
    public void BooleanOperationsHandlePartiallyOverlappingRectangles()
    {
        var first = RectanglePath(0, 0, 10, 10);
        var other = RectanglePath(5, 0, 10, 10);

        var union = first.Combine(other, DrawingPathBooleanOperation.Union);
        Assert.IsTrue(union.FillContains(new Point(2, 5)));
        Assert.IsTrue(union.FillContains(new Point(12, 5)));
        Assert.IsFalse(union.FillContains(new Point(20, 5)));
        Assert.AreEqual(5, union.Commands.Count);

        var intersection = first.Combine(other, DrawingPathBooleanOperation.Intersect);
        Assert.IsTrue(intersection.FillContains(new Point(7, 5)));
        Assert.IsFalse(intersection.FillContains(new Point(2, 5)));

        var difference = first.Combine(other, DrawingPathBooleanOperation.Difference);
        Assert.IsTrue(difference.FillContains(new Point(2, 5)));
        Assert.IsFalse(difference.FillContains(new Point(7, 5)));

        var xor = first.Combine(other, DrawingPathBooleanOperation.Xor);
        Assert.IsTrue(xor.FillContains(new Point(2, 5)));
        Assert.IsFalse(xor.FillContains(new Point(7, 5)));
        Assert.IsTrue(xor.FillContains(new Point(12, 5)));
    }

    [TestMethod]
    public void BooleanOperationsHandleIdenticalContainedAndEmptyAreas()
    {
        var outer = RectanglePath(0, 0, 10, 10);
        var inner = RectanglePath(2, 2, 4, 4);
        var empty = new DrawingPathBuilder().Build();

        Assert.AreEqual(0, outer.Combine(outer, DrawingPathBooleanOperation.Difference).Commands.Count);
        Assert.AreEqual(0, outer.Combine(empty, DrawingPathBooleanOperation.Intersect).Commands.Count);
        Assert.IsTrue(outer.Combine(empty, DrawingPathBooleanOperation.Union)
            .FillContains(new Point(1, 1)));

        var ring = outer.Combine(inner, DrawingPathBooleanOperation.Difference);
        Assert.IsTrue(ring.FillContains(new Point(1, 1), DrawingFillRule.NonZero));
        Assert.IsFalse(ring.FillContains(new Point(3, 3), DrawingFillRule.NonZero));
        Assert.IsTrue(ring.FillContains(new Point(1, 1), DrawingFillRule.EvenOdd));
        Assert.IsFalse(ring.FillContains(new Point(3, 3), DrawingFillRule.EvenOdd));
    }

    [TestMethod]
    public void BooleanUnionRemovesASharedRectangleEdge()
    {
        var result = RectanglePath(0, 0, 10, 10).Combine(
            RectanglePath(10, 0, 10, 10), DrawingPathBooleanOperation.Union);

        Assert.AreEqual(new Rect(0, 0, 20, 10), result.Bounds);
        Assert.AreEqual(5, result.Commands.Count);
        Assert.AreEqual(new Point(0, 0), result.Commands[0].P1);
        Assert.IsTrue(result.FillContains(new Point(10, 5)));
    }

    [TestMethod]
    public void BooleanOperationsRejectInvalidArgumentsWithoutMutatingInputs()
    {
        var first = RectanglePath(0, 0, 10, 10);
        var originalCommands = first.Commands.Count;

        Assert.ThrowsExactly<ArgumentNullException>(() =>
            first.Combine(null!, DrawingPathBooleanOperation.Union));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            first.Combine(first, (DrawingPathBooleanOperation)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            first.Combine(first, DrawingPathBooleanOperation.Union, (DrawingFillRule)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            first.Combine(first, DrawingPathBooleanOperation.Union,
                flatteningTolerance: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            first.Combine(first, DrawingPathBooleanOperation.Union,
                topologyTolerance: double.NaN));
        Assert.AreEqual(originalCommands, first.Commands.Count);
    }

    [TestMethod]
    public void BooleanComplexityBudgetsFailPredictablyAndToleranceCanReduceWork()
    {
        var rectangle = RectanglePath(0, 0, 10, 10);
        var empty = new DrawingPathBuilder().Build();
        var segmentError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            rectangle.Combine(empty, DrawingPathBooleanOperation.Union, maximumSegments: 3));
        StringAssert.Contains(segmentError.Message, "maximumSegments");

        var intersectionError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            rectangle.Combine(empty, DrawingPathBooleanOperation.Union,
                maximumIntersections: 1));
        StringAssert.Contains(intersectionError.Message, "maximumIntersections");

        var curve = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 100, 100, 100, 100, 0).Close()
            .Build();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            curve.Combine(empty, DrawingPathBooleanOperation.Union,
                flatteningTolerance: 0.001, maximumSegments: 8));
        Assert.IsTrue(curve.Combine(empty, DrawingPathBooleanOperation.Union,
            flatteningTolerance: 20, maximumSegments: 8).FillContains(new Point(50, 30)));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            rectangle.Combine(empty, DrawingPathBooleanOperation.Union, maximumSegments: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            rectangle.Combine(empty, DrawingPathBooleanOperation.Union, maximumIntersections: 0));
    }

    [TestMethod]
    public void BooleanOperationsHandlePointTouchesAndTJunctions()
    {
        var body = RectanglePath(0, 0, 10, 10);
        var pointTouch = RectanglePath(10, 10, 5, 5);
        var touchingUnion = body.Combine(pointTouch, DrawingPathBooleanOperation.Union);

        Assert.IsTrue(touchingUnion.FillContains(new Point(5, 5)));
        Assert.IsTrue(touchingUnion.FillContains(new Point(12, 12)));
        Assert.IsFalse(touchingUnion.FillContains(new Point(12, 5)));
        Assert.AreEqual(0, body.Combine(pointTouch,
            DrawingPathBooleanOperation.Intersect).Commands.Count);

        var stem = RectanglePath(4, -5, 2, 5);
        var tUnion = body.Combine(stem, DrawingPathBooleanOperation.Union);
        Assert.IsTrue(tUnion.FillContains(new Point(5, -2)));
        Assert.IsTrue(tUnion.FillContains(new Point(5, 5)));
        Assert.IsFalse(tUnion.FillContains(new Point(3, -2)));
        Assert.AreEqual(0, body.Combine(stem,
            DrawingPathBooleanOperation.Intersect).Commands.Count);
    }

    [TestMethod]
    public void BooleanOperationsHonorIndependentRulesAndSelfIntersections()
    {
        var doubled = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close()
            .Build();
        var empty = new DrawingPathBuilder().Build();

        Assert.IsTrue(doubled.Combine(empty, DrawingPathBooleanOperation.Union,
            DrawingFillRule.NonZero).FillContains(new Point(5, 5)));
        Assert.AreEqual(0, doubled.Combine(empty, DrawingPathBooleanOperation.Union,
            DrawingFillRule.EvenOdd).Commands.Count);
        Assert.AreEqual(0, empty.Combine(doubled, DrawingPathBooleanOperation.Union,
            otherFillRule: DrawingFillRule.EvenOdd).Commands.Count);

        var bow = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 10).LineTo(0, 10).LineTo(10, 0).Close()
            .Build();
        foreach (var rule in new[] { DrawingFillRule.NonZero, DrawingFillRule.EvenOdd })
        {
            var normalized = bow.Combine(empty, DrawingPathBooleanOperation.Union, rule);
            Assert.IsTrue(normalized.FillContains(new Point(5, 2)));
            Assert.IsTrue(normalized.FillContains(new Point(5, 8)));
            Assert.IsFalse(normalized.FillContains(new Point(2, 5)));
            Assert.IsTrue(normalized.FillContains(new Point(5, 2), DrawingFillRule.EvenOdd));
        }

        var woundRing = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close()
            .MoveTo(2, 2).LineTo(2, 8).LineTo(8, 8).LineTo(8, 2).Close()
            .Build()
            .Combine(empty, DrawingPathBooleanOperation.Union);
        Assert.IsTrue(woundRing.FillContains(new Point(1, 1)));
        Assert.IsFalse(woundRing.FillContains(new Point(5, 5)));
    }

    [TestMethod]
    public void BooleanOperationsFlattenCurvesAndImplicitlyCloseOpenFigures()
    {
        var open = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10)
            .Build();
        var empty = new DrawingPathBuilder().Build();
        var normalizedOpen = open.Combine(empty, DrawingPathBooleanOperation.Union);
        Assert.IsTrue(normalizedOpen.FillContains(new Point(5, 5)));

        var degenerate = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        Assert.AreEqual(0, degenerate.Combine(empty,
            DrawingPathBooleanOperation.Union).Commands.Count);

        var curve = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 10, 10, 10, 10, 0).Close()
            .Build();
        var clipped = curve.Combine(RectanglePath(4, 0, 2, 10),
            DrawingPathBooleanOperation.Intersect, flatteningTolerance: 0.01);
        Assert.IsTrue(clipped.FillContains(new Point(5, 5)));
        Assert.IsFalse(clipped.FillContains(new Point(5, 8)));
        Assert.IsFalse(clipped.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
    }

    [TestMethod]
    public void BooleanOutputIsDeterministic()
    {
        var first = RectanglePath(0, 0, 10, 10);
        var other = RectanglePath(5, 0, 10, 10);
        var one = first.Combine(other, DrawingPathBooleanOperation.Union);
        var two = first.Combine(other, DrawingPathBooleanOperation.Union);

        Assert.AreEqual(one.Commands.Count, two.Commands.Count);
        for (var i = 0; i < one.Commands.Count; i++)
        {
            Assert.AreEqual(one.Commands[i].Kind, two.Commands[i].Kind);
            Assert.AreEqual(one.Commands[i].P1, two.Commands[i].P1);
            Assert.AreEqual(one.Commands[i].P2, two.Commands[i].P2);
            Assert.AreEqual(one.Commands[i].P3, two.Commands[i].P3);
        }
    }

    [TestMethod]
    public void GeometrySnapshotReusesFlattenedGeometryCapabilities()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 10, 10, 10, 10, 0).Close()
            .Build();
        var snapshot = path.CreateGeometrySnapshot(0.01);

        Assert.AreEqual(0.01, snapshot.FlatteningTolerance);
        Assert.AreEqual(path.Bounds, snapshot.Bounds);
        Assert.IsTrue(snapshot.SegmentCount > 2);
        Assert.AreEqual(path.GetLength(0.01), snapshot.Length, 1e-12);
        Assert.IsTrue(snapshot.FillContains(new Point(5, 5)));
        Assert.IsFalse(snapshot.FillContains(new Point(5, 8)));
        Assert.IsTrue(snapshot.StrokeContains(new Point(5, 7.5), new DrawingStrokeStyle(1)));

        var expected = path.GetPointAtDistance(snapshot.Length / 3, 0.01);
        var actual = snapshot.GetPointAtDistance(snapshot.Length / 3);
        Assert.AreEqual(expected.Position.X, actual.Position.X, 1e-12);
        Assert.AreEqual(expected.Position.Y, actual.Position.Y, 1e-12);
        Assert.AreEqual(expected.Tangent.X, actual.Tangent.X, 1e-12);
        Assert.AreEqual(expected.Tangent.Y, actual.Tangent.Y, 1e-12);
        Assert.AreEqual(expected.FigureIndex, actual.FigureIndex);
    }

    [TestMethod]
    public void GeometrySnapshotIsIndependentAndSupportsConcurrentReads()
    {
        var builder = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close();
        var snapshot = builder.Build().CreateGeometrySnapshot();
        builder.MoveTo(100, 100).LineTo(200, 100);

        Assert.AreEqual(new Rect(0, 0, 10, 10), snapshot.Bounds);
        Assert.AreEqual(4, snapshot.SegmentCount);
        Assert.AreEqual(40d, snapshot.Length);

        Parallel.For(0, 100, index =>
        {
            Assert.IsTrue(snapshot.FillContains(new Point(5, 5)));
            var sample = snapshot.GetPointAtDistance(index % 40);
            Assert.IsTrue(sample.Position.X >= 0 && sample.Position.X <= 10);
            Assert.IsTrue(sample.Position.Y >= 0 && sample.Position.Y <= 10);
        });
    }

    [TestMethod]
    public void GeometrySnapshotValidatesArgumentsAndHandlesEmptyPaths()
    {
        var empty = new DrawingPathBuilder().Build();
        var snapshot = empty.CreateGeometrySnapshot();

        Assert.IsNull(snapshot.Bounds);
        Assert.AreEqual(0, snapshot.SegmentCount);
        Assert.AreEqual(0d, snapshot.Length);
        Assert.IsFalse(snapshot.FillContains(new Point(0, 0)));
        Assert.IsFalse(snapshot.StrokeContains(new Point(0, 0), new DrawingStrokeStyle(1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => snapshot.GetPointAtDistance(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => empty.CreateGeometrySnapshot(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            empty.CreateGeometrySnapshot(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            snapshot.FillContains(new Point(double.PositiveInfinity, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            snapshot.FillContains(new Point(0, 0), (DrawingFillRule)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => snapshot.GetPointAtDistance(-1));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void GeometrySnapshotRepeatedQueriesDoNotAllocate()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 100, 100, 100, 100, 0)
            .LineTo(100, 100).LineTo(0, 100).Close()
            .Build();
        var snapshot = path.CreateGeometrySnapshot(0.01);
        var sampleDistance = snapshot.Length * 0.37;
        var solidStroke = new DrawingStrokeStyle(2, join: DrawingLineJoin.Round);
        var dashedStroke = new DrawingStrokeStyle(2, join: DrawingLineJoin.Round,
            dashPattern: new[] { 4d, 3d });
        var checksum = 0d;

        // Warm both call paths and tiered JIT before observing managed allocations.
        for (var i = 0; i < 1000; i++)
        {
            if (snapshot.FillContains(new Point(50, 50))) checksum++;
            checksum += snapshot.GetPointAtDistance(sampleDistance).Position.X;
            if (snapshot.StrokeContains(new Point(50, 50), solidStroke)) checksum++;
            if (snapshot.StrokeContains(new Point(50, 50), dashedStroke)) checksum++;
        }

        var beforeFill = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++)
            if (snapshot.FillContains(new Point(50, 50))) checksum++;
        var fillAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeFill;

        var beforeSample = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++)
            checksum += snapshot.GetPointAtDistance(sampleDistance).Position.X;
        var sampleAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeSample;

        var beforeStroke = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++)
        {
            if (snapshot.StrokeContains(new Point(50, 50), solidStroke)) checksum++;
            if (snapshot.StrokeContains(new Point(50, 50), dashedStroke)) checksum++;
        }
        var strokeAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeStroke;

        Assert.IsTrue(checksum > 0);
        Assert.AreEqual(0L, fillAllocated,
            "Repeated snapshot fill queries must reuse flattened geometry.");
        Assert.AreEqual(0L, sampleAllocated,
            "Repeated snapshot sampling queries must reuse flattened geometry.");
        Assert.AreEqual(0L, strokeAllocated,
            "Repeated snapshot stroke queries must reuse precomputed segment lengths.");
    }

    [TestMethod]
    public void GeometrySnapshotSamplingPreservesZeroLengthAndFigureBoundaries()
    {
        var snapshot = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(3, 0).LineTo(3, 0).LineTo(3, 4)
            .MoveTo(100, 100).LineTo(100, 100).LineTo(95, 100)
            .Build()
            .CreateGeometrySnapshot();

        Assert.AreEqual(3, snapshot.SegmentCount);
        Assert.AreEqual(12d, snapshot.Length, 1e-12);

        AssertSample(snapshot.GetPointAtDistance(0), new Point(0, 0), new Point(1, 0), 0);
        AssertSample(snapshot.GetPointAtDistance(3), new Point(3, 0), new Point(1, 0), 0);
        AssertSample(snapshot.GetPointAtDistance(3.000001), new Point(3, 0.000001),
            new Point(0, 1), 0, 1e-9);
        AssertSample(snapshot.GetPointAtDistance(7), new Point(3, 4), new Point(0, 1), 0);
        AssertSample(snapshot.GetPointAtDistance(7.000001), new Point(99.999999, 100),
            new Point(-1, 0), 1, 1e-9);
        AssertSample(snapshot.GetPointAtDistance(12), new Point(95, 100), new Point(-1, 0), 1);
    }

    [TestMethod]
    public void GeometrySnapshotSamplesLargePathsAtFirstMiddleTurnAndEnd()
    {
        const int horizontalSegments = 4096;
        var builder = new DrawingPathBuilder().MoveTo(0, 0);
        for (var i = 1; i <= horizontalSegments; i++) builder.LineTo(i, 0);
        var path = builder.LineTo(horizontalSegments, 10).Build();
        var snapshot = path.CreateGeometrySnapshot();

        Assert.AreEqual(horizontalSegments + 1, snapshot.SegmentCount);
        Assert.AreEqual(horizontalSegments + 10d, snapshot.Length);
        AssertSample(snapshot.GetPointAtDistance(0), new Point(0, 0), new Point(1, 0), 0);
        AssertSample(snapshot.GetPointAtDistance(2048), new Point(2048, 0), new Point(1, 0), 0);
        AssertSample(snapshot.GetPointAtDistance(horizontalSegments),
            new Point(horizontalSegments, 0), new Point(1, 0), 0);
        AssertSample(snapshot.GetPointAtDistance(horizontalSegments + 1),
            new Point(horizontalSegments, 1), new Point(0, 1), 0);
        AssertSample(snapshot.GetPointAtDistance(snapshot.Length),
            new Point(horizontalSegments, 10), new Point(0, 1), 0);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            snapshot.GetPointAtDistance(snapshot.Length + 0.001));
    }

    [TestMethod]
    public void GeometrySnapshotEnforcesSegmentBudgetBeforeCachingGeometry()
    {
        var closedRectangle = RectanglePath(0, 0, 10, 10);
        var closeError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            closedRectangle.CreateGeometrySnapshot(maximumSegments: 3));
        StringAssert.Contains(closeError.Message, "maximumSegments");
        Assert.AreEqual(4, closedRectangle.CreateGeometrySnapshot(maximumSegments: 4).SegmentCount);

        var curve = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 100, 100, 100, 100, 0)
            .Build();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            curve.CreateGeometrySnapshot(0.001, maximumSegments: 8));
        Assert.IsTrue(curve.CreateGeometrySnapshot(20, maximumSegments: 8).SegmentCount <= 8);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            curve.CreateGeometrySnapshot(maximumSegments: 0));
        Assert.AreEqual(65536, typeof(DrawingPath).GetField(nameof(DrawingPath.DefaultGeometryMaximumSegments))!.GetRawConstantValue());
    }

    [TestMethod]
    public void FlattenConvertsCubicsAndPreservesFigureStructure()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 10, 10, 10, 10, 0).Close()
            .MoveTo(20, 20).LineTo(20, 20).LineTo(25, 20)
            .MoveTo(30, 30)
            .Build();

        var flattened = source.Flatten(0.01);

        Assert.IsFalse(flattened.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(DrawingPathCommandKind.MoveTo, flattened.Commands[0].Kind);
        Assert.IsTrue(flattened.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.Close));
        Assert.AreEqual(3, flattened.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.MoveTo));
        Assert.IsTrue(flattened.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.LineTo && command.P1.Equals(new Point(20, 20))));
        Assert.AreEqual(DrawingPathCommandKind.MoveTo, flattened.Commands[^1].Kind);
        Assert.AreEqual(new Point(30, 30), flattened.Commands[^1].P1);
        Assert.IsTrue(source.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
    }

    [TestMethod]
    public void FlattenToleranceControlsDetailAndOutputIsDeterministic()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 100, 100, 100, 100, 0)
            .Build();

        var coarse = source.Flatten(10);
        var fine = source.Flatten(0.01);
        var again = source.Flatten(0.01);

        Assert.IsTrue(fine.Commands.Count > coarse.Commands.Count);
        Assert.AreEqual(source.GetLength(0.01), fine.GetLength(), 1e-12);
        Assert.AreEqual(fine.Commands.Count, again.Commands.Count);
        for (var i = 0; i < fine.Commands.Count; i++)
        {
            Assert.AreEqual(fine.Commands[i].Kind, again.Commands[i].Kind);
            Assert.AreEqual(fine.Commands[i].P1, again.Commands[i].P1);
        }
    }

    [TestMethod]
    public void FlattenValidatesToleranceAndSegmentBudget()
    {
        var rectangle = RectanglePath(0, 0, 10, 10);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            rectangle.Flatten(maximumSegments: 3));
        StringAssert.Contains(error.Message, "maximumSegments");
        Assert.AreEqual(rectangle.Commands.Count,
            rectangle.Flatten(maximumSegments: 4).Commands.Count);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => rectangle.Flatten(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            rectangle.Flatten(double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            rectangle.Flatten(maximumSegments: 0));
    }

    [TestMethod]
    public void SimplifyRemovesRedundantOpenPointsButPreservesReversals()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(0, 0).LineTo(5, 0).LineTo(10, 0).LineTo(5, 0)
            .Build();

        var simplified = source.Simplify();

        Assert.AreEqual(3, simplified.Commands.Count);
        Assert.AreEqual(new Point(0, 0), simplified.Commands[0].P1);
        Assert.AreEqual(new Point(10, 0), simplified.Commands[1].P1);
        Assert.AreEqual(new Point(5, 0), simplified.Commands[2].P1);
        Assert.IsFalse(simplified.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.Close));
        Assert.AreEqual(5, source.Commands.Count);
    }

    [TestMethod]
    public void SimplifyHandlesClosedSeamAndPreservesFilledArea()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(5, 0).LineTo(10, 0).LineTo(10, 10)
            .LineTo(0, 10).LineTo(0, 5).LineTo(0, 0).Close()
            .Build();

        var simplified = source.Simplify();

        Assert.AreEqual(5, simplified.Commands.Count);
        Assert.AreEqual(DrawingPathCommandKind.Close, simplified.Commands[^1].Kind);
        Assert.AreEqual(new Rect(0, 0, 10, 10), simplified.Bounds);
        Assert.IsTrue(simplified.FillContains(new Point(5, 5)));
        Assert.IsFalse(simplified.FillContains(new Point(12, 5)));

        var again = simplified.Simplify();
        Assert.AreEqual(simplified.Commands.Count, again.Commands.Count);
        for (var i = 0; i < simplified.Commands.Count; i++)
        {
            Assert.AreEqual(simplified.Commands[i].Kind, again.Commands[i].Kind);
            Assert.AreEqual(simplified.Commands[i].P1, again.Commands[i].P1);
        }
    }

    [TestMethod]
    public void SimplifyUsesTopologyToleranceWithoutRemovingCorners()
    {
        var source = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(5, 0.00001).LineTo(10, 0).LineTo(10, 5)
            .Build();

        var precise = source.Simplify(0.000001);
        var tolerant = source.Simplify(0.001);

        Assert.AreEqual(4, precise.Commands.Count);
        Assert.AreEqual(3, tolerant.Commands.Count);
        Assert.AreEqual(new Point(10, 0), tolerant.Commands[1].P1);
        Assert.AreEqual(new Point(10, 5), tolerant.Commands[2].P1);
    }

    [TestMethod]
    public void SimplifyRequiresLinePathAndValidatesBudget()
    {
        var curve = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(0, 10, 10, 10, 10, 0)
            .Build();
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => curve.Simplify());
        StringAssert.Contains(error.Message, "Flatten");
        Assert.IsFalse(curve.Flatten(0.01).Simplify().Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));

        var rectangle = RectanglePath(0, 0, 10, 10);
        var budgetError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            rectangle.Simplify(maximumSegments: 3));
        StringAssert.Contains(budgetError.Message, "maximumSegments");
        Assert.AreEqual(5, rectangle.Simplify(maximumSegments: 4).Commands.Count);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => rectangle.Simplify(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            rectangle.Simplify(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            rectangle.Simplify(maximumSegments: 0));
    }

    [TestMethod]
    public void StrokeOutlineSingleSegmentAppliesFlatAndSquareCaps()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        var flat = DrawingPathStrokeOutline.CreateSingleSegment(path,
            new DrawingStrokeStyle(4, DrawingLineCap.Flat), 0.01, 32, 32);
        var square = DrawingPathStrokeOutline.CreateSingleSegment(path,
            new DrawingStrokeStyle(4, DrawingLineCap.Square), 0.01, 32, 32);

        Assert.AreEqual(new Rect(0, -2, 10, 4), flat.Bounds);
        Assert.IsTrue(flat.FillContains(new Point(5, 2)));
        Assert.IsFalse(flat.FillContains(new Point(-0.01, 0)));
        Assert.AreEqual(new Rect(-2, -2, 14, 4), square.Bounds);
        Assert.IsTrue(square.FillContains(new Point(-2, 2)));
        Assert.IsFalse(square.FillContains(new Point(-2.01, 0)));
        Assert.AreEqual(5, flat.Commands.Count);
        Assert.AreEqual(DrawingPathCommandKind.Close, flat.Commands[^1].Kind);
    }

    [TestMethod]
    public void StrokeOutlineSingleSegmentApproximatesRoundCapsAndDiagonalWidth()
    {
        var horizontal = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        var roundStyle = new DrawingStrokeStyle(4, DrawingLineCap.Round);
        var round = DrawingPathStrokeOutline.CreateSingleSegment(horizontal,
            roundStyle, 0.01, 128, 128);

        Assert.AreEqual(-2d, round.Bounds!.Value.Left, 1e-10);
        Assert.AreEqual(12d, round.Bounds.Value.Right, 1e-10);
        Assert.IsTrue(round.FillContains(new Point(-1.9, 0)));
        Assert.IsTrue(round.FillContains(new Point(-1.5, 1)));
        Assert.IsFalse(round.FillContains(new Point(-1.8, 1.8)));
        Assert.IsFalse(round.FillContains(new Point(-2.01, 0)));

        var diagonal = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 10).Build();
        var flatStyle = new DrawingStrokeStyle(2);
        var diagonalOutline = DrawingPathStrokeOutline.CreateSingleSegment(diagonal,
            flatStyle, 0.01, 32, 32);
        foreach (var point in new[] { new Point(5, 5), new Point(5, 6), new Point(0, 0),
                     new Point(-0.1, -0.1), new Point(5, 6.1) })
            Assert.AreEqual(diagonal.StrokeContains(point, flatStyle),
                diagonalOutline.FillContains(point), point.ToString());
    }

    [TestMethod]
    public void StrokeOutlineFirstStageFiltersZeroLengthAndEnforcesBudgets()
    {
        var zero = new DrawingPathBuilder()
            .MoveTo(2, 3).LineTo(2, 3).Build();
        Assert.AreEqual(0, DrawingPathStrokeOutline.CreateSingleSegment(zero,
            new DrawingStrokeStyle(2), 0.01, 8, 8).Commands.Count);

        var straightCubic = new DrawingPathBuilder()
            .MoveTo(0, 0).CubicTo(10d / 3, 0, 20d / 3, 0, 10, 0).Build();
        var cubicOutline = DrawingPathStrokeOutline.CreateSingleSegment(straightCubic,
            new DrawingStrokeStyle(2), 0.01, 8, 8);
        Assert.IsTrue(cubicOutline.FillContains(new Point(5, 1)));

        var line = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        var primitiveError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingPathStrokeOutline.CreateSingleSegment(line,
                new DrawingStrokeStyle(4, DrawingLineCap.Round), 0.001, 8, 4));
        StringAssert.Contains(primitiveError.Message, "maximumPrimitiveSegments");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingPathStrokeOutline.CreateSingleSegment(line,
                new DrawingStrokeStyle(), 0.01, 0, 8));
        Assert.ThrowsExactly<NotSupportedException>(() =>
            DrawingPathStrokeOutline.CreateSingleSegment(line,
                new DrawingStrokeStyle(2, dashPattern: new[] { 2d, 2d }), 0.01, 8, 8));

        var polyline = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Build();
        Assert.ThrowsExactly<NotSupportedException>(() =>
            DrawingPathStrokeOutline.CreateSingleSegment(polyline,
                new DrawingStrokeStyle(2), 0.01, 8, 8));
    }

    [TestMethod]
    public void StrokeOutlinePolylineMatchesRoundAndBevelJoinHitTesting()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Build();
        foreach (var join in new[] { DrawingLineJoin.Round, DrawingLineJoin.Bevel })
        {
            var style = new DrawingStrokeStyle(4, join: join);
            var outline = DrawingPathStrokeOutline.CreateSolid(path, style, 0.01, 32, 256);
            foreach (var point in new[]
                     {
                         new Point(5, 0), new Point(10, 5), new Point(11.5, -1),
                         new Point(11, -1), new Point(12.01, -1), new Point(5, 5)
                     })
                Assert.AreEqual(path.StrokeContains(point, style, 0.01),
                    outline.FillContains(point), $"{join}: {point}");
        }
    }

    [TestMethod]
    public void StrokeOutlineHandlesRoundFoldbackAndClosedSeamWithoutCaps()
    {
        var foldback = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(0, 0).Build();
        var round = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round);
        var bevel = new DrawingStrokeStyle(4, join: DrawingLineJoin.Bevel);
        Assert.IsTrue(DrawingPathStrokeOutline.CreateSolid(foldback,
            round, 0.01, 32, 256).FillContains(new Point(11.5, 0)));
        Assert.IsFalse(DrawingPathStrokeOutline.CreateSolid(foldback,
            bevel, 0.01, 32, 256).FillContains(new Point(11.5, 0)));

        var closed = RectanglePath(0, 0, 10, 10);
        var flatCap = DrawingPathStrokeOutline.CreateSolid(closed,
            new DrawingStrokeStyle(4, DrawingLineCap.Flat, DrawingLineJoin.Round),
            0.01, 32, 512);
        var squareCap = DrawingPathStrokeOutline.CreateSolid(closed,
            new DrawingStrokeStyle(4, DrawingLineCap.Square, DrawingLineJoin.Round),
            0.01, 32, 512);
        Assert.AreEqual(flatCap.Commands.Count, squareCap.Commands.Count);
        Assert.IsTrue(flatCap.FillContains(new Point(-1, -1)));
        Assert.IsTrue(squareCap.FillContains(new Point(-1, -1)));
        Assert.IsFalse(flatCap.FillContains(new Point(5, 5)));
        Assert.IsFalse(squareCap.FillContains(new Point(5, 5)));
    }

    [TestMethod]
    public void StrokeOutlinePolylineAppliesOnlyOverallCapsAndCombinedBudget()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Build();
        var square = new DrawingStrokeStyle(4, DrawingLineCap.Square, DrawingLineJoin.Bevel);
        var outline = DrawingPathStrokeOutline.CreateSolid(path, square, 0.01, 32, 64);

        Assert.IsTrue(outline.FillContains(new Point(-2, 0)));
        Assert.IsTrue(outline.FillContains(new Point(10, 12)));
        Assert.IsFalse(outline.FillContains(new Point(12, -1.5)));
        Assert.AreEqual(path.StrokeContains(new Point(11, -1), square, 0.01),
            outline.FillContains(new Point(11, -1)));

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingPathStrokeOutline.CreateSolid(path,
                new DrawingStrokeStyle(4, join: DrawingLineJoin.Bevel), 0.01, 32, 10));
        StringAssert.Contains(error.Message, "maximumPrimitiveSegments");
    }

    [TestMethod]
    public void StrokeOutlineDashedLineAppliesOffsetOddPatternAndFigureReset()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(20, 0)
            .MoveTo(0, 10).LineTo(20, 10)
            .Build();
        var styles = new[]
        {
            new DrawingStrokeStyle(2, dashPattern: new[] { 4d, 4d }),
            new DrawingStrokeStyle(2, dashPattern: new[] { 4d, 4d }, dashOffset: 2),
            new DrawingStrokeStyle(2, dashPattern: new[] { 3d })
        };
        var points = new[]
        {
            new Point(2, 0.5), new Point(3, 0), new Point(6, 0), new Point(7, 0),
            new Point(2, 10.5), new Point(3, 10), new Point(6, 10), new Point(7, 10)
        };

        foreach (var style in styles)
        {
            var outline = DrawingPathStrokeOutline.CreatePrimitives(path, style, 0.01, 64, 256);
            foreach (var point in points)
                Assert.AreEqual(path.StrokeContains(point, style, 0.01),
                    outline.FillContains(point), $"offset {style.DashOffset}: {point}");
        }
    }

    [TestMethod]
    public void StrokeOutlineDashedPolylineJoinsOnlyContinuousVisibleRuns()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Build();
        var continuous = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
            dashPattern: new[] { 100d, 1d });
        var interrupted = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
            dashPattern: new[] { 10d, 100d });
        var cornerProbe = new Point(11.5, -1);

        var continuousOutline = DrawingPathStrokeOutline.CreatePrimitives(path, continuous,
            0.01, 32, 512);
        var interruptedOutline = DrawingPathStrokeOutline.CreatePrimitives(path, interrupted,
            0.01, 32, 512);

        Assert.AreEqual(path.StrokeContains(cornerProbe, continuous),
            continuousOutline.FillContains(cornerProbe));
        Assert.AreEqual(path.StrokeContains(cornerProbe, interrupted),
            interruptedOutline.FillContains(cornerProbe));
        Assert.IsTrue(continuousOutline.FillContains(cornerProbe));
        Assert.IsFalse(interruptedOutline.FillContains(cornerProbe));
    }

    [TestMethod]
    public void StrokeOutlineDashedClosedSeamMergesOnlyPaintedSidesAndEnforcesBudget()
    {
        var path = RectanglePath(0, 0, 10, 10);
        var continuous = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
            dashPattern: new[] { 100d, 1d });
        var interrupted = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
            dashPattern: new[] { 5d, 100d });
        var seamProbe = new Point(-1, -1);

        var continuousOutline = DrawingPathStrokeOutline.CreatePrimitives(path, continuous,
            0.01, 32, 512);
        var interruptedOutline = DrawingPathStrokeOutline.CreatePrimitives(path, interrupted,
            0.01, 32, 512);
        Assert.AreEqual(path.StrokeContains(seamProbe, continuous),
            continuousOutline.FillContains(seamProbe));
        Assert.AreEqual(path.StrokeContains(seamProbe, interrupted),
            interruptedOutline.FillContains(seamProbe));
        Assert.IsTrue(continuousOutline.FillContains(seamProbe));
        Assert.IsFalse(interruptedOutline.FillContains(seamProbe));

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingPathStrokeOutline.CreatePrimitives(path, continuous, 0.01, 32, 8));
        StringAssert.Contains(error.Message, "maximumPrimitiveSegments");
    }

    [TestMethod]
    public void StrokeOutlineNormalizationUnionsOverlappingPrimitivesAndFillRulesAgree()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(0, 0).Build();
        var style = new DrawingStrokeStyle(4, join: DrawingLineJoin.Bevel);
        var primitives = DrawingPathStrokeOutline.CreatePrimitives(path, style,
            0.01, 32, 128);
        var outline = DrawingPathStrokeOutline.Create(path, style,
            0.01, 1e-9, 32, 128, 1000);

        Assert.IsFalse(primitives.FillContains(new Point(5, 0), DrawingFillRule.EvenOdd),
            "Overlapping raw primitives demonstrate why normalization is required.");
        Assert.IsTrue(outline.FillContains(new Point(5, 0), DrawingFillRule.NonZero));
        Assert.IsTrue(outline.FillContains(new Point(5, 0), DrawingFillRule.EvenOdd));
        Assert.IsTrue(outline.Commands.Count < primitives.Commands.Count);
        foreach (var point in new[]
                 {
                     new Point(5, 1.5), new Point(0, 0), new Point(10, 0),
                     new Point(-0.1, 0), new Point(10.1, 0), new Point(5, 2.1)
                 })
        {
            var expected = path.StrokeContains(point, style, 0.01);
            Assert.AreEqual(expected, outline.FillContains(point, DrawingFillRule.NonZero),
                $"NonZero: {point}");
            Assert.AreEqual(expected, outline.FillContains(point, DrawingFillRule.EvenOdd),
                $"EvenOdd: {point}");
        }
    }

    [TestMethod]
    public void StrokeOutlineNormalizationProducesDeterministicHoleAndSelfIntersectionArea()
    {
        var closed = RectanglePath(0, 0, 10, 10);
        var closedStyle = new DrawingStrokeStyle(4, join: DrawingLineJoin.Round);
        var ring = DrawingPathStrokeOutline.Create(closed, closedStyle,
            0.01, 1e-9, 64, 2048, 100000);
        Assert.IsTrue(ring.FillContains(new Point(0, 5), DrawingFillRule.NonZero));
        Assert.IsTrue(ring.FillContains(new Point(0, 5), DrawingFillRule.EvenOdd));
        Assert.IsFalse(ring.FillContains(new Point(5, 5), DrawingFillRule.NonZero));
        Assert.IsFalse(ring.FillContains(new Point(5, 5), DrawingFillRule.EvenOdd));
        Assert.AreEqual(2, ring.Commands.Count(command =>
            command.Kind == DrawingPathCommandKind.Close));

        var bow = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 10).LineTo(0, 10).LineTo(10, 0).Build();
        var bowStyle = new DrawingStrokeStyle(2, join: DrawingLineJoin.Round);
        var first = DrawingPathStrokeOutline.Create(bow, bowStyle,
            0.01, 1e-9, 64, 4096, 100000);
        var second = DrawingPathStrokeOutline.Create(bow, bowStyle,
            0.01, 1e-9, 64, 4096, 100000);
        Assert.AreEqual(first.Commands.Count, second.Commands.Count);
        for (var i = 0; i < first.Commands.Count; i++)
        {
            Assert.AreEqual(first.Commands[i].Kind, second.Commands[i].Kind);
            Assert.AreEqual(first.Commands[i].P1, second.Commands[i].P1);
        }
        foreach (var point in new[]
                 {
                     new Point(1, 1), new Point(5, 5), new Point(2, 8),
                     new Point(8, 2), new Point(5, 8), new Point(-2, 5)
                 })
            Assert.AreEqual(bow.StrokeContains(point, bowStyle, 0.01),
                first.FillContains(point), point.ToString());
    }

    [TestMethod]
    public void StrokeOutlineNormalizationValidatesTopologyAndIntersectionBudget()
    {
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        var style = new DrawingStrokeStyle(2);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingPathStrokeOutline.Create(path, style, 0.01, 0, 32, 128, 1000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingPathStrokeOutline.Create(path, style, 0.01, 1e-9, 32, 128, 0));

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingPathStrokeOutline.Create(path, style, 0.01, 1e-9, 32, 128, 1));
        StringAssert.Contains(error.Message, "maximumIntersections");
    }

    [TestMethod]
    public void StrokeToPathPublicApiMatchesSolidAndDashedStrokeArea()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Build();
        var styles = new[]
        {
            new DrawingStrokeStyle(4, DrawingLineCap.Square, DrawingLineJoin.Bevel),
            new DrawingStrokeStyle(4, join: DrawingLineJoin.Round,
                dashPattern: new[] { 12d, 4d }, dashOffset: 2)
        };
        var probes = new[]
        {
            new Point(-1, 0), new Point(5, 1), new Point(11, -1),
            new Point(10, 5), new Point(10, 11), new Point(5, 5), new Point(13, 0)
        };

        foreach (var style in styles)
        {
            var outline = path.StrokeToPath(style, 0.01);
            Assert.IsFalse(outline.Commands.Any(command =>
                command.Kind == DrawingPathCommandKind.CubicTo));
            Assert.IsTrue(outline.Commands.Count(command =>
                command.Kind == DrawingPathCommandKind.MoveTo) > 0);
            Assert.AreEqual(outline.Commands.Count(command =>
                    command.Kind == DrawingPathCommandKind.MoveTo),
                outline.Commands.Count(command => command.Kind == DrawingPathCommandKind.Close));
            foreach (var point in probes)
            {
                var expected = path.StrokeContains(point, style, 0.01);
                Assert.AreEqual(expected, outline.FillContains(point, DrawingFillRule.NonZero),
                    $"NonZero {style.DashPattern.Count}: {point}");
                Assert.AreEqual(expected, outline.FillContains(point, DrawingFillRule.EvenOdd),
                    $"EvenOdd {style.DashPattern.Count}: {point}");
            }
        }
    }

    [TestMethod]
    public void StrokeToPathReturnsOrdinaryEmptyPathAndPublishesDefaultBudgets()
    {
        var empty = new DrawingPathBuilder()
            .MoveTo(2, 3).LineTo(2, 3).Build()
            .StrokeToPath(new DrawingStrokeStyle(2));

        Assert.AreEqual(0, empty.Commands.Count);
        Assert.IsNull(empty.Bounds);
        Assert.AreEqual(2048, typeof(DrawingPath).GetField(nameof(DrawingPath.DefaultStrokeMaximumCenterlineSegments))!.GetRawConstantValue());
        Assert.AreEqual(8192, typeof(DrawingPath).GetField(nameof(DrawingPath.DefaultStrokeMaximumPrimitiveSegments))!.GetRawConstantValue());
        Assert.AreEqual(100000, typeof(DrawingPath).GetField(nameof(DrawingPath.DefaultStrokeMaximumIntersections))!.GetRawConstantValue());
    }

    [TestMethod]
    public void StrokeToPathPublicApiValidatesArgumentsAndNamesComplexityBudgets()
    {
        var line = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).Build();
        var style = new DrawingStrokeStyle(2);
        var styleError = Assert.ThrowsExactly<ArgumentNullException>(() => line.StrokeToPath(null!));
        Assert.AreEqual("style", styleError.ParamName);
        var flatteningError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            line.StrokeToPath(style, flatteningTolerance: 0));
        Assert.AreEqual("flatteningTolerance", flatteningError.ParamName);
        var topologyError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            line.StrokeToPath(style, topologyTolerance: double.PositiveInfinity));
        Assert.AreEqual("topologyTolerance", topologyError.ParamName);
        var centerlineBudgetError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            line.StrokeToPath(style, maximumCenterlineSegments: 0));
        Assert.AreEqual("maximumCenterlineSegments", centerlineBudgetError.ParamName);
        var primitiveBudgetError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            line.StrokeToPath(style, maximumPrimitiveSegments: 0));
        Assert.AreEqual("maximumPrimitiveSegments", primitiveBudgetError.ParamName);
        var intersectionBudgetError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            line.StrokeToPath(style, maximumIntersections: 0));
        Assert.AreEqual("maximumIntersections", intersectionBudgetError.ParamName);

        var polyline = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(5, 0).LineTo(10, 0).Build();
        var centerlineError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            polyline.StrokeToPath(style, maximumCenterlineSegments: 1));
        StringAssert.Contains(centerlineError.Message, "maximumCenterlineSegments");

        var primitiveError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            line.StrokeToPath(new DrawingStrokeStyle(4, DrawingLineCap.Round),
                flatteningTolerance: 0.001, maximumPrimitiveSegments: 4));
        StringAssert.Contains(primitiveError.Message, "maximumPrimitiveSegments");

        var intersectionError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            line.StrokeToPath(style, maximumIntersections: 1));
        StringAssert.Contains(intersectionError.Message, "maximumIntersections");
    }

    [TestMethod]
    public void GeometryConvenienceApiPublishesStableParameterNames()
    {
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.QuadraticTo),
            new[] { typeof(double), typeof(double), typeof(double), typeof(double) },
            "controlX", "controlY", "x", "y");
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.ArcTo),
            new[] { typeof(double), typeof(double), typeof(double), typeof(double), typeof(double) },
            "centerX", "centerY", "radius", "startAngle", "sweepAngle");
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.EllipticalArcTo),
            Enumerable.Repeat(typeof(double), 7).ToArray(),
            "centerX", "centerY", "radiusX", "radiusY", "rotation", "startAngle", "sweepAngle");
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.AddRectangle),
            new[] { typeof(Rect) }, "bounds");
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.AddEllipse),
            new[] { typeof(Rect) }, "bounds");
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.AddRoundedRectangle),
            new[] { typeof(Rect), typeof(double) }, "bounds", "radius");
        AssertParameterNames(typeof(DrawingPathBuilder), nameof(DrawingPathBuilder.AddRoundedRectangle),
            new[] { typeof(Rect), typeof(CornerRadius) }, "bounds", "cornerRadius");
        AssertParameterNames(typeof(DrawingPath), nameof(DrawingPath.StrokeToPath),
            new[] { typeof(DrawingStrokeStyle), typeof(double), typeof(double), typeof(int), typeof(int), typeof(int) },
            "style", "flatteningTolerance", "topologyTolerance", "maximumCenterlineSegments",
            "maximumPrimitiveSegments", "maximumIntersections");
    }

    [TestMethod]
    public void GetPointAtDistanceAcceptsExactGetLengthForIssue1Cubic()
    {
        var path = new DrawingPathBuilder()
            .MoveTo(167.5, 116)
            .CubicTo(207.5, 116, 165, 167, 205, 167)
            .Build();
        var length = path.GetLength();
        var snapshot = path.CreateGeometrySnapshot();

        Assert.AreEqual(length, snapshot.Length);

        var direct = path.GetPointAtDistance(length);
        var fromSnapshot = snapshot.GetPointAtDistance(snapshot.Length);

        Assert.AreEqual(205d, direct.Position.X, 1e-12);
        Assert.AreEqual(167d, direct.Position.Y, 1e-12);
        AssertSample(direct, fromSnapshot.Position, fromSnapshot.Tangent, fromSnapshot.FigureIndex, 0d);
        Assert.AreEqual(fromSnapshot.Distance, direct.Distance);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.GetPointAtDistance(Math.BitIncrement(length)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => snapshot.GetPointAtDistance(Math.BitIncrement(length)));
    }

    [TestMethod]
    public void GetPointAtDistanceMatchesSnapshotAcross2000RandomCubicsAndPathShapes()
    {
        var random = new Random(20270101);
        for (var i = 0; i < 2000; i++)
        {
            var x0 = random.NextDouble() * 500 - 250;
            var y0 = random.NextDouble() * 500 - 250;
            var c1x = random.NextDouble() * 500 - 250;
            var c1y = random.NextDouble() * 500 - 250;
            var c2x = random.NextDouble() * 500 - 250;
            var c2y = random.NextDouble() * 500 - 250;
            var x1 = random.NextDouble() * 500 - 250;
            var y1 = random.NextDouble() * 500 - 250;
            if (Math.Abs(x1 - x0) < 1e-3 && Math.Abs(y1 - y0) < 1e-3) x1 += 10;

            var path = new DrawingPathBuilder()
                .MoveTo(x0, y0)
                .CubicTo(c1x, c1y, c2x, c2y, x1, y1)
                .Build();
            var length = path.GetLength();
            var snapshot = path.CreateGeometrySnapshot();

            Assert.AreEqual(length, snapshot.Length, $"Length mismatch on curve {i}.");

            var endDirect = path.GetPointAtDistance(length);
            var endSnapshot = snapshot.GetPointAtDistance(snapshot.Length);
            Assert.AreEqual(x1, endDirect.Position.X, 1e-9, $"End X mismatch on curve {i}.");
            Assert.AreEqual(y1, endDirect.Position.Y, 1e-9, $"End Y mismatch on curve {i}.");
            AssertSample(endDirect, endSnapshot.Position, endSnapshot.Tangent, endSnapshot.FigureIndex, 0d);
            Assert.AreEqual(endSnapshot.Distance, endDirect.Distance);

            var mid = length * 0.5;
            var midDirect = path.GetPointAtDistance(mid);
            var midSnapshot = snapshot.GetPointAtDistance(mid);
            AssertSample(midDirect, midSnapshot.Position, midSnapshot.Tangent, midSnapshot.FigureIndex, 0d);
            Assert.AreEqual(midSnapshot.Distance, midDirect.Distance);

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.GetPointAtDistance(Math.BitIncrement(length)));
        }

        // Line, closed, multi-segment / multi-figure (including zero-length segment), and empty paths
        var line = new DrawingPathBuilder().MoveTo(10, 20).LineTo(110, 20).Build();
        AssertExactEndAndErrors(line, new Point(110, 20), new Point(1, 0), 0);

        var closed = new DrawingPathBuilder().MoveTo(0, 0).LineTo(3, 0).LineTo(3, 4).Close().Build();
        AssertExactEndAndErrors(closed, new Point(0, 0), new Point(-0.6, -0.8), 0);

        var multi = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(0, 0).LineTo(10, 0).CubicTo(20, 0, 20, 10, 30, 10)
            .MoveTo(50, 50).LineTo(50, 80).CubicTo(60, 90, 80, 90, 90, 80).Close()
            .Build();
        var multiSnap = multi.CreateGeometrySnapshot();
        var multiLen = multi.GetLength();
        Assert.AreEqual(multiLen, multiSnap.Length);
        var multiEndDirect = multi.GetPointAtDistance(multiLen);
        var multiEndSnap = multiSnap.GetPointAtDistance(multiSnap.Length);
        Assert.AreEqual(50d, multiEndDirect.Position.X, 1e-12);
        Assert.AreEqual(50d, multiEndDirect.Position.Y, 1e-12);
        AssertSample(multiEndDirect, multiEndSnap.Position, multiEndSnap.Tangent, multiEndSnap.FigureIndex, 0d);
        Assert.AreEqual(1, multiEndDirect.FigureIndex);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => multi.GetPointAtDistance(Math.BitIncrement(multiLen)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => multi.GetPointAtDistance(-1e-12));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => multi.GetPointAtDistance(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => multi.GetPointAtDistance(double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => multi.GetPointAtDistance(double.NegativeInfinity));

        var empty = new DrawingPathBuilder().Build();
        Assert.AreEqual(0d, empty.GetLength());
        Assert.ThrowsExactly<InvalidOperationException>(() => empty.GetPointAtDistance(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => empty.GetPointAtDistance(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => empty.GetPointAtDistance(double.NaN));
    }

    private static void AssertExactEndAndErrors(DrawingPath path, Point expectedEnd, Point expectedTangent, int expectedFigure)
    {
        var length = path.GetLength();
        var snapshot = path.CreateGeometrySnapshot();
        Assert.AreEqual(length, snapshot.Length);

        var direct = path.GetPointAtDistance(length);
        var snap = snapshot.GetPointAtDistance(snapshot.Length);
        AssertSample(direct, expectedEnd, expectedTangent, expectedFigure, 1e-12);
        AssertSample(direct, snap.Position, snap.Tangent, snap.FigureIndex, 0d);
        Assert.AreEqual(snap.Distance, direct.Distance);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.GetPointAtDistance(Math.BitIncrement(length)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.GetPointAtDistance(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.GetPointAtDistance(double.NaN));
    }

    private static void AssertParameterNames(Type type, string methodName, Type[] parameterTypes,
        params string[] expectedNames)
    {
        var method = type.GetMethod(methodName, parameterTypes);
        Assert.IsNotNull(method, $"Missing public method {type.Name}.{methodName}.");
        CollectionAssert.AreEqual(expectedNames,
            method.GetParameters().Select(parameter => parameter.Name).ToArray());
    }

    private static void AssertSample(DrawingPathSample sample, Point position, Point tangent,
        int figureIndex, double tolerance = 1e-12)
    {
        Assert.AreEqual(position.X, sample.Position.X, tolerance);
        Assert.AreEqual(position.Y, sample.Position.Y, tolerance);
        Assert.AreEqual(tangent.X, sample.Tangent.X, tolerance);
        Assert.AreEqual(tangent.Y, sample.Tangent.Y, tolerance);
        Assert.AreEqual(figureIndex, sample.FigureIndex);
    }

    private static DrawingPath RectanglePath(double x, double y, double width, double height) =>
        new DrawingPathBuilder()
            .MoveTo(x, y).LineTo(x + width, y).LineTo(x + width, y + height)
            .LineTo(x, y + height).Close()
            .Build();
}
