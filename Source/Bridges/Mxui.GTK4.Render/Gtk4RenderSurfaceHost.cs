using TextLayout = MicroSugar.Mxui.Rendering.TextLayout;
using Gtk;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

/// <summary>GTK4 software drawing host. Construct after GTK initialization on the UI-loop thread.
/// Exposes an Overlay containing the DrawingArea and accessibility-only peers; owns its
/// widgets and callbacks, not the renderer. No GPU API is selected.</summary>
public sealed partial class Gtk4RenderSurfaceHost : global::MicroSugar.Mxui.Typography.IFontCoverageSource, ITextLayoutProvider, IRenderSurfaceHost, IRenderSurface, IRenderSurfaceFailureFeature, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceExposeHost, IGtk4CairoFeature, IDrawingSurfaceFeature, IRenderSurfacePreRealizeTextLayoutFeature, IRenderSurfaceCursorFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceFrameClockFeature, IRenderSurfaceRasterFrameFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => Gtk4DrawingSession.DetachedCoverage;

    public string FrameClock => "GTK widget frame clock";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    private readonly DrawingSemanticBridge _semantics;
    private readonly Overlay _outer;
    private readonly Fixed _semanticLayer;
    private readonly Dictionary<int, Widget> _semanticPeers = new();
    private readonly Dictionary<int, TextBuffer> _semanticTextBuffers = new();
    private readonly Dictionary<int, GObject.SignalHandler<TextBuffer>> _semanticTextHandlers = new();
    private readonly Dictionary<int, DrawingSemanticNode> _semanticNodes = new();
    private readonly Dictionary<int, CheckButton> _radioGroups = new();
    private readonly Dictionary<int, int> _radioMembership = new();
    private readonly HashSet<int> _queriedSemanticIds = new();
    private bool _updatingSemantics;
    public void SetSemanticRoot(IDrawingContent? content)
    { CheckThread(); _semantics.SetRoot(content); }
    private void UpdateSemantics()
        => Gtk4NativeDrawingPhase.Run(UpdateSemanticsCore);
    private void UpdateSemanticsCore()
    {
        if (_disposed || _disposing) return;
        _updatingSemantics = true;
        try { UpdateSemanticPeers(); }
        finally { _updatingSemantics = false; }
    }
    private void UpdateSemanticPeers()
    {
        var visible = _semantics.Snapshot();
        var queried = new List<DrawingSemanticNode>(visible);
        foreach (var id in _queriedSemanticIds.ToArray())
            if (_semantics.TryGetNode(id, out var logical)) { if (queried.All(node => node.Id != id)) queried.Add(logical); }
            else _queriedSemanticIds.Remove(id);
        var nodes = queried;
        var live = new HashSet<int>();
        foreach (var node in nodes)
        {
            live.Add(node.Id);
            var multiline = node.Role == DrawingSemanticRole.TextBox &&
                _semantics.TryGetTextState(node.Id, out var state) &&
                (state.AcceptsReturn || state.Text.IndexOfAny(['\r', '\n']) >= 0);
            if (_semanticPeers.TryGetValue(node.Id, out var existing) &&
                (node.Role == DrawingSemanticRole.TextBox && (existing is TextView) != multiline ||
                node.Role == DrawingSemanticRole.TreeItem && existing is not Gtk4SemanticQueryPeer && (existing is Gtk.Expander) != (node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded)))
            {
                RemoveSemanticPeer(node.Id);
            }
            if (!_semanticPeers.TryGetValue(node.Id, out var peer))
            {
                var id = node.Id;
                peer = node.ValueState.HasValue && node.Role != DrawingSemanticRole.Group ? Entry.New() : node.Role switch
                {
                    DrawingSemanticRole.Group => Box.New(Gtk.Orientation.Vertical, 0),
                    DrawingSemanticRole.Slider or DrawingSemanticRole.ScrollBar or DrawingSemanticRole.SpinButton => Scale.NewWithRange(Gtk.Orientation.Horizontal, 0, 1, .01),
                    DrawingSemanticRole.ProgressBar => ProgressBar.New(),
                    DrawingSemanticRole.List or DrawingSemanticRole.Tree or DrawingSemanticRole.Tab or DrawingSemanticRole.ListItem or DrawingSemanticRole.TreeItem or DrawingSemanticRole.TabItem
                        when Gtk.Functions.GetMinorVersion() >= 10 => Gtk4SemanticQueryPeer.NewQuery(this, id),
                    DrawingSemanticRole.List or DrawingSemanticRole.Tree or DrawingSemanticRole.Tab => Box.New(Gtk.Orientation.Vertical, 0),
                    DrawingSemanticRole.Expander => Gtk.Expander.New(node.Name),
                    DrawingSemanticRole.TreeItem when node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded => Gtk.Expander.New(node.Name),
                    DrawingSemanticRole.Image => Image.New(),
                    DrawingSemanticRole.TextBox when multiline => TextView.New(),
                    DrawingSemanticRole.TextBox => Entry.New(),
                    DrawingSemanticRole.CheckBox or DrawingSemanticRole.RadioButton => CheckButton.NewWithLabel(node.Name),
                    DrawingSemanticRole.ToggleButton => ToggleButton.NewWithLabel(node.Name),
                    DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid or DrawingSemanticRole.Row => Box.New(Gtk.Orientation.Vertical, 0),
                    _ => Button.NewWithLabel(node.Name)
                };
                if (node.Role is not DrawingSemanticRole.TextBox and not DrawingSemanticRole.Image and not DrawingSemanticRole.CheckBox and not DrawingSemanticRole.RadioButton and not DrawingSemanticRole.ToggleButton)
                    peer.AccessibleRole = node.Role switch
                    {
                        DrawingSemanticRole.Group => AccessibleRole.Group,
                        DrawingSemanticRole.Slider => AccessibleRole.Slider, DrawingSemanticRole.ScrollBar => AccessibleRole.Scrollbar,
                        DrawingSemanticRole.SpinButton => AccessibleRole.SpinButton, DrawingSemanticRole.ProgressBar => AccessibleRole.ProgressBar,
                        DrawingSemanticRole.List => AccessibleRole.ListBox, DrawingSemanticRole.ListItem => AccessibleRole.Option,
                        DrawingSemanticRole.ComboBox => AccessibleRole.ComboBox, DrawingSemanticRole.ScrollViewer => AccessibleRole.Region,
                        DrawingSemanticRole.Tree => AccessibleRole.Tree, DrawingSemanticRole.TreeItem => AccessibleRole.TreeItem,
                        DrawingSemanticRole.Tab => AccessibleRole.TabList, DrawingSemanticRole.TabItem => AccessibleRole.Tab,
                        DrawingSemanticRole.Expander => AccessibleRole.Button, DrawingSemanticRole.Button => AccessibleRole.Button,
                        DrawingSemanticRole.DataGrid => AccessibleRole.Grid,
                        DrawingSemanticRole.TreeGrid => AccessibleRole.TreeGrid,
                        DrawingSemanticRole.Row => AccessibleRole.Row,
                        DrawingSemanticRole.ColumnHeader => AccessibleRole.ColumnHeader,
                        _ => AccessibleRole.GridCell
                    };
                // GTK keeps these handlers as long as the peer; they must not keep the host.
                var weak = new WeakReference<Gtk4RenderSurfaceHost>(this);
                if (peer is Gtk.Expander disclosurePeer) {
                    disclosurePeer.OnNotify += (sender, args) => {
                        if (weak.TryGetTarget(out var host) && !host._updatingSemantics && args.Pspec.GetName() == "expanded" && !host._semantics.SetExpanded(id, ((Gtk.Expander)sender).GetExpanded())) { host._semanticNodes.Remove(id); host.UpdateSemantics(); }
                    };
                    disclosurePeer.OnActivate += (_, _) => { if (weak.TryGetTarget(out var host) && !host._updatingSemantics && node.SelectionOwnerId > 0) host._semantics.SelectItem(id, true); };
                }
                if (peer is Gtk.Range rangePeer) rangePeer.OnValueChanged += (changed, _) => {
                    if (weak.TryGetTarget(out var host) && !host._updatingSemantics && !host._semantics.SetRangeValue(id, changed.GetValue())) { host._semanticNodes.Remove(id); host.UpdateSemantics(); }
                };
                if (peer is Button button) button.OnClicked += (_, _) => {
                    if (!weak.TryGetTarget(out var host) || host._updatingSemantics) return;
                    if (host._semantics.TryGetNode(id,out var current) && current.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded)
                        host._semantics.SetExpanded(id,current.ExpansionState != DrawingSemanticExpansionState.Expanded);
                    else host._semantics.Invoke(id);
                };
                if (peer is CheckButton check) check.OnToggled += (sender, _) =>
                {
                    if (weak.TryGetTarget(out var host) && !host._updatingSemantics && host._semantics.TryGetNode(id, out var current) &&
                        (current.Role != DrawingSemanticRole.RadioButton || sender.GetActive())) host._semantics.Invoke(id);
                };
                if (peer is Entry entry)
                {
                    if (node.ValueState.HasValue) entry.OnActivate += (_, _) => {
                        if (weak.TryGetTarget(out var host) && !host._updatingSemantics && host._semantics.TryGetNode(id, out var current)) {
                            if (current.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded)
                                host._semantics.SetExpanded(id, current.ExpansionState != DrawingSemanticExpansionState.Expanded);
                            else host._semantics.Invoke(id);
                        }
                    };
                    ((Gtk.Editable)entry).OnChanged += (editable, _) =>
                    {
                        if (!weak.TryGetTarget(out var host) || host._updatingSemantics) return;
                        if (host._semantics.TryGetValueState(id, out var scalar)) {
                            if (!host._semantics.SetValue(id, editable.GetText()) && editable.GetText() != scalar.Value) {
                                // GTK emits Changed while clearing the old text, before
                                // inserting its replacement. Do not re-enter rollback.
                                host._updatingSemantics = true;
                                try { editable.SetText(scalar.Value); }
                                finally { host._updatingSemantics = false; }
                            }
                            return;
                        }
                        if (!host._updatingSemantics && !host._semantics.SetText(id, editable.GetText(), editable.GetPosition()) &&
                            host._semantics.TryGetTextState(id, out var current))
                            editable.SetText(current.Text);
                    };
                }
                if (peer is TextView textView)
                {
                    var buffer = textView.GetBuffer();
                    _semanticTextBuffers.Add(id, buffer);
                    GObject.SignalHandler<TextBuffer> changedHandler = (changed, _) =>
                    {
                        if (!weak.TryGetTarget(out var host) || host._updatingSemantics || host._disposed || !host._semanticTextBuffers.ContainsKey(id)) return;
                        var value = BufferText(changed);
                        if (!host._semantics.SetText(id, value) && host._semantics.TryGetTextState(id, out var current))
                        {
                            host._updatingSemantics = true;
                            try { changed.SetText(current.Text, -1); }
                            finally { host._updatingSemantics = false; }
                        }
                    };
                    buffer.OnChanged += changedHandler;
                    _semanticTextHandlers.Add(id, changedHandler);
                    textView.SetWrapMode(Gtk.WrapMode.WordChar);
                }
                peer.SetCanTarget(false);
                peer.SetOpacity(0);
                _semanticLayer.Put(peer, (double)node.Bounds.X, (double)node.Bounds.Y);
                peer.SetVisible(true);
                _semanticPeers.Add(id, peer);
            }
            var known = _semanticNodes.TryGetValue(node.Id, out var previous);
            if (known && previous.Equals(node) && peer is not Entry && peer is not TextView) continue;
            _semanticNodes[node.Id] = node;
            if (peer is CheckButton checkPeer)
            {
                if (node.Role == DrawingSemanticRole.RadioButton)
                {
                    if (!_radioMembership.TryGetValue(node.Id, out var group) || group != node.SelectionGroupId)
                    {
                        // GTK's group is an intrusive list, not an idempotent property.
                        // Rejoining an existing group can create a cycle. Detach first
                        // when the semantic scope changes; ordinary checked updates
                        // must leave the native membership untouched.
                        checkPeer.SetGroup(null);
                        if (!_radioGroups.TryGetValue(node.SelectionGroupId, out var anchor))
                            _radioGroups.Add(node.SelectionGroupId, anchor = CheckButton.New());
                        checkPeer.SetGroup(anchor);
                        _radioMembership[node.Id] = node.SelectionGroupId;
                    }
                }
                checkPeer.Label = node.Name;
                checkPeer.SetActive(node.IsChecked == true);
                checkPeer.SetInconsistent(node.IsChecked is null);
            }
            else if (peer is ToggleButton togglePeer) { togglePeer.Label = node.Name; togglePeer.SetActive(node.IsChecked == true); }
            else if (peer is Button buttonPeer) buttonPeer.Label = node.Name;
            else if (peer is Entry scalarPeer && node.ValueState is { } scalar)
            {
                var editable = (Gtk.Editable)scalarPeer;
                if (editable.GetText() != scalar.Value) editable.SetText(scalar.Value);
                editable.Editable = !scalar.IsReadOnly;
            }
            else if (peer is Entry entryPeer && _semantics.TryGetTextState(node.Id, out var text))
            {
                entryPeer.PlaceholderText = node.Name;
                entryPeer.Visibility = !text.IsPassword;
                var editable = (Gtk.Editable)entryPeer;
                if (editable.GetText() != text.Text) editable.SetText(text.Text);
                editable.Editable = !text.IsReadOnly;
            }
            else if (peer is TextView textViewPeer && _semantics.TryGetTextState(node.Id, out var multilineText))
            {
                var buffer = _semanticTextBuffers[node.Id];
                if (BufferText(buffer) != multilineText.Text) buffer.SetText(multilineText.Text, -1);
                textViewPeer.SetEditable(!multilineText.IsReadOnly);
                textViewPeer.SetTooltipText(node.Name);
            }
            else peer.SetTooltipText(node.ValueState is { } description ? node.Name + ": " + description.Value : node.Name);
            UpdateSemanticPatterns(peer, node);
            if (peer is Gtk4SemanticQueryPeer queryPeer) queryPeer.AccessibleRole = node.Role switch
            {
                DrawingSemanticRole.List => AccessibleRole.ListBox, DrawingSemanticRole.Tree => AccessibleRole.Tree,
                DrawingSemanticRole.Tab => AccessibleRole.TabList, DrawingSemanticRole.ListItem => AccessibleRole.Option,
                DrawingSemanticRole.TreeItem => AccessibleRole.TreeItem, DrawingSemanticRole.TabItem => AccessibleRole.Tab,
                _ => AccessibleRole.Generic
            };
            peer.SetSensitive(node.IsEnabled);
            if (!known || !previous.Bounds.Equals(node.Bounds))
            {
                peer.SetSizeRequest(Math.Max(1, (int)Math.Ceiling(node.Bounds.Width)),
                    Math.Max(1, (int)Math.Ceiling(node.Bounds.Height)));
                _semanticLayer.Move(peer, node.Bounds.X, node.Bounds.Y);
            }
        }
        foreach (var id in _semanticPeers.Keys.Where(id => !live.Contains(id)).ToArray())
            RemoveSemanticPeer(id);
        UpdateSemanticHierarchy(nodes);
        var groups = new HashSet<int>(nodes.Where(node => node.Role == DrawingSemanticRole.RadioButton).Select(node => node.SelectionGroupId));
        foreach (var id in _radioGroups.Keys.Where(id => !groups.Contains(id)).ToArray())
        { _radioGroups[id].Dispose(); _radioGroups.Remove(id); }
    }
    private static string BufferText(TextBuffer buffer)
    {
        buffer.GetBounds(out var start, out var end);
        try { return buffer.GetText(start, end, true); }
        finally { start.Dispose(); end.Dispose(); }
    }
    private void RemoveSemanticPeer(int id)
    {
        var peer = _semanticPeers[id];
        // GTK walks accessible parent/sibling links while unmapping a widget.
        // Clear both directions before the first link can point at a released peer.
        ResetSemanticParent(id);
        foreach (var linked in _semanticParents.Where(pair => pair.Value.Parent == id || pair.Value.Next == id)
                     .Select(pair => pair.Key).ToArray())
            ResetSemanticParent(linked);
        if (_radioMembership.Remove(id) && peer is CheckButton radio) radio.SetGroup(null);
        if (peer is Gtk4SemanticQueryPeer query) query.QueryOwner = null;
        _queriedSemanticIds.Remove(id);
        _semanticLayer.Remove(peer);
        if (_semanticTextBuffers.Remove(id, out var buffer))
        {
            if (_semanticTextHandlers.Remove(id, out var handler)) buffer.OnChanged -= handler;
            buffer.Dispose();
        }
        peer.Dispose(); _semanticPeers.Remove(id); _semanticNodes.Remove(id);
    }
    private void ResetSemanticParent(int id)
    {
        // Only GTK 4.10+ registers entries in this map.
        if (_semanticParents.Remove(id) && _semanticPeers.TryGetValue(id, out var peer))
            Gtk.Internal.Accessible.SetAccessibleParent(peer.Handle.DangerousGetHandle(), IntPtr.Zero, IntPtr.Zero);
    }
    private static long _nextTraceId;
    private uint _semanticIdle;
    internal void ScheduleSemanticUpdate()
    {
        if (_disposed || _disposing || _semanticIdle != 0 || !_semantics.HasPendingUpdates) return;
        _semanticIdle = GLib.Functions.IdleAdd(200, () =>
        {
            _semanticIdle = 0;
            if (!_disposed && !_disposing) _semantics.FlushUpdates();
            return false;
        });
    }
    private readonly DrawingArea _area;
    private SurfaceLayoutLifetime? _layoutOwner;
    private SurfaceLayoutLifetime LayoutOwner => _layoutOwner ??= new(this);
    private readonly DrawingRasterEffectCache _effectCache = new();
    private readonly DrawingNativeImageCache<Gtk4DrawingSession.CachedImage> _imageCache = new();
    public DrawingRasterEffectStatistics EffectStatistics => _effectCache.Statistics;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly Gtk4UiCallbackGate _nativeCallbacks = new(Environment.CurrentManagedThreadId,
        static action =>
        {
            if (GLib.Functions.IdleAdd(200, () => { action(); return false; }) == 0)
                throw new InvalidOperationException("Could not schedule the GTK4 UI callback.");
        });
    private readonly long _traceId = System.Threading.Interlocked.Increment(ref _nextTraceId);
    private readonly string? _dpiTracePath = Environment.GetEnvironmentVariable("MXUI_GTK4_DPI_TRACE_FILE");
    // GirCore signal wrapper identity must be retained for reliable removal.
    private readonly Gtk4OwnedSignals _signals = new();
    private readonly GObject.SignalHandler<Widget> _realize, _unrealize, _map, _unmap;
    private readonly GObject.SignalHandler<DrawingArea, DrawingArea.ResizeSignalArgs> _resize;
    private readonly GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs> _notify;
    private Gdk.Surface? _surface;
    private SurfaceNotification? _surfaceNotification;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _surfaceNotify;
    private Cairo.Context? _context;
    private Gtk4DrawingSession? _drawingSession;
    private Gtk4SurfaceInput? _input;
    private Gtk.Window? _realizedWindow;
    private bool _inputRetired;
    internal void RetireNativeInput() => _inputRetired = true;
    private bool _available, _visible, _disposed, _drawing;
    private uint _tick;
    private long _generation;
    private string? _lastDpiTrace;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => LastError is null && !_disposed && !_disposing && _available;
    public bool IsVisible => !_disposed && !_disposing && _visible;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    Cairo.Context IGtk4CairoFeature.Context => _context ?? throw new InvalidOperationException("Cairo context is valid only inside Render.");

    public Gtk4RenderSurfaceHost()
    {
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, Announce);
        try
        {
            _outer = Overlay.New();
            _semanticLayer = Fixed.New();
            _area = DrawingArea.New();
            _area.Halign = Align.Fill;
            _area.Valign = Align.Fill;
            _area.Hexpand = _area.Vexpand = true;
            _realize = (_, _) => _nativeCallbacks.Run(OnCreated);
            _unrealize = (_, _) => _nativeCallbacks.Run(OnLost);
            _map = (_, _) => _nativeCallbacks.Run(RefreshFromSignal);
            _unmap = (_, _) => _nativeCallbacks.Run(RefreshFromSignal);
            _resize = (_, _) => _nativeCallbacks.Run(RefreshFromSignal);
            _notify = (_, _) => _nativeCallbacks.Run(RefreshFromSignal);
            _realize = _signals.Weak(_realize);
            _unrealize = _signals.Weak(_unrealize);
            _map = _signals.Weak(_map);
            _unmap = _signals.Weak(_unmap);
            _resize = _signals.Weak(_resize);
            _notify = _signals.Weak(_notify);
            _area.OnRealize += _realize;
            _area.OnUnrealize += _unrealize;
            _area.OnMap += _map;
            _area.OnUnmap += _unmap;
            _area.OnResize += _resize;
            _area.OnNotify += _notify;
            _outer.SetChild(_area);
            _semanticLayer.SetCanTarget(false);
            _semanticLayer.SetHexpand(true); _semanticLayer.SetVexpand(true);
            _outer.AddOverlay(_semanticLayer);
            PlatformView = new PlatformView<Widget>(_outer, _outer.Handle.DangerousGetHandle(), Dispose);
            _area.SetVisible(true);
            _semanticLayer.SetVisible(true); _outer.SetVisible(true);
        }
        catch (Exception error)
        {
            // Construction has not exposed this host: suppress detach notifications during rollback.
            StateChanged = null; Frame = null;
            _available = _visible = false;
            DrawingSessionCleanup.Rollback(error, Dispose);
            throw;
        }
    }

    private SharedSurfaceCompositionFeature? _compositionFeature;
    private Cairo.Context? _textMeasurement;
    private RenderSurfaceInfo? _textMeasurementInfo;

    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request) =>
        ((IRenderSurfaceTextLayoutFeature)this).CreateTextLayout(request)
        ?? throw new NotSupportedException("Text measurement is unavailable.");

    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    TextLayout IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request)
    {
        CheckThread();
        var context = _textMeasurement ?? throw new InvalidOperationException("The Pango measurement context is unavailable.");
        var generation = Info.Generation;
        TextLayout Shape(TextLayoutRequest value) => Gtk4TextLayout.Create(context, value, LayoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    private void CaptureTextMeasurement(Cairo.Context active)
    {
        if (ReferenceEquals(_textMeasurementInfo, Info)) return;
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1);
        var context = new Cairo.Context(surface);
        try { GtkCairoTextContext.CopyShapingState(active.Handle.DangerousGetHandle(), context.Handle.DangerousGetHandle()); }
        catch { context.Dispose(); throw; }
        _textMeasurement?.Dispose();
        _textMeasurement = context;
        _textMeasurementInfo = Info;
    }

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) ||
            typeof(TFeature) == typeof(IRenderSurfacePreRealizeTextLayoutFeature))
        {
            CheckThread();
            if (_disposed || _disposing || !OperatingSystem.IsLinux()) return null;
            // The first real drawing context still replaces this provisional measurement context.
            _textMeasurement ??= GtkCairoTextContext.CreateInitialMeasurement(GtkViewLayout.GetGtkToDeviceScale(_area));
            return this as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature))
            return !_disposed && !_disposing && ReferenceEquals(_textMeasurementInfo, Info) ? this as TFeature : null;
        CheckThread();
        if (_disposed || _disposing) return null;
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentSpringFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))) || typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionDiagnosticsFeature))
        {
            var independent = GetIndependentComposition();
            if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionDiagnosticsFeature)) return (independent ?? _x11Diagnostics) as TFeature;
            return independent is IRenderSurfaceIndependentCompositionDiagnosticsFeature { IsReady: false } ? null : independent as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, "GTK4 Cairo / retained replay"));
        }
        CheckThread();
        if (_disposed) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputContentFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputMethodFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature))
            return (TFeature)(object)(_input ??= new Gtk4SurfaceInput(_area, () => !_disposed && !_disposing && !_inputRetired));
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
            return (TFeature)(object)(_nativeOverlay ??= new Gtk4NativeOverlay(_outer, (controller, dx, dy, position) => _input?.ForwardNativeScroll(controller, dx, dy, position) ?? false) { SurfaceCovered = RevokeX11Surface });
        return this as TFeature;
    }
    private Gtk4NativeOverlay? _nativeOverlay;
    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Rgba32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (!ReferenceEquals(Info, info)) return false;
        using var drawing = (Gtk4DrawingSession)BeginDraw();
        drawing.DrawRasterFrame(info, pixels, rowBytes);
        return true;
    }

    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_disposed || _disposing) throw new ObjectDisposedException(nameof(Gtk4RenderSurfaceHost));
        if (_context is null) throw new InvalidOperationException("BeginDraw is only valid inside Render.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        CaptureTextMeasurement(_context);
        return _drawingSession = new Gtk4DrawingSession(_context, Info, LayoutOwner,
            () => _drawingSession = null, _effectCache, _imageCache);
    }

    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed || _disposing) throw new ObjectDisposedException(nameof(Gtk4RenderSurfaceHost));
        Gtk4NativeDrawingPhase.Run(() =>
        {
            if (_disposed || _disposing) return;
            GtkViewLayout.ApplyFrame(_outer, rect);
            ScheduleIndependentMove();
        });
    }

    private CursorShape _pendingCursor;
    private bool _cursorCommitScheduled;

    public void SetCursor(CursorShape shape)
    {
        CheckThread();
        if (_disposed || _disposing) throw new ObjectDisposedException(nameof(Gtk4RenderSurfaceHost));
        _pendingCursor = shape;
        if (_cursorCommitScheduled) return;

        // Keep the most recent pending shape on the native host. The shared
        // view can suppress a duplicate request while GTK is still in Draw.
        _cursorCommitScheduled = true;
        try { Gtk4NativeDrawingPhase.Run(CommitCursor); }
        catch { _cursorCommitScheduled = false; throw; }
    }

    private void CommitCursor()
    {
        _cursorCommitScheduled = false;
        if (!_disposed && !_disposing)
            _area.SetCursor(Gdk.Cursor.NewFromName(MapCursor(_pendingCursor), null));
    }

    internal static string MapCursor(CursorShape shape) => shape switch
    {
        CursorShape.Default or CursorShape.Arrow => "default",
        CursorShape.IBeam => "text",
        CursorShape.Wait => "wait",
        CursorShape.Cross => "crosshair",
        CursorShape.SizeUpDown => "ns-resize",
        CursorShape.SizeLeftRight => "ew-resize",
        CursorShape.SizeNorthWestSouthEast => "nwse-resize",
        CursorShape.SizeNorthEastSouthWest => "nesw-resize",
        CursorShape.SizeAll => "move",
        CursorShape.No => "not-allowed",
        CursorShape.Hand => "pointer",
        CursorShape.Help => "help",
        CursorShape.UpArrow => "n-resize",
        CursorShape.None => "none",
        _ => "default",
    };

    public void RequestFrame()
    {
        CheckThread();
        if (_disposed || _disposing || _tick != 0 || !IsAvailable || !IsVisible) return;
        var request = _frameRequest.Begin();
        DrawingFrameScheduling.Register(() =>
        {
            _tick = _area.AddTickCallback((_, _) =>
            {
                if (!_frameRequest.IsCurrent(request)) return false;
                _frameRequest.Cancel();
                _tick = 0;
                if (IsAvailable && IsVisible) _area.QueueDraw();
                return false;
            });
            if (_tick == 0) throw new InvalidOperationException("GTK failed to register a frame callback.");
        }, CancelFrame);
    }
    public void CancelFrame()
    {
        CheckThread();
        _frameRequest.Cancel();
        if (_tick == 0) return;
        var tick = _tick;
        _tick = 0;
        _area.RemoveTickCallback(tick);
    }

    private void OnCreated()
    {
        if (_disposed || _disposing || _available) return;
        _available = true;
        _generation++;
        var target = new WeakReference<Gtk4RenderSurfaceHost>(this);
        _area.SetDrawFunc((area, context, width, height) => { if (target.TryGetTarget(out var host)) host.Draw(area, context, width, height); });
        _realizedWindow = _area.GetRoot() as Gtk.Window;
        if (_realizedWindow is { } window)
            WindowHandler.TrackRenderSurface(window, ReleaseAfterWindowClose);
        _surface = _area.GetNative()?.GetSurface();
        if (_surface is not null)
        {
            var notification = _surfaceNotification = new SurfaceNotification(this);
            _surfaceNotify = notification.OnNotify;
            _surface.OnNotify += _surfaceNotify;
        }
        RefreshState(force: true);
    }

    private void OnLost()
    {
        if (_disposed || !_available) return;
        if (_realizedWindow is { } window)
            WindowHandler.UntrackRenderSurface(window, ReleaseAfterWindowClose);
        _realizedWindow = null;
        _surfaceNotification?.Retire();
        _surfaceNotification = null;
        if (_surface is not null && _surfaceNotify is not null) _surface.OnNotify -= _surfaceNotify;
        _surfaceNotify = null;
        _surface = null;
        _available = _visible = false;
        DrawingSessionCleanup.Run(CancelFrame, () => _area.SetDrawFunc(null), _effectCache.Clear,
            () => StateChanged?.Invoke(this, EventArgs.Empty));
    }

    // The borrowed GDK surface may cache GirCore delegates after disconnect.
    private sealed class SurfaceNotification(Gtk4RenderSurfaceHost owner)
    {
        private Gtk4RenderSurfaceHost? _owner = owner;

        internal void OnNotify(GObject.Object sender, GObject.Object.NotifySignalArgs args)
        {
            if (_owner is { } host)
                host._nativeCallbacks.Run(host.RefreshFromSignal);
        }

        internal void Retire() => _owner = null;
    }

    private void RefreshFromSignal() { if (!_disposing && !_disposed) RefreshState(); }

    private void RefreshState(bool force = false)
    {
        if (_disposed || _disposing) return;
        var width = Math.Max(0, _area.GetWidth());
        var height = Math.Max(0, _area.GetHeight());
        // Map precedes allocation on Wayland. Capability queries from StateChanged
        // must not create a native compositor for an empty target.
        var visible = _available && width > 0 && height > 0 && _area.GetMapped() && _area.GetVisible();
        var gtkScale = GtkViewLayout.GetGtkToDeviceScale(_area);
        var dipToGtk = GtkViewLayout.GetLogicalToGtkScale(_area);
        var nextInfo = CreateInfo(width, height, dipToGtk, gtkScale, _generation);
        var changed = Info.LogicalSize.Width != nextInfo.LogicalSize.Width ||
            Info.LogicalSize.Height != nextInfo.LogicalSize.Height ||
            Info.PixelWidth != nextInfo.PixelWidth || Info.PixelHeight != nextInfo.PixelHeight ||
            Info.ScaleX != nextInfo.ScaleX || Info.Generation != nextInfo.Generation;
        if (changed) Info = nextInfo;
        var visibilityChanged = visible != _visible;
        _visible = visible;
        if (!visible) CancelFrame();
        ScheduleIndependentMove();
        WriteDpiTrace(width, height, dipToGtk, gtkScale, visible);
        if (changed || visibilityChanged || force) StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void WriteDpiTrace(int width, int height, double dipToGtk, double gtkScale, bool visible)
    {
        if (string.IsNullOrWhiteSpace(_dpiTracePath)) return;

        var gdkScale = _surface is not null && Gtk.Functions.CheckVersion(4, 12, 0) is null
            ? _surface.GetScale().ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "unavailable";
        var measurements = FormattableString.Invariant($"RenderHost={_traceId} Mapped={visible} GtkAllocation={width}x{height} Logical={Info.LogicalSize.Width}x{Info.LogicalSize.Height} Pixels={Info.PixelWidth}x{Info.PixelHeight} GtkScaleFactor={_area.GetScaleFactor()} GdkSurfaceScale={gdkScale} DipToGtk={dipToGtk} GtkToDevice={gtkScale} InfoScale={Info.ScaleX} Generation={Info.Generation}");
        if (measurements == _lastDpiTrace) return;

        try
        {
            System.IO.File.AppendAllText(_dpiTracePath,
                $"{DateTimeOffset.Now:O} PID={Environment.ProcessId} {measurements}{Environment.NewLine}");
            _lastDpiTrace = measurements;
        }
        catch (System.IO.IOException) { /* Opt-in diagnostics must not break drawing. */ }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (NotSupportedException) { }
    }

    internal static RenderSurfaceInfo CreateInfo(int width, int height, double dipToGtk,
        double gtkToDevice, long generation)
    {
        var scale = dipToGtk * gtkToDevice;
        return new RenderSurfaceInfo(new Size(width / dipToGtk, height / dipToGtk),
            checked((int)Math.Ceiling(width * gtkToDevice)),
            checked((int)Math.Ceiling(height * gtkToDevice)), scale, generation);
    }


    public Exception? LastError { get; private set; }
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && !_disposing && LastError is null;

    public bool RequestRecovery()
    {
        CheckThread();
        if (_disposed || _disposing) return false;
        LastError = null;
        return true;
    }

    private void Draw(DrawingArea area, Cairo.Context cr, int width, int height)
    {
        try { DrawFrame(area, cr, width, height); }
        catch (Exception error)
        {
            LastError = error;
            CancelFrame();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void DrawFrame(DrawingArea area, Cairo.Context cr, int width, int height)
    {
        using var nativePhase = Gtk4NativeDrawingPhase.Enter();
        if (_disposed || _disposing || !IsAvailable || _drawing) return;
        _drawing = true;
        var saved = false;
        DrawingSessionCleanup.Run(() =>
        {
            cr.Save();
            if (cr.Status != Cairo.Status.Success)
                throw new InvalidOperationException($"Cairo state save failed: {cr.Status}.");
            saved = true;
            // GTK supplies the device transform; Core drawing commands are in DIP.
            var dipToGtk = GtkViewLayout.GetLogicalToGtkScale(_area);
            cr.Scale(dipToGtk, dipToGtk);
            // No widget property changes here: native damage may require an unsolicited draw.
            RefreshState();
            var feature = _x11Composition;
            var capture = feature is { NeedsBackdrop: true };
            Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs());
            CancelFrame();
            using var image = capture ? new Cairo.ImageSurface(Cairo.Format.Argb32, Info.PixelWidth, Info.PixelHeight) : null;
            using var offscreen = image == null ? null : new Cairo.Context(image);
            offscreen?.Scale(Info.ScaleX, Info.ScaleY);
            _context = offscreen ?? cr;
            if (IsVisible) Frame?.Invoke(this, _area.GetFrameClock() is { } clock
                ? new RenderSurfaceFrameEventArgs(TimeSpan.FromTicks(clock.GetFrameTime() * 10), "gdk-frame-clock") : RenderSurfaceFrameEventArgs.MonotonicNow());
            if (image != null)
            {
                _drawingSession?.Dispose();
                _drawingSession = null;
                image.Flush();
                cr.Scale(1 / Info.ScaleX, 1 / Info.ScaleY);
                cr.SetSourceSurface(image, 0, 0);
                cr.Paint();
                if (!CanCoverX11Surface())
                    feature!.RejectBackdrop("The window is transparent, shaped, or contains a visible native overlay.");
                else
                    feature!.CommitBackdrop(image.GetData().ToArray());
            }
        },
        () => _drawingSession?.Dispose(),
        () => { if (saved) cr.Restore(); },
        () => { _drawingSession = null; _context = null; _drawing = false; },
        ScheduleSemanticUpdate);
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Render host must be accessed on its GTK4 UI thread.");
    }

    private void ReleaseAfterWindowClose(Gtk.Window window)
    {
        if (_disposing) return;
        var root = _area.GetRoot();
        if (root is null || ReferenceEquals(root, window)) PlatformView.Dispose();
    }

    private readonly DrawingFrameRequest _frameRequest = new();
    private bool _disposing;

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        // Retire immediately, but release GTK resources only after the native
        // snapshot using this or another surface has returned to the main loop.
        _disposing = true;
        _nativeCallbacks.Dispose();
        Gtk4NativeDrawingPhase.Run(DisposeNativeResources);
    }

    private void DisposeNativeResources()
    {
        DrawingSessionCleanup.Run(
            () => { if (PlatformView.IsDisposed) StateChanged?.Invoke(this, EventArgs.Empty); },
            _semantics.Dispose,
            ReleaseIndependentComposition,
            () => { if (_semanticIdle != 0) GLib.Functions.SourceRemove(_semanticIdle); _semanticIdle = 0; },
            OnLost,
            () => _input?.Dispose(),
            () => _nativeOverlay?.Dispose(),
            _effectCache.Clear,
            _imageCache.Dispose,
            () => { _textMeasurement?.Dispose(); _textMeasurement = null; _textMeasurementInfo = null; },
            () => { if (_layoutOwner is not null) _layoutOwner.IsDisposed = true; _disposed = true; },
            CancelFrame,
            () => Gtk4RetiredWidgets.Retire(_outer),
            () => _area.OnRealize -= _realize,
            () => _area.OnUnrealize -= _unrealize,
            () => _area.OnMap -= _map,
            () => _area.OnUnmap -= _unmap,
            () => _area.OnResize -= _resize,
            () => _area.OnNotify -= _notify,
            () => { foreach (var id in _semanticPeers.Keys.ToArray()) RemoveSemanticPeer(id); },
            () => { foreach (var anchor in _radioGroups.Values) anchor.Dispose(); _radioGroups.Clear(); },
            () => _outer.RemoveOverlay(_semanticLayer),
            () => _outer.SetChild(null),
            () => { if (_area.GetParent() is not null) _area.Unparent(); },
            () => _semanticLayer.Dispose(),
            () => _area?.Dispose(),
            () => _outer.Dispose(),
            () => { StateChanged = null; Frame = null; Exposed = null; });
    }
}
