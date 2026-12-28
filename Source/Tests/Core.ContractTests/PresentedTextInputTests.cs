using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class PresentedTextInputTests
{
    [TestMethod]
    public void DeactivationWhileReadingGeometryDoesNotPublishTheRetiredAnchor()
    {
        using var host = new Host(); var feature = PresentedTextInputFeature.ForHost(host)!; var active = true;
        using var binding = feature.BindCaret(() =>
        {
            active = false; feature.RefreshObservation(); return new Rect(1, 2, 1, 18);
        }, () => active);
        host.Submitted(); Assert.AreEqual(0, host.CaretWrites); Assert.AreEqual(0, host.Observers); Assert.IsTrue(feature.IsBound);
    }
    [TestMethod]
    public void SynchronousDeactivationDuringSubscriptionDoesNotRetainTheOldObserver()
    {
        using var host = new Host { Synchronous = true }; var feature = PresentedTextInputFeature.ForHost(host)!;
        var active = true;
        host.OnCaretWrite = () => { active = false; feature.RefreshObservation(); };
        using var binding = feature.BindCaret(() => new Rect(1, 2, 1, 18), () => active);
        Assert.IsTrue(feature.IsBound); Assert.AreEqual(0, host.Observers); Assert.AreEqual(1, host.CaretWrites);
        host.OnCaretWrite = null; active = true; feature.RefreshObservation();
        Assert.AreEqual(1, host.Observers); Assert.AreEqual(2, host.CaretWrites);
    }
    [TestMethod]
    public void QueuedCallbacksFromPreviousObservationDoNotReadOrWriteTheNewEditor()
    {
        using var host = new Host(); var feature = PresentedTextInputFeature.ForHost(host)!;
        var active = true; var reads = 0;
        using var binding = feature.BindCaret(() => { reads++; return new Rect(1, 2, 1, 18); }, () => active);
        var queued = host.CaptureSubmission();
        active = false; feature.RefreshObservation(); queued(); Assert.AreEqual(0, reads); Assert.AreEqual(0, host.CaretWrites);
        active = true; feature.RefreshObservation(); queued(); Assert.AreEqual(0, reads);
        host.Submitted(); Assert.AreEqual(1, reads); Assert.AreEqual(1, host.CaretWrites);
        var final = host.CaptureSubmission(); binding.Dispose(); final(); Assert.AreEqual(1, reads);
    }
    [TestMethod]
    public void InactiveEditorKeepsLeaseWithoutPostingPresentationCallbacks()
    {
        using var host = new Host(); var feature = PresentedTextInputFeature.ForHost(host)!; var focused = false;
        using var binding = feature.BindCaret(() => new Rect(1, 2, 1, 18), () => focused);
        Assert.IsTrue(feature.IsBound); Assert.AreEqual(0, host.Observers);
        focused = true; feature.RefreshObservation(); Assert.AreEqual(1, host.Observers);
        host.Submitted(); Assert.AreEqual(1, host.CaretWrites);
        focused = false; feature.RefreshObservation(); Assert.AreEqual(0, host.Observers); Assert.IsTrue(feature.IsBound);
    }
    [TestMethod]
    public void SubmittedGeometryUpdatesCaretWithoutRequestingSceneFramesAndUnbinds()
    {
        using var host = new Host();
        var feature = PresentedTextInputFeature.ForHost(host)!;
        Assert.AreSame(feature, PresentedTextInputFeature.ForHost(host));
        Rect? caret = new Rect(12, 18, 1, 20);
        using var binding = feature.BindCaret(() => caret);
        host.Submitted(); Assert.AreEqual(caret, host.Caret);
        host.Submitted(); Assert.AreEqual(1, host.CaretWrites);
        caret = new Rect(42, 28, 1, 20); host.Submitted();
        Assert.AreEqual(caret, host.Caret); Assert.AreEqual(0, host.FrameRequests);
        Assert.ThrowsExactly<InvalidOperationException>(() => feature.BindCaret(() => null));
        binding.Dispose(); Assert.IsFalse(feature.IsBound);
        caret = null; host.Submitted(); Assert.AreEqual(2, host.CaretWrites);
        using var rebound = feature.BindCaret(() => caret); host.Submitted(); Assert.IsNull(host.Caret);
    }

    [TestMethod]
    public void FailedNativeAnchorWithdrawsBindingAndNotifiesOwnerOnce()
    {
        using var host = new Host(); var feature = PresentedTextInputFeature.ForHost(host)!;
        using var binding = feature.BindCaret(() => throw new FormatException("caret geometry"));
        var lost = 0; feature.Changed += (_, _) => { if (!feature.IsBound) lost++; };
        host.Submitted(); host.Submitted();
        Assert.IsFalse(feature.IsBound); Assert.IsInstanceOfType<FormatException>(feature.LastError);
        Assert.AreEqual(1, lost); Assert.AreEqual(0, host.Observers);
    }

    [TestMethod]
    public void SynchronousObservationFailureDoesNotLeakSubscriptionOrClaimCapability()
    {
        using var host = new Host { Synchronous = true };
        var feature = PresentedTextInputFeature.ForHost(host)!;
        using var binding = feature.BindCaret(() => throw new FormatException());
        Assert.IsFalse(feature.IsBound); Assert.AreEqual(0, host.Observers);
        host.Available = false; Assert.IsNull(PresentedTextInputFeature.ForHost(host));
        host.Available = true; host.Geometry = false; Assert.IsNull(PresentedTextInputFeature.ForHost(host));
    }

    private sealed class Host : IRenderSurfaceHost, IRenderSurface, IRenderSurfacePresentationObserverFeature, IRenderSurfaceTextInputFeature
    {
        private Action? _changed;
        internal int Observers, FrameRequests, CaretWrites;
        internal bool Available = true, Geometry = true, Synchronous;
        internal Rect? Caret;
        internal Action? OnCaretWrite;
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView => null!;
        public bool IsVisible => Available;
        public bool IsAvailable => Available;
        public RenderSurfaceInfo Info => new(new Size(800, 600), 1400, 1050, 1.75, 1);
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame { add { } remove { } }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
            => typeof(TFeature) == typeof(IRenderSurfacePresentationObserverFeature) ? Geometry ? this as TFeature : null
                : typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) ? this as TFeature : null;
        public IDisposable ObservePresentation(Action changed)
        { _changed += changed; Observers++; if (Synchronous) changed(); return new Token(() => { _changed -= changed; Observers--; }); }
        internal void Submitted() => _changed?.Invoke();
        internal Action CaptureSubmission() => _changed ?? (() => { });
        public void SetCaretBounds(Rect? bounds) { Caret = bounds; CaretWrites++; OnCaretWrite?.Invoke(); }
        public IDisposable BindTextInput(Action<TextInputEventArgs> committed, Action<TextCompositionEventArgs> composing) => new Token(() => { });
        public void RequestFrame() => FrameRequests++;
        public void CancelFrame() { }
        public void SetFrame(Rect rect) { }
        public void Dispose() { }
        private sealed class Token(Action release) : IDisposable
        { private Action? _release = release; public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke(); }
    }
}
