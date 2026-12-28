using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStateStackTests
{
    public TestContext TestContext { get; set; } = null!;

    private sealed class NativeProbe
    {
        public int Saves, Restores, Applies;
        public int Save() => ++Saves;
        public void Restore(int value) => Restores += value;
    }

    [TestMethod]
    public void DeferredNestedInkOnlyScopesEmitNoNativeStatesAndMutationRestoresItsOwnScope()
    {
        var calls = new List<string>(); var native = new Stack<int>(); var position = 0;
        var stack = new DrawingStateStack(static () => { });
        IDrawingState Save() => stack.SaveDeferred(calls,
            _ => { native.Push(position); calls.Add("save"); },
            _ => { position = native.Pop(); calls.Add("restore"); });
        var outer = Save();
        for (var i = 0; i < 100; i++) using (Save()) { /* Drawing ink does not alter transform/clip. */ }
        Assert.AreEqual(0, calls.Count);
        using (Save())
        {
            stack.Concat(DrawingTransform.Translation(7, 0), () => position += 7);
            stack.Materialize(); // A clip in the same scope reuses the save.
            using (Save()) stack.Concat(DrawingTransform.Translation(3, 0), () => position += 3);
            Assert.AreEqual(7, position);
        }
        Assert.AreEqual(0, position);
        stack.Concat(DrawingTransform.Translation(2, 0), () => position += 2);
        Assert.AreEqual(2, position);
        outer.Dispose(); Assert.AreEqual(0, position);
        CollectionAssert.AreEqual(new[] { "save", "save", "restore", "restore", "save", "restore" }, calls);
        outer.Dispose(); stack.Close(); Assert.AreEqual(6, calls.Count);
    }

    [TestMethod]
    public void DeferredStatesPreserveValidationLifoFailureRetryAndLayerBarriers()
    {
        var saves = 0; var fail = true; var calls = new List<string>();
        var stack = new DrawingStateStack(static () => { });
        var outer = stack.SaveDeferred(calls, target =>
        { if (fail) throw new InvalidOperationException("save"); saves++; target.Add("save"); }, target => target.Add("restore"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stack.Concat(new(double.NaN, 0, 0, 1, 0, 0), () => { }));
        Assert.AreEqual(0, saves);
        Assert.ThrowsExactly<InvalidOperationException>(() => stack.Materialize());
        fail = false;
        using (stack.Save(() => { calls.Add("layer"); return () => calls.Add("pop"); }))
        {
            stack.Materialize(); Assert.AreEqual(0, saves, "An eager layer already owns its state.");
            Assert.ThrowsExactly<InvalidOperationException>(outer.Dispose);
        }
        stack.Materialize(); stack.Materialize(); Assert.AreEqual(1, saves);
        stack.Close(); outer.Dispose();
        CollectionAssert.AreEqual(new[] { "layer", "pop", "save", "restore" }, calls);
    }

    [TestMethod]
    public void TypedStatesMixWithCallbackStatesAndCloseContinuesAfterErrors()
    {
        var calls = new List<int>(); var stack = new DrawingStateStack(static () => { });
        var first = stack.Save(calls, static _ => 1, static (target, value) => target.Add(value));
        var second = stack.Save(() => () => calls.Add(2));
        var third = stack.Save(calls, static _ => 3, static (target, value) =>
        { target.Add(value); throw new InvalidOperationException("restore failed"); });
        Assert.ThrowsExactly<InvalidOperationException>(first.Dispose);
        Assert.ThrowsExactly<AggregateException>(stack.Close);
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, calls);
        first.Dispose(); second.Dispose(); third.Dispose(); stack.Close();
        Assert.AreEqual(3, calls.Count);
    }

    [TestMethod]
    public void TypedFailedSaveApplyAndAccessDoNotCommitState()
    {
        var denied = false; var native = new NativeProbe();
        var stack = new DrawingStateStack(() => { if (denied) throw new InvalidOperationException("Access denied."); });
        denied = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => stack.Save(native, static target => target.Save(), static (target, saved) => target.Restore(saved)));
        Assert.AreEqual(0, native.Saves);
        denied = false;
        Assert.ThrowsExactly<InvalidOperationException>(() => stack.Save<NativeProbe, int>(native,
            static target => { target.Save(); throw new InvalidOperationException("Save failed."); },
            static (target, saved) => target.Restore(saved)));
        // A throwing backend must roll back its own save; the managed stack has no new lease.
        stack.Close(); Assert.AreEqual(0, native.Restores);
        using var scope = stack.Save(native, static target => target.Save(), static (target, saved) => target.Restore(saved));
        Assert.ThrowsExactly<InvalidOperationException>(() => stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), native,
            static (_, _) => throw new InvalidOperationException("Apply failed.")));
        stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), native, static (target, _) => target.Applies++);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), native, static (target, _) => target.Applies++));
        Assert.AreEqual(1, native.Applies);
        scope.Dispose();
        stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), native, static (target, _) => target.Applies++);
        Assert.AreEqual(2, native.Applies);
    }

    [TestMethod]
    public void DisposedTypedLeaseCannotConsumeANewerState()
    {
        var native = new NativeProbe(); var stack = new DrawingStateStack(static () => { });
        var first = stack.Save(native, static target => target.Save(), static (target, saved) => target.Restore(saved));
        first.Dispose();
        var second = stack.Save(native, static target => target.Save(), static (target, saved) => target.Restore(saved));
        first.Dispose(); Assert.AreEqual(1, native.Restores);
        second.Dispose(); Assert.AreEqual(3, native.Restores);
    }

    [TestMethod, TestCategory("Performance")]
    public void TypedSaveAndTransformAvoidCapturedCallbackAllocation()
    {
        long Measure(bool typed)
        {
            var native = new NativeProbe(); var stack = new DrawingStateStack(static () => { });
            Action<DrawingTransform> concat = value => stack.Concat(value, () => native.Applies++);
            Func<Action> save = () => { var saved = native.Save(); return () => native.Restore(saved); };
            void Iteration()
            {
                using var state = typed
                    ? stack.Save(native, static target => target.Save(), static (target, saved) => target.Restore(saved))
                    : stack.Save(save);
                if (typed) stack.Concat(DrawingTransform.Translation(1, 0), native, static (target, _) => target.Applies++);
                else concat(DrawingTransform.Translation(1, 0));
            }
            Iteration(); var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 1000; index++) Iteration();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        var typed = Measure(true); var callbacks = Measure(false);
        Assert.IsTrue(typed < callbacks * 0.8, $"Typed state payloads must save allocation: {typed}B vs {callbacks}B.");
        TestContext.WriteLine($"1000 save/transform/restore operations, managed state only: typed={typed}B, captured callbacks={callbacks}B. Not a native/browser frame benchmark.");
    }
    [TestMethod]
    public void CloseUnwindsAllScopesEvenWhenRestoreThrows()
    {
        var calls = new List<int>();
        var stack = new DrawingStateStack(() => { });
        var first = stack.Save(() => () => calls.Add(1));
        var second = stack.Save(() => () => { calls.Add(2); throw new InvalidOperationException("restore failed"); });
        Assert.ThrowsExactly<AggregateException>(() => stack.Close());
        CollectionAssert.AreEqual(new[] { 2, 1 }, calls);
        first.Dispose(); second.Dispose(); stack.Close();
        Assert.AreEqual(2, calls.Count);
    }
    [TestMethod]
    public void FailedSaveDoesNotPushAndOutOfOrderDisposeDoesNotConsume()
    {
        var stack = new DrawingStateStack(() => { });
        var restores = 0;
        var first = stack.Save(() => () => restores++);
        Assert.ThrowsExactly<InvalidOperationException>(() => stack.Save(() => throw new InvalidOperationException()));
        var second = stack.Save(() => () => restores++);
        Assert.ThrowsExactly<InvalidOperationException>(() => first.Dispose());
        Assert.AreEqual(0, restores);
        second.Dispose(); first.Dispose();
        Assert.AreEqual(2, restores);
    }
    [TestMethod]
    public void InvalidCompositionDoesNotCallBackendAndRestoreResetsTransform()
    {
        var stack = new DrawingStateStack(() => { });
        var scope = stack.Save(() => () => { });
        var applied = 0;
        stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), () => applied++);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), () => applied++));
        Assert.AreEqual(1, applied);
        scope.Dispose();
        stack.Concat(DrawingTransform.Translation(double.MaxValue, 0), () => applied++);
        Assert.AreEqual(2, applied);
    }
}
