using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed class HarmonyOSPastePromptTests
{
    private Func<string, long, string, int>? _send;
    private long _now;

    [TestInitialize]
    public void Start()
    {
        _send = HarmonyOSHostCommands.Send;
        HarmonyOSContext.Windows.Clear();
        HarmonyOSPastePrompt.Reset();
        HarmonyOSPastePrompt.Clock = () => _now;
    }

    [TestCleanup]
    public void Stop()
    {
        HarmonyOSHostCommands.Send = _send;
        HarmonyOSClipboard.AllowPastePrompt = true;
        HarmonyOSPastePrompt.Reset();
        HarmonyOSContext.Windows.Clear();
    }

    private static (HarmonyOSWindow Window, OhosArkUINode Root) MainWindow()
    {
        var root = new OhosArkUINode(OhosArkUINodeType.Stack) { IsRootContent = true, WindowId = 7 };
        root.SetFrame(new Rect(0, 0, 400, 800), 0, 0, 800, 1600);
        var window = new HarmonyOSWindow(7, 1, 800, 1600, 2);
        HarmonyOSContext.Windows.Register(window, makePrimary: true);
        return (window, root);
    }

    [TestMethod]
    public void TheButtonAppearsWhereTheUserTappedAndOnlyForAMoment()
    {
        var (window, root) = MainWindow();
        window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 80, 0, 0));
        var scroll = new OhosArkUINode(OhosArkUINodeType.Scroll);
        scroll.SetFrame(new Rect(10, 20, 300, 300), 20, 40, 600, 600);
        var button = new OhosArkUINode(OhosArkUINodeType.Button);
        button.SetFrame(new Rect(0, 500, 80, 30), 0, 1000, 160, 60);
        root.AddChild(scroll); scroll.AddChild(button);
        scroll.SetScrollOffsetPx(0, 800);

        Assert.IsNull(HarmonyOSClipboard.PastePromptPosition, "Nothing explains a read before any input.");
        button.RaiseNativeClicked();
        // x: 10 + 40. y: 40 safe area + 20 + 500 - 400 scrolled + 15.
        Assert.AreEqual("0,50,175", HarmonyOSClipboard.PastePromptPosition);

        HarmonyOSClipboard.AllowPastePrompt = false;
        Assert.IsNull(HarmonyOSClipboard.PastePromptPosition);
        HarmonyOSClipboard.AllowPastePrompt = true;
        _now = 2000;
        Assert.IsNotNull(HarmonyOSClipboard.PastePromptPosition);
        _now = 2001;
        Assert.IsNull(HarmonyOSClipboard.PastePromptPosition, "A later read is not the user's paste.");
    }

    [TestMethod]
    public void InputOutsideAWindowKeepsTheLastPosition()
    {
        var (_, root) = MainWindow();
        HarmonyOSPastePrompt.Touched(root, new Point(5.25, 6));
        HarmonyOSPastePrompt.Touched(new OhosArkUINode(OhosArkUINodeType.Button), new Point(1, 1));
        HarmonyOSPastePrompt.Touched(null, default);
        HarmonyOSPastePrompt.Touched(root, new Point(double.NaN, 1));
        StringAssert.EndsWith(HarmonyOSClipboard.PastePromptPosition, ",6");
        StringAssert.StartsWith(HarmonyOSClipboard.PastePromptPosition, "0,5.");
    }

    private sealed class WaitingBackend : IOhosClipboardBackend
    {
        public long Request { get; private set; }
        public bool IsTextSupported => true;
        public bool IsDataSupported => true;
        public bool IsChangedNotificationSupported => false;
        public bool SetText(string? text) => true;
        public string? GetText() => null;
        public void StartWatching(Action changed) { }
        public void StopWatching() { }
        public int SendDataRequest(bool write, long id, string payload) { Request = id; return 0; }
    }

    [TestMethod]
    public async Task BackClosesTheButtonBeforeAnythingElse()
    {
        var (window, _) = MainWindow();
        window.SetVisible(true);
        int back = 0, dismissed = 0;
        bool showing = true;
        window.BackHandler = () => { back++; return true; };
        HarmonyOSHostCommands.Send = (command, _, _) =>
        {
            if (command != "pasteDismiss") return -1;
            dismissed++;
            return showing ? 0 : -1;
        };
        window.RequestBack();
        Assert.AreEqual((1, 0), (back, dismissed), "Without a read there is nothing to close.");

        var backend = new WaitingBackend();
        using var clipboard = new HarmonyOSClipboardPlatform(backend);
        var read = clipboard.GetTextAsync();
        Assert.IsTrue(window.RequestBack());
        Assert.AreEqual((1, 1), (back, dismissed));

        // The read can also run without the button.
        showing = false;
        window.RequestBack();
        Assert.AreEqual((2, 2), (back, dismissed));

        HarmonyOSAsyncRequests.Complete(backend.Request, -1, null);
        Assert.IsNull(await read);
        window.RequestBack();
        Assert.AreEqual((3, 2), (back, dismissed));
    }
}
