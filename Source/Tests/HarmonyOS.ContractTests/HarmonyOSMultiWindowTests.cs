using System.Text.Json;
using MicroSugar.Mxui.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

[TestClass, DoNotParallelize]
public sealed class HarmonyOSMultiWindowTests
{
    private readonly List<(string Command, string Payload)> _sent = [];
    private Func<string, long, string, int>? _previous;

    [TestInitialize]
    public void Start()
    {
        HarmonyOSContext.ResetForTests();
        _previous = HarmonyOSHostCommands.Send;
        HarmonyOSHostCommands.Send = (command, _, payload) => { _sent.Add((command, payload)); return 0; };
        HarmonyOSContext.Windows.Register(new HarmonyOSWindow(10, 0, 1000, 800, 2), makePrimary: true);
    }

    [TestCleanup]
    public void Stop()
    {
        HarmonyOSHostCommands.Send = _previous;
        HarmonyOSContext.ResetForTests();
    }

    private static HarmonyOSWindow Native(IWindow window) => ((WindowHandler)window.Handler!).PlatformView.View!;

    [TestMethod]
    public void SecondWindowOpensAsASubWindowAndFollowsTheSystem()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().UseMultiWindow().Build();
        using var main = new Window { Title = "Main" };
        Assert.AreEqual(10, Native(main).WindowId);
        using var tool = new Window { Title = "Tool \"1\"", Width = 200, Height = 100, Owner = main, StartPosition = StartPosition.CenterParent };
        var native = Native(tool);
        Assert.IsTrue(native.IsSecondary && native.WindowId < 0);
        int shown = 0, closed = 0;
        tool.Shown += (_, _) => shown++;
        tool.Closed += (_, _) => closed++;

        _sent.Clear();
        tool.Show();
        tool.Show();
        Assert.AreEqual("windowOpen", _sent.Single().Command);
        using (var json = JsonDocument.Parse(_sent[0].Payload))
        {
            var root = json.RootElement;
            Assert.AreEqual(native.WindowId, root.GetProperty("token").GetInt64());
            Assert.AreEqual("Tool \"1\"", root.GetProperty("title").GetString());
            Assert.AreEqual((400, 200), (root.GetProperty("width").GetInt32(), root.GetProperty("height").GetInt32()));
            Assert.IsTrue(root.GetProperty("center").GetBoolean());
        }
        Assert.AreEqual(0, shown, "The window is not visible before its page attaches.");

        Assert.IsTrue(HarmonyOSContext.Windows.CompleteOpen(native.WindowId, 21));
        var life = new ApplicationLifeCycle();
        life.AttachStage(21, 5, 400, 200, 2);
        Assert.AreEqual((21L, 1, 200d), (native.WindowId, shown, tool.ClientWidth));
        Assert.AreEqual(10, HarmonyOSContext.Windows.Primary!.WindowId);

        _sent.Clear();
        tool.Title = "Renamed";
        tool.Activate();
        CollectionAssert.AreEqual(new[] { ("windowTitle", "21,Renamed"), ("windowFocus", "21") }, _sent);

        tool.Closing += Keep;
        Assert.IsFalse(HarmonyOSContext.Windows.RequestClose(21));
        tool.Close();
        Assert.AreEqual(0, closed);
        tool.Closing -= Keep;
        Assert.IsTrue(HarmonyOSContext.Windows.RequestClose(21));
        life.DetachStage(21);
        Assert.AreEqual(1, closed);
        Assert.IsFalse(HarmonyOSContext.Windows.TryGet(21, out _));
        Assert.IsTrue(HarmonyOSContext.Windows.TryGet(10, out _));

