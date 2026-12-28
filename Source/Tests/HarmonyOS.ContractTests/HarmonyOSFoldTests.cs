using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.HarmonyOS;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

/// <summary>Creases of a foldable screen as layout features of a window.</summary>
[TestClass]
[DoNotParallelize]
public sealed class HarmonyOSFoldTests
{
    [TestInitialize]
    public void Start()
    {
        if (!MxuiApplication.IsInitialized)
            ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().Build();
        HarmonyOSContext.ResetForTests();
        HarmonyOSArkUI.Backend = null;
    }

    [TestCleanup]
    public void Stop() => HarmonyOSContext.ResetForTests();

    // display.FoldStatus
    private const int Expanded = 1, Folded = 2, HalfFolded = 3, BothExpanded = 11, FirstHalf = 13, SecondHalf = 21, BothHalf = 23, OnlySecondHalf = 22;

    // An inner screen of 2224 x 2496. Before API 20 the system describes its crease for the landscape orientation only.
    private const string FixedCrease = ",0,1064,2496,171";

    private static HarmonyOSWindow Window(int width, int height, double density = 2)
        => new(windowId: 7, widthPx: width, heightPx: height, density: density);

    private static WindowLayoutFeature[] Read(HarmonyOSWindow window, string report)
    {
        window.UpdateFold(report);
        return window.LayoutFeatures!;
    }

    [TestMethod]
    public void AHalfFoldedScreenDividesTheWindowAlongTheCreaseInEveryOrientation()
    {
        using var landscape = Window(2496, 2224);
        var feature = Read(landscape, $"{HalfFolded},0,2496,2224,0,0{FixedCrease}").Single();
        Assert.AreEqual(new Rect(0, 532, 1248, 85.5), feature.Bounds);
        Assert.AreEqual(WindowDivisionAxis.Horizontal, feature.Division);
        Assert.AreEqual(WindowFoldPosture.HalfOpened, feature.Posture);
        Assert.IsTrue(feature.ReserveDivisionBounds);
        Assert.IsFalse(feature.IsOccluding);

        using var portrait = Window(2224, 2496);
        feature = Read(portrait, $"{HalfFolded},0,2224,2496,0,0{FixedCrease}").Single();
        Assert.AreEqual(new Rect(532, 0, 85.5, 1248), feature.Bounds, "The old call does not turn with the screen.");
        Assert.AreEqual(WindowDivisionAxis.Vertical, feature.Division);

        // API 20 reports it for the present orientation, whatever its length is.
        Assert.AreEqual(feature, Read(portrait, $"{HalfFolded},1,2224,2496,0,0,1064,0,171,2496").Single());
        Assert.AreEqual(new Rect(500, 10, 100, 100), Read(portrait, $"{HalfFolded},1,2224,2496,0,0,1000,20,200,200").Single().Bounds);
    }

    [TestMethod]
    public void AFlatScreenHasACreaseWithoutADivisionAndAFoldedOneHasNone()
    {
        using var window = Window(2224, 2496);
        var feature = Read(window, $"{Expanded},0,2224,2496,0,0{FixedCrease}").Single();
        Assert.AreEqual(WindowFoldPosture.Flat, feature.Posture);
        Assert.IsNull(feature.Division);
        Assert.IsFalse(feature.ReserveDivisionBounds);

        // The outer screen is about as long as the inner one, and the crease is not on it.
        Assert.IsEmpty(Read(window, $"{Folded},0,1080,2504,0,0{FixedCrease}"));
        Assert.IsEmpty(Read(window, $"{HalfFolded},0,1080,1900,0,0{FixedCrease}"));
        Assert.IsEmpty(Read(window, $"0,0,2224,2496,0,0{FixedCrease}"));
    }

    [TestMethod]
    public void TheCreaseIsPlacedInTheWindowAndLeftOutWhenItDoesNotCrossIt()
    {
        string Report(int left, int top) => $"{HalfFolded},1,2224,2496,{left},{top},1064,0,171,2496";
        using var right = Window(1000, 2496);
        Assert.IsEmpty(Read(right, Report(1235, 0)), "Split screen, right of the crease.");
        Assert.AreEqual(new Rect(0, 0, 17.5, 1248), Read(right, Report(1200, 0)).Single().Bounds, "Only the part inside.");

        using var floating = Window(1200, 1600);
        Assert.AreEqual(new Rect(232, 0, 85.5, 800), Read(floating, Report(600, 300)).Single().Bounds);
        Assert.AreEqual(new Rect(132, 0, 85.5, 800), Read(floating, Report(800, 300)).Single().Bounds, "The window was moved.");
        Assert.IsEmpty(Read(floating, $"{HalfFolded},0,2224,2496,600,300"), "On another screen.");
    }

