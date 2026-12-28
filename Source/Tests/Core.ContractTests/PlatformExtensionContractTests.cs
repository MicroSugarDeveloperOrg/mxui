using System.IO;
using MicroSugar.Mxui.Contexts;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class PlatformExtensionContractTests
{
    IMxuiApplication? _previousApplication;
    [TestInitialize]
    public void IsolateGlobalDispatcher() { _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup]
    public void RestoreGlobalDispatcher() => MxuiApplication.SharedApplication = _previousApplication!;
    sealed class Opener : ExternalOpenProviderBase
    {
        public int Calls;
        public Exception? Error;
        public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri;
        protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
        { Calls++; if (Error is not null) throw Error; return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Accepted)); }
    }
    [TestMethod]
    public void RequestsRejectExecutableAndRelativeUrisWithoutNativeCalls()
    {
        foreach (var uri in new[] { "javascript:alert(1)", "data:text/html,hi", "vbscript:x", "file:///C:/a", "relative" })
            Assert.ThrowsExactly<ArgumentException>(() => new ExternalOpenRequest(ExternalOpenKind.Uri, uri));
        Assert.AreEqual("mailto:demo@example.com", new ExternalOpenRequest(ExternalOpenKind.Uri, "mailto:demo@example.com").Target);
    }
    [TestMethod]
    public async Task ExternalCapabilitiesPreCancellationAndErrorsHaveSeparateResults()
    {
        var opener = new Opener(); var uri = new ExternalOpenRequest(ExternalOpenKind.Uri, "https://example.com/");
        Assert.AreEqual(ExternalOpenStatus.Unsupported, (await opener.OpenAsync(new(ExternalOpenKind.Folder, "C:/folder"))).Status);
        Assert.AreEqual(ExternalOpenStatus.Cancelled, (await opener.OpenAsync(uri, new(true))).Status); Assert.AreEqual(0, opener.Calls);
        Assert.IsTrue((await opener.OpenAsync(uri)).IsAccepted);
        opener.Error = new UnauthorizedAccessException(); Assert.AreEqual(ExternalOpenStatus.Denied, (await opener.OpenAsync(uri)).Status);
        opener.Error = new IOException(); Assert.AreEqual(ExternalOpenStatus.Failed, (await opener.OpenAsync(uri)).Status);
    }
    [TestMethod]
    public async Task ExternalServiceGatesBeforeRunAfterStopAndUiThread()
    {
        var opener = new Opener(); var wrongThread = false; var service = new ExternalOpenService(() => wrongThread) { Provider = opener };
        var uri = new ExternalOpenRequest(ExternalOpenKind.Uri, "https://example.com/");
        Assert.AreEqual(ExternalOpenStatus.Unavailable, (await service.OpenAsync(uri)).Status); Assert.AreEqual(0, opener.Calls);
        service.Active = true; Assert.IsTrue((await service.OpenAsync(uri)).IsAccepted);
        wrongThread = true; await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.OpenAsync(uri));
        service.Active = false; Assert.AreEqual(ExternalOpenStatus.Unavailable, (await service.OpenAsync(uri)).Status);
    }
    [TestMethod]
    public void GtkTextureConversionUsesPremultipliedNativeArgbAndClearsZeroAlpha()
    {
        var little = new byte[] { 25, 50, 100, 128, 1, 2, 3, 0, 4, 5, 6, 255 };
        Gtk4ClipboardTextureReader.Unpremultiply(little, true);
        CollectionAssert.AreEqual(new byte[] { 199, 100, 50, 128, 0, 0, 0, 0, 6, 5, 4, 255 }, little);
        var big = new byte[] { 128, 100, 50, 25 }; Gtk4ClipboardTextureReader.Unpremultiply(big, false);
        CollectionAssert.AreEqual(new byte[] { 199, 100, 50, 128 }, big);
    }
    [TestMethod]
    public async Task AtomicSaveDoesNotSilentlyUseNonAtomicWriter()
    {
        var called = false;
        var file = new PickedFile(null, "x", null, null, () => Task.FromResult<Stream?>(null),
            (_, _) => { called = true; return Task.FromResult(PickedFileSaveStatus.Saved); });
        using var source = new MemoryStream(new byte[] { 1 });
        Assert.AreEqual(PickedFileSaveStatus.Unsupported, (await file.SaveAtomicallyAsync(source)).Status); Assert.IsFalse(called);
    }
    [TestMethod]
    public async Task LocalBookmarkDirectoryAndAtomicSaveRoundTrip()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-storage-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "file.bin");
        try
        {
            var file = PickedFileStorage.CreatePath(path, false, true);
            var bookmark = await file.StorageAccess!.PersistAsync(); Assert.IsNotNull(bookmark);
            var restored = PickedFileStorage.Restore(bookmark); Assert.IsNotNull(restored); Assert.IsTrue(restored.StorageAccess!.CanSaveAtomically);
            using var source = new MemoryStream(new byte[] { 1, 2, 3 });
            Assert.AreEqual(PickedFileSaveStatus.Saved, (await restored.SaveAtomicallyAsync(source)).Status);
            using var input = await restored.OpenReadAsync(); Assert.IsNotNull(input); Assert.AreEqual(3L, input.Length);
            var folder = PickedFileStorage.CreatePath(directory, true, false);
            var items = await folder.StorageAccess!.Directory!.GetItemsAsync(); Assert.AreEqual("file.bin", items.Single().Name);
            Assert.IsNull(PickedFileStorage.Restore(new("different", bookmark.Data)));
            Assert.AreEqual(1, Directory.GetFiles(directory).Length);
        }
        finally { File.Delete(path); Directory.Delete(directory); }
    }
    sealed class BrokenStream : MemoryStream
    {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            => Task.FromException(new IOException("read failure"));
    }
    [TestMethod]
    public async Task AtomicFailurePreservesOriginalAndCleansOnlyItsOwnTemporaryFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-atomic-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "file.bin");
        try
        {
            await File.WriteAllBytesAsync(path, new byte[] { 9 });
            var file = PickedFileStorage.CreatePath(path, false, true); using var broken = new BrokenStream();
            Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAtomicallyAsync(broken)).Status);
            CollectionAssert.AreEqual(new byte[] { 9 }, await File.ReadAllBytesAsync(path)); Assert.AreEqual(1, Directory.GetFiles(directory).Length);
            using var normal = new MemoryStream(new byte[] { 1 });
            Assert.AreEqual(PickedFileSaveStatus.Canceled, (await file.SaveAtomicallyAsync(normal, new(true))).Status);
            CollectionAssert.AreEqual(new byte[] { 9 }, await File.ReadAllBytesAsync(path));
        }
        finally { File.Delete(path); Directory.Delete(directory); }
    }
    [TestMethod]
    public void KeyboardAvoidanceDoesNotSubtractNativeSafeAreaTwiceOrInventFloatingOcclusion()
    {
        var snapshot = new WindowEnvironmentSnapshot(contentBounds: new(0, 20, 400, 700), safeAreaInsets: new(0, 20, 0, 30),
            inputPaneOcclusion: new(0, 520, 400, 200), isInputPaneVisible: true);
        Assert.AreEqual(200d, DrawingInputPaneAvoidance.GetBottomOverlap(snapshot, Point.Zero, new(400, 700)));
        Assert.AreEqual(0d, DrawingInputPaneAvoidance.GetBottomOverlap(snapshot, Point.Zero, new(400, 450)));
        var floating = new WindowEnvironmentSnapshot(contentBounds: new(0, 0, 400, 700), inputPaneOcclusion: new(50, 500, 300, 200), isInputPaneVisible: true);
        Assert.AreEqual(0d, DrawingInputPaneAvoidance.GetBottomOverlap(floating, Point.Zero, new(400, 700)));
        Assert.AreEqual(0d, DrawingInputPaneAvoidance.GetBottomOverlap(WindowEnvironmentSnapshot.Unknown, Point.Zero, new(400, 700)));
    }
    [TestMethod]
    public void TypographyPolicyIsOptInAndExplicitTextStyleStillScalesOnce()
    {
        using var panel = new DrawingPanel(); using var text = new DrawingTextBlock { FontSize = 16 };
        panel.Children.Add(text); Assert.AreEqual(16d, text.TextStyle.FontSize);
        panel.SystemTextScale = 1.5; Assert.AreEqual(24d, text.TextStyle.FontSize);
        text.TextStyle = new Typography.FontDescriptor(fontSize: 20); Assert.AreEqual(30d, text.TextStyle.FontSize);
        text.SystemTextScale = 1; Assert.AreEqual(20d, text.TextStyle.FontSize);
    }
    sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    sealed class Preferences : SystemUiPreferencesProviderBase
    {
        public SystemUiPreferencesSnapshot Value = new(SystemContrastPreference.More, true, 1.5, forcedColors: true);
        public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.Contrast | SystemUiPreferenceCapabilities.ReducedMotion | SystemUiPreferenceCapabilities.TextScale | SystemUiPreferenceCapabilities.ForcedColors;
        public override SystemUiPreferenceCapabilities NotificationCapabilities => Capabilities;
        protected override SystemUiPreferencesSnapshot ReadCurrent() => Value;
        protected override void StartCore(long version) { }
        protected override void StopCore() { }
    }
    [TestMethod]
    public void ApplicationPreferencesRemainOptInUpdateLiveAndRespectLocalOverrides()
    {
        var app = new App(); var preferences = new Preferences();
        app.AttachSystemUiPreferencesProvider(preferences); app.ActivatePlatformServices();
        using var scene = new DrawingScene(app); using var text = new DrawingTextBlock(); scene.Children.Add(text);
        Assert.AreEqual(DrawingUiPreferencePolicy.None, app.DrawingUiPreferencePolicy);
        Assert.AreEqual(1d, text.SystemTextScale); Assert.IsFalse(text.IsReducedMotionPreferred);
        app.DrawingUiPreferencePolicy = DrawingUiPreferencePolicy.All;
        Assert.AreEqual(1.5d, text.SystemTextScale); Assert.IsTrue(text.IsReducedMotionPreferred); Assert.IsTrue(text.IsHighContrastPreferred); Assert.IsTrue(text.IsForcedColorsPreferred);
        text.SystemTextScale = 1;
        preferences.Value = new(textScaleFactor: 2, reducedMotion: false); preferences.Refresh();
        Assert.AreEqual(2d, scene.SystemTextScale); Assert.AreEqual(1d, text.SystemTextScale); Assert.IsFalse(text.IsReducedMotionPreferred);
        app.DrawingUiPreferencePolicy = DrawingUiPreferencePolicy.None; Assert.AreEqual(1d, scene.SystemTextScale);
        scene.Dispose(); app.DrawingUiPreferencePolicy = DrawingUiPreferencePolicy.All; preferences.Refresh();
        app.AttachSystemUiPreferencesProvider(null);
    }
    [TestMethod]
    public void ReducedMotionStopsAutomaticPropertyTransitionsWithoutOverwritingBaseValue()
    {
        using var scene = new DrawingScene(); using var target = new DrawingBorder(); scene.Children.Add(target); scene.OnLoaded();
        var token = new object(); target.SetValueFromProvider(DrawingElement.OpacityProperty, 1d, Data.BindableValuePriority.Style, token);
        using var watch = scene.Animations.WatchTransition(target, DrawingElement.OpacityProperty, TimeSpan.FromSeconds(1));
        target.SetValueFromProvider(DrawingElement.OpacityProperty, .2, Data.BindableValuePriority.Style, token); scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.IsTrue(target.Opacity > .2); target.IsReducedMotionPreferred = true; scene.Animations.Tick(TimeSpan.Zero);
        Assert.AreEqual(.2, target.Opacity); Assert.AreEqual(Data.ValueSource.Style, target.GetValueSource(DrawingElement.OpacityProperty));
    }
    sealed class EnvironmentSource : IWindowEnvironment
    {
        public WindowEnvironmentSnapshot Current { get; private set; }
        public int Subscribers;
        EventHandler<WindowEnvironmentChangedEventArgs>? _changed;
        public WindowEnvironmentSnapshot Refresh() => Current;
        public event EventHandler<WindowEnvironmentChangedEventArgs>? Changed { add { Subscribers++; _changed += value; } remove { Subscribers--; _changed -= value; } }
        public void Set(WindowEnvironmentSnapshot value) { var old = Current; Current = value; _changed?.Invoke(this, new(old, value)); }
    }
    sealed class EnvironmentWindow : Window, IWindowEnvironmentHost
    { public readonly EnvironmentSource Source = new(); public new IWindowEnvironment WindowEnvironment => Source; }
    [TestMethod]
    public void AvoidanceOwnsLayoutAndReleasesWindowListenerOnDetachAndDispose()
    {
        TestAppContext.EnsureInitialized(); using var window = new EnvironmentWindow(); using var scene = new DrawingScene();
        using var child = new DrawingPanel(); using var avoidance = new DrawingInputPaneAvoidance { Window = window, Child = child, VerticalContentAlignment = VerticalAlignment.Stretch };
        scene.Children.Add(avoidance); Assert.AreEqual(0, window.Source.Subscribers); scene.OnLoaded(); Assert.AreEqual(1, window.Source.Subscribers);
        window.Source.Set(new(contentBounds: new(0, 0, 400, 700), inputPaneOcclusion: new(0, 500, 400, 200), isInputPaneVisible: true));
        avoidance.Measure(400, 700); avoidance.Arrange(new(0, 0, 400, 700)); Assert.AreEqual(500d, child.LayoutRect.Height);
        scene.Children.Remove(avoidance); Assert.AreEqual(0, window.Source.Subscribers);
        scene.Children.Add(avoidance); Assert.AreEqual(1, window.Source.Subscribers); avoidance.Dispose(); Assert.AreEqual(0, window.Source.Subscribers);
    }
}
