using System.ComponentModel;
using System.Diagnostics;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Scene-local trigger/delay policy. No dependency on a template or animation library.</summary>
public sealed class DrawingToolTipService : IDisposable
{
    private readonly IDrawingPopupHost _root;
    private DrawingElement? _target;
    private DrawingToolTip? _tip;
    private object? _content;
    private IDrawingElement? _hover, _focus;
    private ToolTipTrigger _latched;
    private bool _owned, _addedLogical, _disposed, _leaving;
    // ToolTipOpening was cancelled for the current target: do not ask again every frame until the target changes.
    private bool _declined;
    // BetweenShowDelay: when an open tooltip last went away, and whether the current target skips its ShowDelay.
    private long _lastOpenEnded;
    private bool _quick;
    private long _started;
    private double _elapsed;
    private readonly List<(DrawingToolTip Tip, DrawingElement Target, object? Content, bool Owned, bool AddedLogical)> _retiring = new();
    public DrawingToolTipService(IDrawingPopupHost root) => _root = root ?? throw new ArgumentNullException(nameof(root));
    private bool HasContent => DrawingToolTip.HasContent(_content) && (_content is not DrawingToolTip configured || !configured.IsDisposed && (DrawingToolTip.HasContent(configured.Content) || configured.ContentTemplate is not null));
    public bool IsPending => _target is not null && (_leaving || HasContent && _tip?.IsOpen != true);
    public void Track(IDrawingElement? hit) { _hover = hit; Update(ToolTipTrigger.Hover, hit); }
    public void TrackFocus(IDrawingElement? hit) { _focus = hit; Update(ToolTipTrigger.Focus, hit); }
    internal bool HasTargets => _target is not null || _hover is not null || _focus is not null;
    internal void RetireTargets(Predicate<IDrawingElement> retire)
    {
        var lostHover = _hover is { } hover && retire(hover);
        var lostFocus = _focus is { } focus && retire(focus);
        if (lostHover) _hover = null;
        if (lostFocus) _focus = null;
        if (_target is { } target && retire(target)) Hide();
        else if (_target is { } current && _latched == ToolTipTrigger.None && (lostHover || lostFocus) &&
            !ReferenceEquals(Find(_hover, ToolTipTrigger.Hover), current) &&
            !ReferenceEquals(Find(_focus, ToolTipTrigger.Focus), current) && !_leaving)
        {
            _leaving = true;
            Start();
        }
    }
    internal void ToggleClick(IDrawingElement? hit)
    {
        if (Find(hit, ToolTipTrigger.Click) is not null) Toggle(hit, ToolTipTrigger.Click);
        else if (_latched != ToolTipTrigger.None) Hide();
    }
    public void Toggle(IDrawingElement? hit, ToolTipTrigger trigger)
    {
        if (_disposed || _root.IsDisposed) return;
        var target = Find(hit, trigger);
        if (target is null) { Hide(); return; }
        if (ReferenceEquals(target, _target) && _latched == trigger && _tip?.IsOpen == true) { Hide(); return; }
        Select(target); _latched = trigger; _leaving = false; _declined = false; Open();
    }
    /// <summary>Open the element's tooltip and keep it open until closed explicitly (standard ToolTip.IsOpen = true). As in the
    /// standard, a request with nothing to show opens nothing and leaves IsOpen as set.</summary>
    internal void OpenFor(DrawingElement target)
    {
        if (_disposed || _root.IsDisposed || !DrawingToolTip.HasContent(DrawingToolTip.GetTip(target))) return;
        if (ReferenceEquals(target, _target) && _tip?.IsOpen == true) { _latched = ToolTipTrigger.Click; return; }
        Select(target); _latched = ToolTipTrigger.Click; _leaving = false; _declined = false; Open();
    }
    /// <summary>Close the element's tooltip if it is the one shown (standard ToolTip.IsOpen = false).</summary>
    internal void CloseFor(DrawingElement target) { if (ReferenceEquals(target, _target)) Hide(); }
    private static DrawingElement? Find(IDrawingElement? hit, ToolTipTrigger trigger)
    {
        for (var node = hit; node is not null; node = node.VisualParent)
            if (node is DrawingElement element && DrawingToolTip.GetServiceEnabled(element) && (DrawingToolTip.GetTrigger(element) & trigger) != 0 &&
                (DrawingToolTip.GetTip(element) is not null || element.GetValueSource(DrawingToolTip.TipProperty) != MicroSugar.Mxui.Data.ValueSource.Default)) return element;
        return null;
    }
    private void Update(ToolTipTrigger trigger, IDrawingElement? hit)
    {
        if (_disposed || _root.IsDisposed) return;
        var candidate = Find(hit, trigger);
        if (candidate is not null)
        {
            Select(candidate);
            if (_leaving) { _leaving = false; Start(); }
            if (_tip?.IsClosing == true) Open();
            return;
        }
        if (_target is null || _latched != ToolTipTrigger.None || ReferenceEquals(Find(_hover, ToolTipTrigger.Hover), _target) || ReferenceEquals(Find(_focus, ToolTipTrigger.Focus), _target)) return;
        if (!_leaving) { _leaving = true; Start(); }
    }
    private void Select(DrawingElement target)
    {
        if (ReferenceEquals(target, _target)) return;
        Hide(); _target = target; _content = DrawingToolTip.GetTip(target);
        _quick = _lastOpenEnded != 0 &&
            (MxuiApplication.Timestamp() - _lastOpenEnded) * 1000d / Stopwatch.Frequency <= DrawingToolTip.GetBetweenShowDelay(target);
        if (_content is DrawingToolTip configured) { configured.PropertyChanged += ConfiguredChanged; configured.Disposed += ConfiguredDisposed; }
        var retiring = _retiring.FindIndex(entry => ReferenceEquals(entry.Target, target) && ReferenceEquals(entry.Content, _content));
        if (retiring >= 0)
        {
            var entry = _retiring[retiring]; _retiring.RemoveAt(retiring); _tip = entry.Tip; _owned = entry.Owned; _addedLogical = entry.AddedLogical;
            _tip.Closed -= RetiredClosed; _tip.Closed += ToolTipClosed;
        }
        target.PropertyChanged += TargetPropertyChanged;
        target.AncestryChanged += TargetChanged; target.Disposed += TargetChanged; target.VisualRootChanged += TargetRootChanged;
        Start();
    }
    private void Start() { _elapsed = 0; _started = MxuiApplication.Timestamp(); Invalidate(); }
    private void Invalidate()
    {
        if (_root.IsDisposed) return;
        if (_root is DrawingScene scene) scene.RequestContinuationFrame();
        else _root.InvalidateVisual();
    }
    public void Advance()
        => AdvanceElapsed((MxuiApplication.Timestamp() - _started) * 1000d / Stopwatch.Frequency);
    public void Advance(TimeSpan delta)
    { _elapsed += Math.Max(0, delta.TotalMilliseconds); AdvanceElapsed(_elapsed); }
    private void AdvanceElapsed(double elapsed)
    {
        if (_disposed || _root.IsDisposed || _target is not { } target) return;
        if (!Usable(target)) { Hide(); return; }
        if (_leaving)
        { if (elapsed >= DrawingToolTip.GetHideDelay(target)) Hide(); else Invalidate(); return; }
        if (!HasContent || _declined) return;
        if (_tip?.IsOpen == true) return;
        if (_quick || elapsed >= DrawingToolTip.GetShowDelay(target)) Open(); else Invalidate();
    }
    private void Open()
    {
        if (_target is not { } target || !Usable(target)) return;
        var content = DrawingToolTip.GetTip(target);
        if (!HasContent || _declined) return;
        if (_tip?.IsOpen != true)
        {
            if (!DrawingToolTip.RaiseToolTipOpening(target)) { _declined = true; return; }
            // A handler may have changed the tip, the target's tree or this service's state.
            if (_disposed || !ReferenceEquals(_target, target) || !Usable(target) || !HasContent) return;
            content = DrawingToolTip.GetTip(target);
        }
        if (_tip is null)
        {
            _owned = content is not DrawingToolTip;
            _tip = content as DrawingToolTip ?? new DrawingToolTip { Content = content };
            _tip.Closed += ToolTipClosed;
            _addedLogical = _tip.LogicalParent is null;
            if (_addedLogical) target.LogicalOnlyChildren.Add(_tip);
        }
        _tip.ApplyTargetSettings(target);
        if (!_tip.ShowAt(target)) { Hide(); return; }
        DrawingToolTip.PublishTipIsOpen(target, true);
    }
    private void TargetPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_target is not { } target) return;
        if (e.PropertyName == "Tip")
        {
            var content = DrawingToolTip.GetTip(target);
            if (!DrawingToolTip.HasContent(content)) { Hide(); Select(target); return; }
            if (_owned && content is not DrawingToolTip) { _content = content; if (_tip is not null) _tip.Content = content; else Start(); Invalidate(); }
            else if (!ReferenceEquals(content, _content)) { var latch = _latched; SelectAfterReplacement(target); _latched = latch; }
        }
        else if (e.PropertyName == "Trigger") { Hide(); }
    }
    private void SelectAfterReplacement(DrawingElement target) { Hide(); Select(target); }
    private void ConfiguredChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(DrawingToolTip.Content) or nameof(DrawingToolTip.ContentTemplate)) Start(); }
    private void ConfiguredDisposed(object? sender, EventArgs e) => Hide();
    public void Hide()
    {
        var tip = _tip; var target = _target; var owned = _owned; var added = _addedLogical; var content = _content;
        if (content is DrawingToolTip configured) { configured.PropertyChanged -= ConfiguredChanged; configured.Disposed -= ConfiguredDisposed; }
        _tip = null; _target = null; _content = null; _owned = _addedLogical = false; _leaving = false; _declined = false; _latched = ToolTipTrigger.None;
        if (target is not null)
        {
            target.PropertyChanged -= TargetPropertyChanged; target.AncestryChanged -= TargetChanged;
            target.Disposed -= TargetChanged; target.VisualRootChanged -= TargetRootChanged;
            DrawingToolTip.PublishTipIsOpen(target, false);
        }
        if (tip is null) return;
        tip.Closed -= ToolTipClosed;
        if (target is not null)
        {
            // State is already reset, so a handler that re-enters the service starts from a clean slate.
            if (tip.IsOpen && !tip.IsClosing && !_disposed) { _lastOpenEnded = MxuiApplication.Timestamp(); DrawingToolTip.RaiseToolTipClosing(target); }
            _retiring.Add((tip, target, content, owned, added)); tip.Closed += RetiredClosed;
            if (_disposed || !Usable(target)) tip.CloseImmediately(); else tip.Close(false);
            if (!tip.IsOpen && !tip.IsClosing) CleanupRetired(tip);
        }
        else if (owned) tip.Dispose();
    }
    private void RetiredClosed(object? sender, EventArgs e) { if (sender is DrawingToolTip tip) CleanupRetired(tip); }
    private void CleanupRetired(DrawingToolTip tip)
    {
        var index = _retiring.FindIndex(entry => ReferenceEquals(entry.Tip, tip));
        if (index < 0) return;
        var entry = _retiring[index]; _retiring.RemoveAt(index); tip.Closed -= RetiredClosed;
        if (entry.AddedLogical) entry.Target.LogicalOnlyChildren.Remove(tip);
        if (entry.Owned) tip.Dispose();
    }
    private bool Usable(IDrawingElement target)
    {
        if (!ReferenceEquals(DrawingTree.GetVisualRoot(target), _root)) return false;
        for (var node = target; node is not null; node = node.VisualParent)
            if (node.IsDisposed || node is DrawingElement { IsPointerInputSuspended: true } ||
                !node.IsVisible || !node.IsInputEnabled && !(target is DrawingElement owner && DrawingToolTip.GetShowOnDisabled(owner))) return false;
        return true;
    }
    private void TargetChanged(object? sender, EventArgs e) { if (_target is { } target && !Usable(target)) Hide(); }
    private void TargetRootChanged(object? sender, DrawingRootChangedEventArgs e) => TargetChanged(sender, EventArgs.Empty);
    private void ToolTipClosed(object? sender, EventArgs e)
    {
        // An empty bound title can temporarily withdraw presentation while the
        // caller's controlled IsOpen remains true. Keep its scope for restoration.
        if (sender is DrawingToolTip tip && tip.IsOpen && !HasContent) return;
        Hide();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; Hide(); _hover = _focus = null;
        foreach (var entry in _retiring.ToArray()) { entry.Tip.CloseImmediately(); CleanupRetired(entry.Tip); }
    }
}
