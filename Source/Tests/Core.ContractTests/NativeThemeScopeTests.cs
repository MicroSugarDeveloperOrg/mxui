using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>An area with its own light or dark variant applies to the native controls inside it.</summary>
[TestClass]
[DoNotParallelize]
public class NativeThemeScopeTests
{
    private IMxuiApplication? _previous;

    [TestInitialize]
    public void Initialize()
    {
        _previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized();
    }

    [TestCleanup] public void Cleanup() => MxuiApplication.SharedApplication = _previous!;

    private sealed class Handler : IViewHandler, INativeThemeScope
    {
        internal readonly List<ThemeVariant?> Calls = [];
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => false;
        public void DisconnectHandler() { }
        public void SetThemeScope(ThemeVariant? variant) => Calls.Add(variant);
    }

    private static (TextBlock View, Handler Handler) Text()
    {
        var view = new TextBlock { Text = "Text" }; var handler = new Handler();
        view.Handler = handler;
        return (view, handler);
    }

    [TestMethod]
    public void NativeControlsFollowTheNearestAreaAndNothingIsWrittenWithoutOne()
    {
        var (text, handler) = Text();
        var inner = new StackPanel(); var outer = new StackPanel(); inner.Children.Add(text); outer.Children.Add(inner);
        Assert.AreEqual(0, handler.Calls.Count, "No area asks for a variant.");

        outer.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual("dark", string.Join(',', handler.Calls));
        inner.RequestedThemeVariant = ThemeVariant.Light;
        Assert.AreEqual(ThemeVariant.Light, handler.Calls[^1]);
        outer.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(ThemeVariant.Light, handler.Calls[^1], "The inner area did not change.");
        inner.RequestedThemeVariant = ThemeVariant.Default;
        Assert.IsNull(handler.Calls[^1], "Without an area the control follows the application again.");
        text.Dispose(); inner.Dispose(); outer.Dispose();
    }

    [TestMethod]
    public void MovingToAnotherAreaAndAttachingAHandlerLaterUseTheCurrentVariant()
    {
        using var dark = new StackPanel { RequestedThemeVariant = ThemeVariant.Dark }; using var plain = new StackPanel();
        var (text, handler) = Text();
        dark.Children.Add(text); Assert.AreEqual(ThemeVariant.Dark, handler.Calls[^1]);
        dark.Children.Remove(text); plain.Children.Add(text); Assert.IsNull(handler.Calls[^1]);
        plain.Children.Remove(text); dark.Children.Add(text);
        var second = new Handler(); text.Handler = second; text.OnPlatformChanged();
        Assert.AreEqual("dark", string.Join(',', second.Calls));
    }

    [TestMethod]
    public void HostedNativeContentFollowsTheDrawnAreaAroundIt()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        var (text, handler) = Text();
        using var host = new DrawingNativeViewHost { Content = text };
        var area = new DrawingStack { Children = { host } };
        scene.Content = area; scene.OnLoaded();
        Assert.AreEqual(0, handler.Calls.Count);
        area.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreEqual(ThemeVariant.Dark, handler.Calls[^1]);
        area.RequestedThemeVariant = ThemeVariant.Default; Assert.IsNull(handler.Calls[^1]);
    }
}