    [TestMethod]
    [DataRow(BothExpanded, WindowFoldPosture.Flat, WindowFoldPosture.Flat)]
    [DataRow(FirstHalf, WindowFoldPosture.HalfOpened, WindowFoldPosture.Flat)]
    [DataRow(SecondHalf, WindowFoldPosture.Flat, WindowFoldPosture.HalfOpened)]
    [DataRow(BothHalf, WindowFoldPosture.HalfOpened, WindowFoldPosture.HalfOpened)]
    public void AScreenWithTwoAxesReportsBothCreases(int status, WindowFoldPosture first, WindowFoldPosture second)
    {
        using var window = Window(3184, 2232);
        foreach (var creases in new[] { "1,3184,2232,0,0,1008,0,128,2232,2096,0,128,2232", "0,3184,2232,0,0,0,1008,2232,128,0,2096,2232,128" })
        {
            var features = Read(window, $"{status},{creases}");
            Assert.HasCount(2, features);
            Assert.AreEqual((504d, 1048d), (features[0].Bounds.X, features[1].Bounds.X));
            Assert.AreEqual((first, second), (features[0].Posture!.Value, features[1].Posture!.Value));
            for (int i = 0; i < 2; i++)
                Assert.AreEqual(features[i].Posture == WindowFoldPosture.HalfOpened ? WindowDivisionAxis.Vertical : null, features[i].Division);
        }
    }

    [TestMethod]
    public void AScreenWithTwoAxesThatShowsTwoPanelsReportsTheOneCreaseBetweenThem()
    {
        using var window = Window(2048, 2232);
        const string both = ",0,2048,2232,0,0,0,1008,2232,128,0,2224,2232,128";
        Assert.AreEqual(WindowFoldPosture.HalfOpened, Read(window, HalfFolded + both).Single().Posture);
        Assert.AreEqual(504, window.LayoutFeatures!.Single().Bounds.X);
        Assert.AreEqual(WindowFoldPosture.Flat, Read(window, Expanded + both).Single().Posture);
        Assert.AreEqual(WindowFoldPosture.HalfOpened, Read(window, OnlySecondHalf + both).Single().Posture, "Only the second axis is open.");
    }

    [TestMethod]
    public void TheApplicationIsToldOnlyWhenACreaseInTheWindowChanges()
    {
        var native = Window(2224, 2496);
        HarmonyOSContext.Windows.Register(native, makePrimary: true);
        using var view = new Window();
        var environment = view.GetWindowEnvironment();
        var seen = new List<WindowEnvironmentSnapshot>();
        environment.Refresh();
        Assert.IsNull(environment.Current.LayoutFeatures, "Nothing is known without a report.");
        environment.Changed += (_, args) => seen.Add(args.Current);
        int raised = 0;
        native.FoldChanged += () => raised++;

        native.UpdateFold("");
        native.UpdateFold("3,0,broken");
        Assert.AreEqual(0, raised);
        Assert.IsNull(environment.Refresh().LayoutFeatures);

        // This is how the report arrives from the host.
        Assert.IsTrue(HarmonyOSAsyncRequests.Complete(HarmonyOSAsyncRequests.FoldReport, 7, $"{Expanded},0,2224,2496,0,0{FixedCrease}"));
        Assert.IsFalse(HarmonyOSAsyncRequests.Complete(HarmonyOSAsyncRequests.FoldReport, 8, $"{Expanded},0,2224,2496,0,0{FixedCrease}"), "That window has closed.");
        native.UpdateFold($"{Expanded},1,2224,2496,0,0,1064,0,171,2496");
        Assert.AreEqual(1, raised, "The same crease told in another way.");
        Assert.HasCount(1, seen);

        native.UpdateFold($"{HalfFolded},0,2224,2496,0,0{FixedCrease}");
        Assert.HasCount(2, seen);
        Assert.IsFalse(seen[1].IsHorizontallyHalfOpened);
        var panes = seen[1].ContentBounds!.Value;
        Assert.AreEqual(new Rect(0, 0, 532, panes.Height), seen[1].GetUsableContentRegion(new Rect(0, 0, panes.Width, panes.Height), new Point(1, 1)));
        Assert.AreEqual(617.5, seen[1].GetUsableContentRegion(new Rect(0, 0, panes.Width, panes.Height), new Point(1000, 1)).X);

        native.UpdateMetrics(2496, 2224, 2);
        native.UpdateFold($"{HalfFolded},0,2496,2224,0,0{FixedCrease}");
        Assert.IsTrue(environment.Current.IsHorizontallyHalfOpened, "Turned.");

        raised = 0;
        native.UpdateFold(null);
        Assert.AreEqual(1, raised, "A failed query leaves no stale crease.");
        Assert.IsNull(environment.Current.LayoutFeatures);
    }
}
