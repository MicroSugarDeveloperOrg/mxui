using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>What replaces shared pixels: one layer, or a tree whose first layer answers for all of them.</summary>
internal interface IDrawingLayerReplacement
{
    IIndependentCompositionLayer Layer { get; }
    /// <summary>The layers can stand still in front of the shared pixels. When false they appear with their motion.</summary>
    bool CanReveal { get; }
    void Reveal();
    /// <summary>The layers hide the shared pixels under them completely, so they may move as soon as they are visible.</summary>
    bool MovesAtOnce { get; }
    /// <summary>A moving layer has reached the screen, as far as the backend can tell from its motion.</summary>
    bool IsMotionPresented { get; }
    /// <summary>Leave the content out of the next shared frame.</summary>
    void RemoveShared();
    /// <summary>Show the layers and start moving.</summary>
    void Activate();
    /// <summary>The frame without the content was presented.</summary>
    void SharedRemoved();
    void Fail(Exception error);
}

/// <summary>The order in which layers take over shared pixels, so that no display frame shows neither.
/// A commit and the shared frame may reach the screen in different display frames. Every step therefore waits for the
/// backend: hidden pixels processed, still layers shown in front, and only then the shared pixels go.</summary>
internal sealed class DrawingLayerHandover(DrawingDecorationScheduler owner, IDrawingLayerReplacement replacement)
{
    // A backend that never confirms its publication must not hold the animation back for good.
    private static readonly TimeSpan PreparationLimit = TimeSpan.FromMilliseconds(500);
    private TimeSpan _preparing;
    private bool _revealed, _moving;
    private long _write;
    internal IDrawingLayerReplacement Replacement => replacement;
    internal bool IsRemoved { get; private set; }
    private bool Atomic => owner.Scene.GetRenderFeature<AtomicScenePresentation>() is not null;
    internal static bool Reports(IIndependentCompositionLayer layer) => layer is IIndependentCompositionPresentedInputCapabilities { SupportsPresentedTransforms: true };
    /// <summary>The backend has processed everything written so far. Backends without presentation metadata are taken at
    /// their word.</summary>
    internal static bool Prepared(IIndependentCompositionLayer layer)
        => !Reports(layer) || layer is IIndependentCompositionPresentationLayer source && source.TryGetPresentation(out _);
    internal static bool Shown(IIndependentCompositionLayer layer)
        => Prepared(layer) && ((layer as IIndependentCompositionVisibilityLayer)?.IsShown ?? true);
    internal static bool OnScreen(IIndependentCompositionLayer layer, long write) => (layer as IIndependentCompositionVisibilityLayer)?.IsOnScreen(write) ?? true;
    internal static bool Confirms(IIndependentCompositionLayer layer)
        => Reports(layer) && layer is IIndependentCompositionVisibilityLayer { ConfirmsVisibility: true };

    internal void Begin()
    {
        _preparing = owner.Now();
        // An atomic host can publish both halves of the replacement together. Never
        // expose the still layer over the old shared pixels, even for one refresh.
        if (Atomic) { Remove(); return; }
        // "On screen" includes "processed": no separate wait for the hidden pixels. Opacity is the last write of the
        // reveal, so whatever commit makes the layer visible already has its content and place.
        if (replacement.MovesAtOnce)
        {
            _revealed = _moving = true; replacement.Activate();
            _write = (replacement.Layer as IIndependentCompositionVisibilityLayer)?.LastWrite ?? 0;
        }
        else if (replacement.CanReveal && Confirms(replacement.Layer)) Reveal();
        if (Reports(replacement.Layer)) owner.Scene.RequestContinuationFrame(); else Remove();
    }
    internal void Complete() { if (!_moving) replacement.Activate(); replacement.SharedRemoved(); }
    private void Reveal() { _revealed = true; replacement.Reveal(); }
    private void Remove() { IsRemoved = true; replacement.RemoveShared(); }
    /// <summary>Backends that do not report their progress: show the layer right before the frame without the content.</summary>
    internal void BeforeFrame() { if (IsRemoved && !_revealed) Advance(true); }
    /// <summary>Remove the content from the next frame when its layer can take over.</summary>
    internal void AfterFrame() { if (!_revealed || !IsRemoved) Advance(false); }
    private void Advance(bool removalFrame)
    {
        if (Atomic)
        {
            // A tree activates as a whole at the end of this transaction.
            if (removalFrame && replacement.CanReveal) Reveal();
            return;
        }
        // A backend that confirms visibility has shown the layer at its publication already.
        bool Processed()
        {
            var waited = owner.Now() - _preparing;
            return (_moving ? replacement.IsMotionPresented && OnScreen(replacement.Layer, _write)
                : _revealed ? Shown(replacement.Layer) : Prepared(replacement.Layer)) || waited >= PreparationLimit;
        }
        if (!Processed()) return;
        if (!_revealed && replacement.CanReveal) { Reveal(); _preparing = owner.Now(); if (!Processed()) return; }
        if (!IsRemoved) Remove();
    }
}