        static void Keep(object? sender, WindowClosingEventArgs e) => e.Cancel = true;
    }

    [TestMethod]
    public void ClosingWhileTheSystemOpensRejectsTheLatePage()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().UseMultiWindow().Build();
        using var main = new Window();
        _ = Native(main);
        using var tool = new Window();
        long token = Native(tool).WindowId;
        tool.Show();
        tool.Close();
        Assert.IsFalse(HarmonyOSContext.Windows.CompleteOpen(token, 22));
        Assert.IsFalse(_sent.Any(item => item.Command == "windowClose"), "There is no system window to close yet.");
    }

    private static void Attach(ApplicationLifeCycle life, Window window, long id)
    {
        Assert.IsTrue(HarmonyOSContext.Windows.CompleteOpen(Native(window).WindowId, id));
        life.AttachStage(id, (nint)id, 400, 200, 2);
    }

    private string[] Commands(string command) => _sent.Where(item => item.Command == command).Select(item => item.Payload).ToArray();

    [TestMethod]
    public async Task DialogsBlockTheOtherWindowsUntilTheyClose()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().UseMultiWindow().Build();
        using var main = new Window(); var native = Native(main); var life = new ApplicationLifeCycle();
        MxuiApplication.SharedApplication.Windows.Register(main);
        life.AttachStage(10, 1, 1000, 800, 2); life.NotifyFocus(10, true);
        Assert.AreSame(main, MxuiApplication.SharedApplication.Windows.Active);
        int activated = 0, deactivated = 0, closing = 0, hidden = 0;
        main.Activated += (_, _) => activated++; main.Deactivated += (_, _) => deactivated++; main.Closing += (_, _) => closing++;

        _sent.Clear();
        using var dialog = new Window(); dialog.Hidden += (_, _) => hidden++;
        var result = dialog.ShowDialogAsync<string>();
        CollectionAssert.AreEqual(new[] { "10,1" }, Commands("windowBlock"));
        Assert.AreEqual("windowBlock", _sent[0].Command, "Blocked before the dialog opens.");
        Attach(life, dialog, 21);
        life.NotifyFocus(10, false); life.NotifyFocus(21, true);
        Assert.AreEqual((1, 0), (deactivated, activated));

        // Clicking, closing and Back go to the dialog.
        _sent.Clear();
        life.NotifyFocus(21, false); life.NotifyFocus(10, true);
        Assert.IsFalse(HarmonyOSContext.Windows.RequestClose(10));
        Assert.IsTrue(native.RequestBack());
        HarmonyOSContext.RedirectBlockedInput(10);
        main.Activate();
        CollectionAssert.AreEqual(Enumerable.Repeat("21", 5).ToArray(), Commands("windowFocus"));
        life.NotifyFocus(10, false); life.NotifyFocus(21, true);
        Assert.AreEqual((1, 0, 0), (deactivated, activated, closing));

        // The background does not end it.
        life.NotifyBackground(); life.NotifyForeground(); life.NotifyFocus(21, true);
        Assert.IsTrue(dialog.IsDialog && dialog.IsVisible); Assert.AreEqual(0, hidden); Assert.IsFalse(result.IsCompleted);

        // An inner dialog gives back the outer one only.
        using var inner = new Window(); var innerResult = inner.ShowDialogAsync();
        Attach(life, inner, 22); life.NotifyFocus(21, false); life.NotifyFocus(22, true);
        Assert.AreSame(inner, native.BlockedBy); Assert.AreSame(inner, Native(dialog).BlockedBy);
        _sent.Clear(); inner.Close(); await innerResult;
        Assert.AreSame(dialog, native.BlockedBy); Assert.IsNull(Native(dialog).BlockedBy);
        CollectionAssert.AreEqual(new[] { "21,0" }, Commands("windowBlock"));

        life.NotifyFocus(21, true);
        _sent.Clear(); dialog.Close("yes");
        Assert.AreEqual("yes", await result);
        Assert.IsNull(native.BlockedBy);
        // The owner is usable and in front before the dialog disappears.
        CollectionAssert.AreEqual(new[] { ("windowBlock", "10,0"), ("windowFocus", "10"), ("windowClose", "21") }, _sent);
        life.NotifyFocus(10, true); Assert.AreEqual(1, activated);
        Assert.IsTrue(HarmonyOSContext.Windows.RequestClose(10)); Assert.AreEqual(1, closing);

        _sent.Clear();
        main.Close();
        Assert.AreEqual(2, closing);
        Assert.IsTrue(_sent.Exists(c => c.Command == "windowClose" && c.Payload == "10"));
        Assert.IsFalse(HarmonyOSContext.Windows.TryGet(10, out _));
    }

    [TestMethod]
    public async Task BackClosesTheTopDialogOnlyAndCanBeCancelled()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().UseMultiWindow().Build();
        using var main = new Window(); var native = Native(main); var life = new ApplicationLifeCycle();
        MxuiApplication.SharedApplication.Windows.Register(main);
        life.AttachStage(10, 1, 1000, 800, 2); life.NotifyFocus(10, true);
        using var tool = new Window(); tool.Show(); Attach(life, tool, 20);
        Assert.IsFalse(Native(tool).RequestBack(), "Escape reaches the bridge as Back too and must not close a tool window.");
        Assert.IsTrue(HarmonyOSContext.Windows.TryGet(20, out _));

        using var outer = new Window(); var outerResult = outer.ShowDialogAsync<string>(); Attach(life, outer, 21);
        using var inner = new Window(); var innerResult = inner.ShowDialogAsync<string>(); Attach(life, inner, 22);
        life.NotifyFocus(22, true);
        int closing = 0; var cancel = true; var handle = true;
        inner.Closing += (_, e) => { closing++; e.Cancel = cancel; };
        inner.KeyDown += (_, e) => e.Handled = handle;
        _sent.Clear();
        Assert.IsTrue(Native(inner).RequestBack());
        Assert.AreEqual(0, closing, "The application used Back itself.");
        handle = false;
        Assert.IsTrue(Native(inner).RequestBack());
        Assert.AreEqual(1, closing); Assert.IsFalse(innerResult.IsCompleted);
        Assert.AreEqual(0, Commands("windowClose").Length, "Closing was cancelled.");

        cancel = false;
        Assert.IsTrue(Native(inner).RequestBack());
        Assert.IsNull(await innerResult); Assert.AreEqual(2, closing);
        CollectionAssert.AreEqual(new[] { "22" }, Commands("windowClose"));
        Assert.IsFalse(outerResult.IsCompleted); Assert.AreSame(outer, native.BlockedBy);

        life.NotifyFocus(21, true);
        Native(outer).BackHandler = () => false;
        Assert.IsTrue(Native(outer).RequestBack());
        Assert.IsNull(await outerResult); Assert.IsNull(native.BlockedBy);
        Assert.IsFalse(native.RequestBack(), "The main window leaves Back to the system.");
        Assert.IsTrue(HarmonyOSContext.Windows.TryGet(10, out _));
    }

    [TestMethod]
    public async Task HidingADialogOrAFailedOpenEndsIt()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().UseMultiWindow().Build();
        using var main = new Window(); _ = Native(main); var life = new ApplicationLifeCycle();
        using var hiding = new Window(); var first = hiding.ShowDialogAsync(main);
        Attach(life, hiding, 21); hiding.Hide(); await first;
        Assert.IsFalse(hiding.IsVisible); CollectionAssert.AreEqual(new[] { "21" }, Commands("windowHide"));
        life.NotifyBackground(); life.NotifyForeground(); Assert.IsFalse(hiding.IsVisible, "It stays hidden.");
        hiding.Show(); Assert.IsTrue(hiding.IsVisible);

        using var early = new Window(); var second = early.ShowDialogAsync(main); early.Hide(); await second;
        _sent.Clear(); Attach(life, early, 22);
        Assert.IsFalse(early.IsVisible); CollectionAssert.AreEqual(new[] { "22" }, Commands("windowHide"));

        using var failed = new Window(); var third = failed.ShowDialogAsync(main);
        HarmonyOSContext.Windows.Unregister(Native(failed).WindowId); await third;
        Assert.IsNull(Native(main).BlockedBy);
    }

    [TestMethod]
    public void AWindowOwnedByAnOpeningWindowWaitsForIt()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().UseMultiWindow().Build();
        using var main = new Window(); _ = Native(main);
        using var unopened = new Window(); using var opening = new Window(); opening.Show();
        long Owner(Window owner)
        {
            using var child = new Window { Owner = owner }; _ = Native(child); _sent.Clear(); child.Show();
            using var json = JsonDocument.Parse(Commands("windowOpen").Single());
            return json.RootElement.GetProperty("owner").GetInt64();
        }
        Assert.AreEqual(Native(opening).WindowId, Owner(opening));
        Assert.AreEqual(0, Owner(main)); Assert.AreEqual(0, Owner(unopened));
        Attach(new(), opening, 31); Assert.AreEqual(31, Owner(opening));
    }

    [TestMethod]
    public void SingleWindowApplicationsKeepUsingTheMainWindow()
    {
        ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().Build();
        using var main = new Window();
        using var other = new Window();
        Assert.AreSame(Native(main), Native(other));
        Assert.IsFalse(Native(other).IsSecondary);
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = other.ShowDialogAsync(main); });
    }
}
