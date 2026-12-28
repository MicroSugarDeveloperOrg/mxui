using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DomContentIdentityTests
{
    [TestMethod]
    public void OwnContentTracksMutationClipAndSizeWithoutFreezingDescendants()
    {
        var identities = new DomContentIdentities();
        using var parent = new DrawingBorder { Width = 100, Height = 20 };
        using var text = new DrawingTextBlock { Text = "before" }; parent.Child = text;
        parent.Measure(100, 20); parent.Arrange(new(0, 0, 100, 20));
        var own = (IDrawingRenderRevision)parent; var child = (IDrawingRenderRevision)text;
        var p = identities.Get(parent, own.DrawingContentVersion, null); var pToken = p.Token;
        var c = identities.Get(text, child.DrawingContentVersion, null); var oldToken = c.Token; c.Empty = true;
        Assert.AreSame(c, identities.Get(text, child.DrawingContentVersion, null)); Assert.IsTrue(c.Empty);
        text.Foreground = Brushes.Red;
        Assert.AreNotEqual(oldToken, identities.Get(text, child.DrawingContentVersion, null).Token); Assert.IsFalse(c.Empty);
        Assert.AreEqual(pToken, identities.Get(parent, own.DrawingContentVersion, null).Token, "Child changes do not change the parent's own ink token.");
        var clip = new DrawingPath([]); oldToken = c.Token;
        identities.Get(text, child.DrawingContentVersion, clip); Assert.AreNotEqual(oldToken, c.Token);
        oldToken = c.Token; text.Arrange(new(0, 0, 80, 20));
        identities.Get(text, child.DrawingContentVersion, clip); Assert.AreNotEqual(oldToken, c.Token);
    }

    [TestMethod]
    public void BatchedReplayRequiresThePreviousSuccessfulFrameAndSameHostEpoch()
    {
        var identities = new DomContentIdentities(); using var element = new DrawingBorder();
        identities.SetHostEpoch(10);
        var entry = identities.Get(element, 1, null); entry.RetainedFrame = 4;
        Assert.IsTrue(entry.CanReplay(4));
        entry.RetainedFrame = 5; // Recording/replay attempted in a frame that later aborts.
        Assert.IsFalse(entry.CanReplay(4), "An aborted future frame is not a publication proof.");
        Assert.IsFalse(entry.CanReplay(6), "An intervening successful frame may have retired this entry.");
        identities.Get(element, 2, null); Assert.IsFalse(entry.CanReplay(5));
        identities.SetHostEpoch(11);
        var next = identities.Get(element, 2, null);
        Assert.AreNotEqual(entry.Id, next.Id); Assert.IsFalse(next.CanReplay(0));
    }

    [TestMethod]
    public void ViewportResizeRetainsKeysButInvalidatesRecordedContent()
    {
        var identities = new DomContentIdentities();
        using var element = new DrawingBorder();
        identities.SetEnvironment(new(new Size(300, 200), 300, 200, 1, 4));
        identities.SetHostEpoch(7);
        var first = identities.Get(element, 1, null);
        var token = first.Token; first.Empty = true; first.RetainedFrame = 3;
        identities.SetEnvironment(new(new Size(600, 400), 600, 400, 1, 4));
        identities.SetHostEpoch(7);
        var resized = identities.Get(element, 1, null);
        Assert.AreSame(first, resized, "A resized surface still owns the same DOM nodes.");
        Assert.AreNotEqual(token, resized.Token, "Recorded groups still need the new viewport geometry.");
        Assert.IsFalse(resized.Empty); Assert.IsFalse(resized.CanReplay(3));
    }

    [TestMethod]
    public void HostMetricAndGenerationChangesCannotReuseOldIdentities()
    {
        var identities = new DomContentIdentities(); using var element = new DrawingBorder();
        identities.SetEnvironment(new(new Size(300, 200), 300, 200, 1, 0));
        var first = identities.Get(element, 1, null);
        identities.SetEnvironment(new(new Size(300, 200), 300, 200, 1, 0));
        Assert.AreSame(first, identities.Get(element, 1, null));
        identities.SetEnvironment(new(new Size(300, 200), 300, 200, 1, 1.5, 0));
        var second = identities.Get(element, 1, null); Assert.AreNotEqual(first.Id, second.Id);
        identities.Clear(); Assert.AreNotEqual(second.Id, identities.Get(element, 1, null).Id);
    }
}
