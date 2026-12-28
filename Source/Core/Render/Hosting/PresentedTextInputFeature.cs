using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional active native caret bridge for independently moving editors. IsBound is
/// distinct from geometry capability: a drawing handler must actually own the text-service lease.</summary>
public interface IRenderSurfacePresentedTextInputFeature : IRenderSurfaceFeature
{
    bool IsBound { get; }
    Exception? LastError { get; }
    event EventHandler? Changed;
    IDisposable BindCaret(Func<Rect?> readPresentedCaret, Func<bool>? needsPresentationUpdates = null);
    void RefreshObservation();
}

/// <summary>Host-scoped composition/text-service adapter. No renderer or device switching,
/// reflection, timer or scene repaint. The handler supplies scene-space authoritative geometry.</summary>
public sealed class PresentedTextInputFeature : IRenderSurfacePresentedTextInputFeature
{
    private static readonly ConditionalWeakTable<IRenderSurfaceHost, Cache> Hosts = new();
    private sealed class Cache { internal PresentedTextInputFeature? Feature; }
    private readonly IRenderSurfacePresentationObserverFeature _presentation;
    private readonly IRenderSurfaceTextInputFeature _text;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Binding? _binding;
    public bool IsBound => _binding is { IsDisposed: false };
    public Exception? LastError { get; private set; }
    public event EventHandler? Changed;
    private PresentedTextInputFeature(IRenderSurfacePresentationObserverFeature presentation, IRenderSurfaceTextInputFeature text)
    { _presentation = presentation; _text = text; }
    public static IRenderSurfacePresentedTextInputFeature? ForHost(IRenderSurfaceHost host)
    {
        if (host is null) throw new ArgumentNullException(nameof(host));
        if (!host.IsVisible || !host.Surface.IsAvailable ||
            host.Surface.GetFeature<IRenderSurfacePresentationObserverFeature>() is not { } presentation ||
            host.Surface.GetFeature<IRenderSurfaceTextInputFeature>() is not { } text) return null;
        var cache = Hosts.GetValue(host, _ => new Cache());
        if (cache.Feature is not { } feature || !ReferenceEquals(feature._presentation, presentation) || !ReferenceEquals(feature._text, text))
            cache.Feature = new(presentation, text);
        return cache.Feature;
    }
    private void Check() { if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Presented caret updates belong to the host UI thread."); }
    public IDisposable BindCaret(Func<Rect?> readPresentedCaret, Func<bool>? needsPresentationUpdates = null)
    {
        Check(); if (readPresentedCaret is null) throw new ArgumentNullException(nameof(readPresentedCaret));
        if (IsBound) throw new InvalidOperationException("Only one drawing handler may own the presented caret bridge.");
        var binding = new Binding(this, readPresentedCaret, needsPresentationUpdates); _binding = binding; LastError = null;
        try
        {
            binding.RefreshObservation();
            Notify(); return binding;
        }
        catch { binding.Dispose(); throw; }
    }
    public void RefreshObservation() { Check(); _binding?.RefreshObservation(); }
    private void Notify()
    {
        foreach (EventHandler callback in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { callback(this, EventArgs.Empty); } catch (Exception error) { LastError ??= error; }
    }
    private sealed class Binding(PresentedTextInputFeature owner, Func<Rect?> read, Func<bool>? enabled) : IDisposable
    {
        internal IDisposable? Subscription;
        internal bool IsDisposed;
        private bool _known;
        private Rect? _last;
        private int _observation;
        internal void RefreshObservation()
        {
            if (IsDisposed) return;
            try
            {
                if (enabled?.Invoke() == false)
                { _observation++; var old = Subscription; Subscription = null; old?.Dispose(); _known = false; return; }
                if (Subscription is not null) return;
                var observation = ++_observation;
                var subscription = owner._presentation.ObservePresentation(() => { if (observation == _observation) Refresh(); });
                if (IsDisposed || observation != _observation) subscription.Dispose(); else Subscription = subscription;
            }
            catch (Exception error) { owner.LastError = error; Dispose(); }
        }
        internal void Refresh()
        {
            if (IsDisposed) return;
            owner.Check();
            try
            {
                var observation = _observation;
                var bounds = read();
                if (IsDisposed || observation != _observation) return;
                if (!_known || !Nullable.Equals(_last, bounds))
                {
                    owner._text.SetCaretBounds(bounds);
                    if (!IsDisposed && observation == _observation) { _last = bounds; _known = true; }
                }
            }
            catch (Exception error) { owner.LastError = error; Dispose(); }
        }
        public void Dispose()
        {
            owner.Check(); if (IsDisposed) return; IsDisposed = true; _observation++;
            var subscription = Subscription; Subscription = null;
            if (ReferenceEquals(owner._binding, this)) owner._binding = null;
            try { subscription?.Dispose(); } finally { owner.Notify(); }
        }
    }
}
