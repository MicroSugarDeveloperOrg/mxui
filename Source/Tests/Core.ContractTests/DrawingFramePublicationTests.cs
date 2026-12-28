using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFramePublicationTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SuccessfulPublicationAttachesBeforeRetiringPrevious(bool hasPrevious)
    {
        var previous = hasPrevious ? new object() : null;
        var next = new object();
        var visuals = new List<object>();
        if (previous != null) visuals.Add(previous);

        DrawingFramePublication.Replace(previous, next,
            visual => visuals.Add(visual),
            visual =>
            {
                Assert.IsTrue(visuals.Contains(next));
                Assert.AreSame(previous, visual);
                visuals.Remove(visual);
            });

        CollectionAssert.AreEqual(new[] { next }, visuals);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedAttachPreservesPreviousAndRemovesCandidate(bool mutateBeforeThrow)
    {
        var previous = new object();
        var next = new object();
        var visuals = new List<object> { previous };
        var expected = new InvalidOperationException("attach failed");
        var displayed = previous;

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            DrawingFramePublication.Replace(previous, next,
                visual =>
                {
                    if (mutateBeforeThrow) visuals.Add(visual);
                    throw expected;
                }, visual => visuals.Remove(visual));
            displayed = next;
        });

        Assert.AreSame(expected, error);
        Assert.AreSame(previous, displayed);
        CollectionAssert.AreEqual(new[] { previous }, visuals);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedRetirementAttemptsRollbackAndPreservesFirstError(bool rollbackFails)
    {
        var previous = new object();
        var next = new object();
        var visuals = new List<object> { previous };
        var expected = new InvalidOperationException("retirement failed");
        var rollbackAttempted = false;
        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingFramePublication.Replace(previous, next, visual => visuals.Add(visual),
                visual =>
                {
                    if (ReferenceEquals(visual, previous)) throw expected;
                    rollbackAttempted = true;
                    if (rollbackFails) throw new ApplicationException("rollback failed");
                    visuals.Remove(visual);
                }));

        Assert.AreSame(expected, error);
        Assert.IsTrue(rollbackAttempted);
        Assert.IsTrue(visuals.Contains(previous));
        Assert.AreEqual(rollbackFails, visuals.Contains(next));
    }
}
