using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class IndependentContentTransactionTests
{
    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)]
    public void EveryFailureRetainsTheWholeOldFrameAndUnlocksAllLayers(int phase)
    {
        using var a = new Layer(); using var b = new Layer(); var commits = 0; var aborted = false;
        var error = new FormatException("injected");
        var updates = new[] { new IndependentCompositionContentUpdate(a, _ => { }), new IndependentCompositionContentUpdate(b, _ => { }) };
        PreparedCompositionContent Prepare(Layer layer, IndependentCompositionContentUpdate _)
        {
            if (ReferenceEquals(layer, b) && phase == 0) throw error;
            layer.Locked = true;
            return new(() => { Assert.IsTrue(a.Locked && b.Locked); if (ReferenceEquals(layer, b) && phase == 1) throw error; },
                () => { if (ReferenceEquals(layer, b) && phase == 2) throw error; },
                () => { layer.Value = 2; if (ReferenceEquals(layer, b) && phase == 3) throw error; },
                () => layer.Value = 1, () => { }, () => layer.Locked = false);
        }
        Assert.AreSame(error, Assert.ThrowsExactly<FormatException>(() => IndependentCompositionContentTransaction.Run(updates,
            layer => (Layer)layer, Prepare, action => { action(); if (++commits == 1 && phase == 4) throw error; }, () => aborted = true)));
        Assert.AreEqual(1, a.Value); Assert.AreEqual(1, b.Value);
        Assert.IsFalse(a.Locked || b.Locked || aborted);
    }

    [TestMethod]
    public void DuplicateAliasesAreRejectedBeforePreparationAndRollbackFailureAborts()
    {
        using var a = new Layer(); var prepared = 0; var aborted = false;
        PreparedCompositionContent Prepare(Layer layer, IndependentCompositionContentUpdate _)
        { prepared++; return new(() => { }, () => { }, () => throw new FormatException("publish"), () => throw new InvalidOperationException("rollback"), () => { }, () => { }); }
        var update = new IndependentCompositionContentUpdate(a, _ => { });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionContentUpdate(a, _ => { }, new(double.NaN, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionContentUpdate(a, _ => { }, new(1, 5)));
        Assert.ThrowsExactly<ArgumentException>(() => IndependentCompositionContentTransaction.Run(new[] { update, update }, _ => a, Prepare, action => action(), () => aborted = true));
        Assert.AreEqual(0, prepared);
        Assert.ThrowsExactly<AggregateException>(() => IndependentCompositionContentTransaction.Run(new[] { update }, _ => a, Prepare, action => action(), () => aborted = true));
        Assert.IsTrue(aborted);
    }

    [TestMethod]
    public void SuccessfulBatchPreparesAllBeforePublishingAndCommitsOnce()
    {
        using var a = new Layer(); using var b = new Layer(); var painted = 0; var commits = 0;
        var updates = new[] { new IndependentCompositionContentUpdate(a, _ => { }), new IndependentCompositionContentUpdate(b, _ => { }) };
        IndependentCompositionContentTransaction.Run(updates, layer => (Layer)layer, (layer, _) => new(
            () => { Assert.AreEqual(1, a.Value); Assert.AreEqual(1, b.Value); painted++; },
            () => Assert.AreEqual(2, painted), () => layer.Value = 2, () => layer.Value = 1, () => { }, () => { }),
            action => { action(); commits++; }, () => Assert.Fail("No abort expected."));
        Assert.AreEqual(1, commits); Assert.AreEqual(2, a.Value); Assert.AreEqual(2, b.Value);
    }
    private sealed class Layer : IIndependentCompositionLayer
    {
        public int Value = 1; public bool Locked;
        public bool IsDisposed { get; private set; } public long Generation => 1; public Rect Bounds => new(0, 0, 10, 10); public Exception? LastCallbackError => null;
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
        public void SetValue(CompositionProperty<double> property, double value) => throw new NotSupportedException();
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation) => throw new NotSupportedException();
        public void Dispose() => IsDisposed = true;
    }
}
