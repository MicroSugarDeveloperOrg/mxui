using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>WinUI commits CompositionDrawingSurface updates every other Rendering callback
/// unless a XAML element changes in the same frame; only presented frames may touch XAML.</summary>
[TestClass]
public sealed class WinUICompositionCommitTests
{
    [TestMethod]
    public void PresentedFramesToggleOncePerFrameAndAlternatePhase()
    {
        var toggles = new List<bool>();
        var commit = new WinUICompositionCommit(toggles.Add);

        commit.BeginFrame();
        commit.MarkPresented();
        commit.MarkPresented();
        commit.EndFrame(commit: true);

        commit.BeginFrame();
        commit.MarkPresented();
        commit.EndFrame(commit: true);

        commit.BeginFrame();
        commit.MarkPresented();
        commit.EndFrame(commit: true);

        CollectionAssert.AreEqual(new[] { true, false, true }, toggles);
    }

    [TestMethod]
    public void IdleAndIndependentFramesNeverToggle()
    {
        var toggles = 0;
        var commit = new WinUICompositionCommit(_ => toggles++);

        for (var i = 0; i < 10; i++)
        {
            commit.BeginFrame();
            commit.EndFrame(commit: true);
        }

        Assert.AreEqual(0, toggles);
    }

    [TestMethod]
    public void UnavailableHiddenResetOrOutsideFrameNeverToggle()
    {
        var toggles = 0;
        var commit = new WinUICompositionCommit(_ => toggles++);

        commit.MarkPresented();
        commit.EndFrame(commit: true);
        Assert.AreEqual(0, toggles);

        commit.BeginFrame();
        commit.MarkPresented();
        commit.EndFrame(commit: false);
        Assert.AreEqual(0, toggles);

        commit.BeginFrame();
        commit.MarkPresented();
        commit.Reset();
        commit.EndFrame(commit: true);
        Assert.AreEqual(0, toggles);

        // Next valid presented frame still works cleanly.
        commit.BeginFrame();
        commit.MarkPresented();
        commit.EndFrame(commit: true);
        Assert.AreEqual(1, toggles);
    }
}
