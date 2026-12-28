using System.Windows.Forms;
using System.Drawing;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Borrowed GDI+ drawing target. Graphics is available only during Render; never dispose or retain it.</summary>
public interface IWinFormsPaintFeature : IRenderSurfaceFeature
{
    Graphics Graphics { get; }
}

/// <summary>Software/native-paint host, not a promised GPU swapchain.
/// Create, operate and dispose on the WinForms UI thread. Continuous requests are paced by a
/// monitor-specific vertical blank and delivered through Paint. Native waits never block the UI.</summary>
public sealed partial class WinFormsRenderSurfaceHost : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceDamageHost, IRenderSurfaceExposeHost, IWinFormsPaintFeature, IDrawingSurfaceFeature, IRenderSurfaceTransientPreShowTextLayoutFeature, ITextLayoutProvider, MicroSugar.Mxui.Typography.IFontCoverageSource, IRenderSurfaceCursorFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceDefaultRendererFeature, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceFailureFeature, IRenderSurfaceFrameClockFeature
{
    public string FrameClock => IsDisplaySynchronized ? "Windows monitor vertical blank" : "Windows compatibility clock (16 ms)";
    public bool IsDisplaySynchronized => _displayClock.IsDisplaySynchronized;
    public Exception? SynchronizationError => _displayClock.SynchronizationError;
    private Exception? _nativeError;
    public Exception? LastError => _nativeError ?? (_gpuDrawing as IRenderSurfaceFailureFeature)?.LastError;
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && LastError is null;
    public bool RequestRecovery()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinFormsRenderSurfaceHost));
        var independent = _independentComposition; _independentComposition = null;
        independent?.Dispose();
        if (_gpuDrawing is not null && (_gpuDrawing is not IRenderSurfaceRecoveryFeature feature || !feature.RequestRecovery())) return false;
        _nativeError = null; _alphaBitmap?.Dispose(); _alphaBitmap = null;
        _generation++; OnChanged(this, EventArgs.Empty); return true;
    }
    private void NativeFailed(Exception error)
    {
        _nativeError = error; CancelFrame();
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception observer) { Console.Error.WriteLine(observer); }
    }
    public void SetSemanticRoot(IDrawingContent? content)
    {
        CheckThread();
        if (_disposed) return;
        if (content?.IsDisposed == true) throw new ObjectDisposedException(nameof(content));
        if (ReferenceEquals(_semanticRoot, content)) return;
        if (_semanticRoot != null)
        { _semanticRoot.Invalidated -= SemanticChanged; _semanticRoot.Disposed -= SemanticRootDisposed; }
        _semanticRoot = content;
        _semanticPending = false;
        _control.SemanticRoot = content;
        _control.UpdateUiaRoot(content);
        _control.ResetSemanticAccessibility();
        if (content != null)
        { content.Invalidated += SemanticChanged; content.Disposed += SemanticRootDisposed; }
        _control.NotifySemanticChanged();
    }
    private IDrawingContent? _semanticRoot;
    private bool _semanticPending;
    private void SemanticRootDisposed(object? sender, EventArgs e) => SetSemanticRoot(null);
    private void SemanticChanged(object? sender, EventArgs e) => _semanticPending = true;
    private void FlushSemanticChanges()
    {
        if (!_semanticPending || _disposed) return;
        _semanticPending = false;
        using var timing = RenderPerformanceDiagnostics.Begin("Surface.Semantics", nameof(WinFormsRenderSurfaceHost));
        _control.NotifySemanticChanged();
    }
    public void SetCursor(MicroSugar.Mxui.Input.CursorShape shape)
    {
        CheckThread();
        if (_disposed) return;
        _control.Cursor = MicroSugar.Mxui.WinForms.PanelHandler.MapCursor(shape);
    }
    private sealed partial class SurfaceControl : Control
    {
        private WinFormsSurfaceInput? _input;
        internal WinFormsSurfaceInput GetInput() => _input ??= new WinFormsSurfaceInput(this);

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal IDrawingContent? SemanticRoot { get; set; }
        private SurfaceAccessibleObject? _semanticAccessible;
        protected override AccessibleObject CreateAccessibilityInstance()
            => _semanticAccessible = new SurfaceAccessibleObject(this);
        internal void ResetSemanticAccessibility() => _semanticAccessible?.Reset();
        internal void NotifyAccessibility(AccessibleEvents kind) => AccessibilityNotifyClients(kind, -1);
        public void NotifySemanticChanged()
        {
            if (IsHandleCreated && !IsDisposed)
            {
                _uiaRoot?.RefreshEvents();
                _semanticAccessible?.RefreshEvents();
            }
        }
        public event EventHandler? SurfaceDestroying;
        private readonly bool _gpuDrawing;
        private readonly bool _ownDc;
        private bool _surfaceDestroying;
        public SurfaceControl(bool gpuDrawing, bool ownDc, bool readNativeDamage)
        {
            _readNativeDamage = readNativeDamage;
            _gpuDrawing = gpuDrawing; _ownDc = ownDc;
            // Use the standard control policy; text binding must not force
            // native/full-shape conversion or close the user-selected IME.
            ImeMode = ImeMode.Inherit;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, !gpuDrawing);
        }
        protected override CreateParams CreateParams
        {
            get { var parameters = base.CreateParams; if (_ownDc) parameters.ClassStyle |= 0x20; return parameters; }
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        { if (!_gpuDrawing) base.OnPaintBackground(e); }
        protected override void OnHandleCreated(EventArgs e)
        {
            _surfaceDestroying = false;
            base.OnHandleCreated(e);
        }
        private void NotifySurfaceDestroying()
        {
            if (_surfaceDestroying) return;
            _surfaceDestroying = true;
            SurfaceDestroying?.Invoke(this, EventArgs.Empty);
        }
        protected override void DestroyHandle()
        {
            // Managed teardown can release WGL while the HWND/DC is still usable.
            // Parent-driven native destruction is covered by WM_DESTROY as well.
            if (!_ownDc) { base.DestroyHandle(); return; }
            try { NotifySurfaceDestroying(); }
            finally { base.DestroyHandle(); }
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            ResetUiaRoot();
            DrawingSessionCleanup.Run(
                NotifySurfaceDestroying,
                () => base.OnHandleDestroyed(e));
        }
    }
    private readonly SurfaceControl _control;
    private readonly IRenderSurfaceGpuDrawingFeature? _gpuDrawing;
    private readonly bool _ownsGpuDrawing;
    private readonly WindowsDisplayFrameClock _displayClock;
    private readonly object _layoutOwner = new();
    private readonly DrawingRasterEffectCache _effectCache = new();
    private readonly DrawingNativeImageCache<Bitmap> _imageCache = new();
    private readonly GdiPathCache _pathCache = new();
    public DrawingRasterEffectStatistics EffectStatistics => _effectCache.Statistics;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private Graphics? _graphics;
    private WinFormsDrawingSession? _drawingSession;
    private Rect? _damage;
    private bool _available, _disposed;
    private long _generation;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsVisible => !_disposed && _control.Visible;
    public bool IsAvailable => _available && !_disposed && LastError is null && _gpuDrawing is not IWinFormsGpuFrameFeature { IsAvailable: false };
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public Graphics Graphics => _graphics ?? throw new InvalidOperationException("Graphics is valid only inside Render.");
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;

    public WinFormsRenderSurfaceHost() : this(null, false) { }

    /// <summary>Explicit GPU 2D session backend. Native input, IME, accessibility, focus and
    /// scheduling are unchanged; GDI double buffering is disabled so it cannot overwrite DXGI.
    /// Default construction keeps the existing independent software path.</summary>
    public WinFormsRenderSurfaceHost(IRenderSurfaceGpuDrawingFeature? gpuDrawing, bool ownsGpuDrawing = true)
    {
        _gpuDrawing = gpuDrawing; _ownsGpuDrawing = ownsGpuDrawing;
        try
        {
            _control = new SurfaceControl(gpuDrawing is not null,
                (gpuDrawing as IWinFormsGpuFrameFeature)?.RequiresOwnDc == true, SupportsRegionDamage);
            _displayClock = new WindowsDisplayFrameClock(action => _control.BeginInvoke(action));
            _control.HandleCreated += OnCreated;
            _control.SurfaceDestroying += OnDestroying;
            _control.SizeChanged += OnChanged;
            _control.VisibleChanged += OnChanged;
            _control.DpiChangedAfterParent += OnChanged;
            _control.ParentChanged += OnParentChanged;
            _control.Paint += OnPaint;
            if (_gpuDrawing is IWinFormsGpuFrameFeature frames) frames.StateChanged += OnGpuChanged;
            _ = _control.Handle;
            PlatformView = new ControlPlatformView<Control>(_control, Dispose);
            _control.Disposed += OnControlDisposed;
        }
        catch (Exception error)
        {
            // Construction has not exposed this host: suppress detach notifications during rollback.
            StateChanged = null; Frame = null;
            _available = false;
            DrawingSessionCleanup.Rollback(error, Dispose);
            throw;
        }
    }
    private WinFormsNativeOverlay? _nativeOverlay;
    private void OnControlDisposed(object? sender, EventArgs e) => PlatformView.Dispose();
    private SharedSurfaceCompositionFeature? _compositionFeature;
    internal bool EnablePreShowTextLayout { get; init; }
    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request) =>
        ((IRenderSurfaceTextLayoutFeature)this).CreateTextLayout(request)
            ?? throw new NotSupportedException("The active text backend is unavailable.");
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new System.ArgumentNullException(nameof(paragraph)));

    MicroSugar.Mxui.Typography.IFontCoverage MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => WinFormsDrawingSession.DetachedCoverage;
    private TextLayoutScope? _textScope;
    // Shared by layouts created inside and outside a frame.
    private TextLayoutScope TextScope(RenderSurfaceInfo info) => _textScope is { } current && current.Matches(info)
        ? current : _textScope = new(info, () => _disposed ? null : Info);

    TextLayout IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request)
    {
        CheckThread();
        using var graphics = _control.CreateGraphics();
        var info = Info;
        graphics.PageUnit = GraphicsUnit.Pixel;
        graphics.PageScale = 1;
        graphics.ResetTransform();
        graphics.ScaleTransform((float)info.ScaleX, (float)info.ScaleY);
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var scope = TextScope(info);
        TextLayout Shape(TextLayoutRequest value) => WinFormsDrawingSession.CreateLayout(graphics, value, _layoutOwner, info.Generation)
            .BindGeometry(scope, graphics, info.ScaleX, info.ScaleY);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    private static readonly GlassSnapshotFeature GlassBackdrop = new(new WinFormsDrawingSnapshotBackend());
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(GlassSnapshotFeature)) return GlassBackdrop as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature))
            return EnablePreShowTextLayout && !_disposed && !_disposing && _control.Parent is not null ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceRegionDamageFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceSparseTraversalFeature))
            return !_disposed && !_disposing && SupportsRegionDamage ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceRasterFrameFeature))
            return _gpuDrawing is null && !_disposed && !_disposing ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature))
            return _disposed ? null : _gpuDrawing is null ? this as TFeature : _gpuDrawing as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceRecoveryFeature) || typeof(TFeature) == typeof(IRenderSurfaceFailureFeature)) return !_disposed ? this as TFeature : null;
        if (_gpuDrawing is IWinFormsGpuFrameFeature)
        {
            if (!_disposed && _gpuDrawing is TFeature gpuFeature) return gpuFeature;
            if (typeof(TFeature) == typeof(IDrawingSurfaceFeature) || typeof(TFeature) == typeof(IWinFormsPaintFeature) ||
                typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature) || typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) ||
                typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) ||
                (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))) return null;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceDefaultRendererFeature))
            return !_disposed && _gpuDrawing is not null ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceGpuDrawingFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceGraphicsDeviceFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceGpuFeature) ||
            typeof(TFeature) == typeof(ICompositionSurfaceInteropFeature))
            return !_disposed ? _gpuDrawing as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))))
            return GetIndependentComposition() as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, _gpuDrawing?.BackendName ?? "WinForms / GDI+ retained replay",
                directPresentation: _gpuDrawing is not null, gpuSurfaceImport: _gpuDrawing is ICompositionSurfaceInteropFeature));
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputContentFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputMethodFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature))
        {
            CheckThread();
            return _control.GetInput() as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
        {
            CheckThread();
            return _disposed ? null : (TFeature)(object)(_nativeOverlay ??= new WinFormsNativeOverlay(_control));
        }
        return this as TFeature;
    }
    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_gpuDrawing is not null) throw new NotSupportedException("Use the GPU renderer for this explicitly GPU-backed host.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        return _drawingSession = new WinFormsDrawingSession(Graphics, Info, _layoutOwner,
            () => _drawingSession = null, _effectCache, _imageCache, _pathCache, TextScope(Info));
    }
    public IRenderSurfaceRenderer DecorateRenderer(IRenderSurfaceRenderer renderer)
        => _gpuDrawing is not null ? renderer.UseGpu2DRender() : renderer;
    public void SetFrame(Rect rect)
    {
        CheckThread();
        var scale = _control.DeviceDpi / 96d;
        _control.SetBounds((int)Math.Round(rect.X * scale), (int)Math.Round(rect.Y * scale),
            Math.Max(0, (int)Math.Round(rect.Width * scale)), Math.Max(0, (int)Math.Round(rect.Height * scale)));
    }
    public void RequestFrame()
    {
        CheckThread();
        if (!_disposed && !_disposing && IsAvailable && IsVisible && !_displayClock.IsPending)
        {
            var request = _frameRequest.Begin();
            DrawingFrameScheduling.Register(() =>
            {
                _displayClock.RequestFrame(_control.Handle, () => OnTick(request), NativeFailed);
            }, CancelFrame);
        }
    }
    private sealed class SurfaceAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly SurfaceControl _owner;
        private ConditionalWeakTable<IDrawingSemanticElement, ElementAccessibleObject> _cache = new();
        private (IDrawingSemanticElement Element, IDrawingElement Parent)[] _structure = Array.Empty<(IDrawingSemanticElement, IDrawingElement)>();
        private sealed class SemanticState
        {
            internal bool Known, Enabled, Focused;
            internal string? Name, Text;
            internal bool? Checked;
        }
        private readonly ConditionalWeakTable<IDrawingSemanticElement, SemanticState> _states = new();
        public void RefreshEvents()
        {
            var current = new List<(IDrawingSemanticElement Element, IDrawingElement Parent)>();
            if (_owner.SemanticRoot is { } root) Append(root, current);
            var structureChanged = _structure.Length != current.Count;
            for (var i = 0; !structureChanged && i < current.Count; i++)
                structureChanged = !ReferenceEquals(_structure[i].Element, current[i].Element) ||
                    !ReferenceEquals(_structure[i].Parent, current[i].Parent);
            var namesChanged = false; var valuesChanged = false; var statesChanged = false; var focused = false;
            foreach (var (element, _) in current)
            {
                var state = _states.GetValue(element, _ => new SemanticState());
                var name = element.SemanticName;
                var text = (element as IDrawingSemanticValueElement)?.SemanticValueState.Value ??
                    (element as IDrawingSemanticTextElement)?.SemanticTextState.Text;
                var check = (element as IDrawingSemanticToggleElement)?.SemanticIsChecked;
                if (state.Known)
                {
                    namesChanged |= state.Name != name;
                    valuesChanged |= state.Text != text;
                    statesChanged |= state.Enabled != element.IsSemanticEnabled || state.Checked != check || state.Focused != element.IsFocused;
                    focused |= !state.Focused && element.IsFocused;
                }
                state.Known = true; state.Name = name; state.Text = text; state.Checked = check;
                state.Enabled = element.IsSemanticEnabled; state.Focused = element.IsFocused;
            }
            _structure = current.ToArray();
            if (structureChanged) _owner.NotifyAccessibility(AccessibleEvents.Reorder);
            if (namesChanged) _owner.NotifyAccessibility(AccessibleEvents.NameChange);
            if (valuesChanged) _owner.NotifyAccessibility(AccessibleEvents.ValueChange);
            if (statesChanged) _owner.NotifyAccessibility(AccessibleEvents.StateChange);
            if (focused) _owner.NotifyAccessibility(AccessibleEvents.Focus);
        }
        private static void Append(IDrawingElement parent, List<(IDrawingSemanticElement, IDrawingElement)> result)
        {
            foreach (var child in DrawingSemanticTree.GetChildren(parent))
            { result.Add((child, parent)); Append(child, result); }
        }
        public SurfaceAccessibleObject(SurfaceControl owner) : base(owner) => _owner = owner;
        public override int GetChildCount()
            => _owner.SemanticRoot is { } root ? DrawingSemanticTree.GetChildren(root).Count : 0;
        public override AccessibleObject? GetChild(int index)
        {
            if (_owner.SemanticRoot is not { } root || index < 0) return null;
            var children = DrawingSemanticTree.GetChildren(root);
            return index < children.Count ? For(children[index]) : null;
        }
        private ElementAccessibleObject For(IDrawingSemanticElement element)
            => _cache.GetValue(element, key => new ElementAccessibleObject(_owner, this, key));
        public override AccessibleObject? GetFocused()
        {
            if (_owner.SemanticRoot is not { } root) return null;
            return FindFocused(root);
        }
        private AccessibleObject? FindFocused(IDrawingElement parent)
        {
            foreach (var child in DrawingSemanticTree.GetChildren(parent))
            {
                if (child.IsFocused) return For(child);
                if (FindFocused(child) is { } focused) return focused;
            }
            return null;
        }
        public ElementAccessibleObject GetOrCreate(IDrawingSemanticElement element) => For(element);
        public void Reset() => _cache = new();
    }
    private sealed class ElementAccessibleObject : AccessibleObject
    {
        private readonly SurfaceControl _owner;
        private readonly SurfaceAccessibleObject _rootObject;
        private readonly IDrawingSemanticElement _element;
        public ElementAccessibleObject(SurfaceControl owner, SurfaceAccessibleObject rootObject, IDrawingSemanticElement element)
        { _owner = owner; _rootObject = rootObject; _element = element; }
        private bool IsLive => _owner.SemanticRoot is { } root && DrawingSemanticTree.Contains(root, _element);
        public override string? Name { get => IsLive ? _element.SemanticName : null; set { } }
        public override string? Value
        {
            get => !IsLive ? null : _element is IDrawingSemanticRangeElement range ? range.SemanticRangeState is { HasValue: true, IsIndeterminate: false } state
                ? state.Value.ToString(System.Globalization.CultureInfo.CurrentCulture) : null : _element is IDrawingSemanticValueElement value ? value.SemanticValueState.Value : _element is IDrawingSemanticTextElement text ? text.SemanticTextState.Text : null;
            set
            {
                if (!IsLive || value is null || !_element.IsSemanticEnabled || !_element.IsInputEnabled) return;
                if (_element is IDrawingSemanticRangeElement range && double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.CurrentCulture, out var number)) range.SetSemanticRangeValue(number);
                else if (_element is IDrawingSemanticValueElement scalar) { if (!scalar.SemanticValueState.IsReadOnly) scalar.SetSemanticValue(value); }
                else if (_element is IDrawingSemanticTextElement text) text.SetSemanticText(value);
            }
        }
        public override AccessibleRole Role => _element.SemanticRole switch
        { DrawingSemanticRole.Button or DrawingSemanticRole.Expander => AccessibleRole.PushButton,
          DrawingSemanticRole.Slider => AccessibleRole.Slider, DrawingSemanticRole.ScrollBar => AccessibleRole.ScrollBar,
          DrawingSemanticRole.ProgressBar => AccessibleRole.ProgressBar, DrawingSemanticRole.SpinButton => AccessibleRole.SpinButton,
          DrawingSemanticRole.List => AccessibleRole.List, DrawingSemanticRole.ListItem => AccessibleRole.ListItem,
          DrawingSemanticRole.ComboBox => AccessibleRole.ComboBox,
          DrawingSemanticRole.Tree => AccessibleRole.Outline, DrawingSemanticRole.TreeItem => AccessibleRole.OutlineItem,
          DrawingSemanticRole.Tab => AccessibleRole.PageTabList, DrawingSemanticRole.TabItem => AccessibleRole.PageTab,
          DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox => AccessibleRole.CheckButton,
          DrawingSemanticRole.RadioButton => AccessibleRole.RadioButton,
          DrawingSemanticRole.Image => AccessibleRole.Graphic,
          DrawingSemanticRole.TextBox => AccessibleRole.Text,
          DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid => AccessibleRole.Table,
          DrawingSemanticRole.Row => AccessibleRole.Row,
          DrawingSemanticRole.Cell => AccessibleRole.Cell,
          DrawingSemanticRole.ColumnHeader => AccessibleRole.ColumnHeader, _ => AccessibleRole.Client };
        public override AccessibleStates State
        {
            get
            {
                if (!IsLive) return AccessibleStates.Invisible | AccessibleStates.Unavailable;
                var state = _element.Focusable ? AccessibleStates.Focusable : AccessibleStates.None;
                if (!_element.IsSemanticEnabled) state |= AccessibleStates.Unavailable;
                if (_element.IsFocused) state |= AccessibleStates.Focused;
                if (_element is IDrawingSemanticTablePartElement { SemanticRowIndex: >= 0 } part)
                    state |= AccessibleStates.Selectable | (part.SemanticIsSelected ? AccessibleStates.Selected : AccessibleStates.None);
                if (_element is IDrawingSemanticSelectionItemElement selectionItem)
                    state |= AccessibleStates.Selectable | (selectionItem.SemanticIsSelected ? AccessibleStates.Selected : AccessibleStates.None);
                if (_element is IDrawingSemanticExpandCollapseElement disclosure)
                    state |= disclosure.SemanticExpansionState == DrawingSemanticExpansionState.Expanded ? AccessibleStates.Expanded :
                        disclosure.SemanticExpansionState == DrawingSemanticExpansionState.Collapsed ? AccessibleStates.Collapsed : AccessibleStates.None;
                if (_element is IDrawingSemanticRangeElement { SemanticRangeState.IsReadOnly: true }) state |= AccessibleStates.ReadOnly;
                if (_element is IDrawingSemanticValueElement { SemanticValueState.IsReadOnly: true }) state |= AccessibleStates.ReadOnly;
                if (_element is IDrawingSemanticToggleElement toggle && _element is not IDrawingSemanticExpandCollapseElement)
                    state |= toggle.SemanticIsChecked == true ? AccessibleStates.Checked :
                        toggle.SemanticIsChecked is null ? AccessibleStates.Mixed : AccessibleStates.None;
                if (_element is IDrawingSemanticTextElement { SemanticTextState.IsReadOnly: true })
                    state |= AccessibleStates.ReadOnly;
                return state;
            }
        }
        public override Rectangle Bounds
        {
            get
            {
                if (_owner.SemanticRoot is not { } root || DrawingSemanticTree.GetBounds(root, _element) is not { } rect)
                    return Rectangle.Empty;
                var scale = _owner.DeviceDpi / 96d;
                var local = Rectangle.FromLTRB((int)Math.Floor(rect.Left * scale), (int)Math.Floor(rect.Top * scale),
                    (int)Math.Ceiling(rect.Right * scale), (int)Math.Ceiling(rect.Bottom * scale));
                return _owner.RectangleToScreen(local);
            }
        }
        public override string? DefaultAction => IsLive && _element.IsSemanticEnabled &&
            _element.SemanticRole is DrawingSemanticRole.Button or DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox or DrawingSemanticRole.RadioButton or DrawingSemanticRole.ComboBox or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Expander or DrawingSemanticRole.ListItem or DrawingSemanticRole.TreeItem or DrawingSemanticRole.TabItem ? "Press" : null;
        public override void DoDefaultAction()
        { if (IsLive) _element.InvokeSemantic(); }
        public override AccessibleObject? Parent
        {
            get
            {
                if (!IsLive) return null;
                for (var parent = _element.VisualParent; parent != null; parent = parent.VisualParent)
                    if (parent is IDrawingSemanticElement semantic) return _rootObject.GetOrCreate(semantic);
                return _rootObject;
            }
        }
        public override int GetChildCount() => IsLive ? DrawingSemanticTree.GetChildren(_element).Count : 0;
        public override AccessibleObject? GetChild(int index)
        {
            if (!IsLive || index < 0) return null;
            var children = DrawingSemanticTree.GetChildren(_element);
            return index < children.Count ? _rootObject.GetOrCreate(children[index]) : null;
        }
    }
    public void SetDamage(Rect? logicalBounds)
    {
        CheckThread();
        _damage = logicalBounds;
        _requestedRegions = null;
    }
    public void CancelFrame()
    {
        CheckThread();
        _frameRequest.Cancel();
        _displayClock?.CancelFrame();
    }
    private void OnTick(object request)
    {
        if (!_frameRequest.IsCurrent(request)) return;
        CancelFrame();
        if (!IsAvailable || !IsVisible) return;
        _queuedFrameTiming = _displayClock.FrameTiming;
        var damage = _damage;
        var regions = _requestedRegions;
        _damage = null;
        _requestedRegions = null;
        if (AlphaWindow is { } alpha)
        {
            try { PaintAlpha(alpha); } catch (Exception error) { NativeFailed(error); }
            return;
        }
        if (regions is not null)
        {
            if (!InvalidateRegions(regions)) _control.Invalidate();
            return;
        }
        if (damage is not Rect region) { _control.Invalidate(); return; }
        var scaleX = Info.ScaleX; var scaleY = Info.ScaleY;
        var left = Math.Max(0, (int)Math.Floor(region.Left * scaleX));
        var top = Math.Max(0, (int)Math.Floor(region.Top * scaleY));
        var right = Math.Min(_control.ClientSize.Width, (int)Math.Ceiling(region.Right * scaleX));
        var bottom = Math.Min(_control.ClientSize.Height, (int)Math.Ceiling(region.Bottom * scaleY));
        if (right <= left || bottom <= top) { _control.Invalidate(); return; }
        _control.Invalidate(new Rectangle(left, top, right - left, bottom - top));
    }
    private void OnCreated(object? sender, EventArgs e)
    {
        if (_disposed || _disposing) return;
        (_gpuDrawing as IWinFormsGpuFrameFeature)?.AttachWindow(_control.Handle);
        _available = true; _generation++; OnChanged(sender, e);
    }
    private void OnGpuChanged(object? sender, EventArgs e) { _generation++; OnChanged(sender, e); }
    private void OnDestroying(object? sender, EventArgs e)
    {
        _available = false;
        if (_disposed || _disposing) return;
        CancelFrame();
        DrawingSessionCleanup.Run(() => StateChanged?.Invoke(this, EventArgs.Empty),
            () => (_gpuDrawing as IWinFormsGpuFrameFeature)?.DetachWindow());
    }
    private void OnChanged(object? sender, EventArgs e)
    {
        if (_disposed || _disposing) return;
        _queuedFrameTiming = null;
        // A native ancestor may acquire its Form after this surface was parented.
        OnParentChanged(sender, e);
        var scale = _control.DeviceDpi / 96d;
        Info = new RenderSurfaceInfo(new Size(_control.ClientSize.Width / scale, _control.ClientSize.Height / scale),
            _control.ClientSize.Width, _control.ClientSize.Height, scale, _generation);
        UpdateAlphaGeometry(sender, e);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
    private Bitmap? _alphaBitmap;
    private IWinFormsWindowAlphaHost? _alphaHost;
    private void OnParentChanged(object? sender, EventArgs e)
    {
        var gpu = _gpuDrawing as IWinFormsGpuWindowAlphaFeature;
        var next = _control.FindForm() as IWinFormsWindowAlphaHost;
        if (ReferenceEquals(next, _alphaHost)) { WatchAlphaGeometry(); return; }
        if (_alphaHost is { } previous)
        { previous.AlphaChanged -= OnAlphaChanged; previous.UnregisterSurface(_control); }
        _alphaHost = next;
        if (gpu is not null) gpu.AlphaHost = next;
        if (next is not null) { next.AlphaChanged += OnAlphaChanged; next.RegisterSurface(_control, gpu is not null); }
        WatchAlphaGeometry();
    }
    private void OnAlphaChanged(object? sender, EventArgs e)
    { if (!_disposed && !_disposing) { _generation++; OnChanged(sender, e); RequestFrame(); } }
    private IWinFormsWindowAlphaHost? AlphaWindow =>
        _gpuDrawing is null && _control.FindForm() is IWinFormsWindowAlphaHost { UsesPerPixelAlpha: true } alpha ? alpha : null;
    private void OnPaint(object? sender, PaintEventArgs e)
    {
        try { OnPaintCore(sender, e); } catch (Exception error) { NativeFailed(error); }
    }
    private void OnPaintCore(object? sender, PaintEventArgs e)
    {
        if (AlphaWindow is { } alpha) { PaintAlpha(alpha); return; }
        var native = _control.PaintRegion;
        if (_gpuDrawing is not null || native is null)
        {
            PaintFrame(e, native);
            return;
        }

        // The optimized double buffer may carry only a rectangular clip.
        // Reapply the exact HWND region to both the background and the scene.
        using var clip = new Region();
        clip.MakeEmpty();
        foreach (var rectangle in native) clip.Union(rectangle);
        var saved = e.Graphics.Save();
        try
        {
            e.Graphics.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            PaintFrame(e, native);
        }
        finally { e.Graphics.Restore(saved); }
    }
    private void PaintAlpha(IWinFormsWindowAlphaHost window)
    {
        if (!IsAvailable || !IsVisible || _graphics != null || Info.PixelWidth <= 0 || Info.PixelHeight <= 0) return;
        if (_gpuDrawing is not null)
            throw new NotSupportedException("This GPU presenter does not support per-pixel transparent windows. Software fallback is not implicit.");
        var acquired = Info;
        if (_alphaBitmap == null || _alphaBitmap.Width != acquired.PixelWidth || _alphaBitmap.Height != acquired.PixelHeight)
        {
            _alphaBitmap?.Dispose();
            _alphaBitmap = new Bitmap(acquired.PixelWidth, acquired.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        }
        var bitmap = _alphaBitmap;
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Transparent);
        using var paint = new PaintEventArgs(graphics, new Rectangle(0, 0, acquired.PixelWidth, acquired.PixelHeight));
        PaintFrame(paint);
        // Text preparation can resize or close a popup inside Frame. The bitmap
        // belongs to the acquired target, not the new geometry/owner. Preserve
        // strict PresentAlpha validation and request a fresh frame when resized.
        if (_disposed || _disposing || !IsAvailable || !IsVisible || !ReferenceEquals(AlphaWindow,window)) return;
        if (!Info.Equals(acquired) || !ReferenceEquals(_alphaBitmap,bitmap) || _control.ClientSize != bitmap.Size)
        { RequestFrame(); return; }
        window.PresentAlpha(bitmap, _control);
    }
    private RenderSurfaceFrameEventArgs? _queuedFrameTiming;
    private void PaintFrame(PaintEventArgs e, Rectangle[]? native = null)
    {
        if (!IsAvailable || !IsVisible || _graphics != null) return;
        if (_gpuDrawing is not null && _gpuDrawing is not IWinFormsGpuWindowAlphaFeature &&
            _control.FindForm() is IWinFormsWindowAlphaHost { UsesPerPixelAlpha: true })
            throw new NotSupportedException("The selected GPU backend has no transparent-window presenter. Software fallback is not implicit.");
        if (_gpuDrawing is IWinFormsGpuFrameFeature && (Info.PixelWidth <= 0 || Info.PixelHeight <= 0)) return;
        var timing = _queuedFrameTiming ?? RenderSurfaceFrameEventArgs.MonotonicNow(); _queuedFrameTiming = null;
        // A partial repaint must start from the opaque host background. Otherwise a
        // translucent scene would accumulate alpha over pixels from the previous frame.
        if (_gpuDrawing is null && AlphaWindow is null)
            using (var background = new SolidBrush(_control.BackColor))
                e.Graphics.FillRectangle(background, e.ClipRectangle);
        _graphics = e.Graphics;
        if (_gpuDrawing is IWinFormsGpuFrameFeature frames)
        {
            try
            {
                frames.BeginFrame(Info);
                Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs());
                CancelFrame(); Frame?.Invoke(this, timing);
                FlushSemanticChanges(); frames.CompleteFrame(true);
            }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error, () => frames.CompleteFrame(false)); throw;
            }
            finally { _graphics = null; }
            return;
        }
        DrawingSessionCleanup.Run(() =>
        {
            // Expose/occlusion can discard a native back buffer even in OnDemand mode.
            Exposed?.Invoke(this, GetExpose(e, native));
            // End the current timer; the controller requeues damage outside this clip.
            CancelFrame();
            Frame?.Invoke(this, timing);
        },
        () => _drawingSession?.Dispose(),
        () => { _drawingSession = null; _graphics = null; },
        FlushSemanticChanges);
    }

    private Rect VisibleSoftwareBounds()
    {
        // The HWND may be larger than its ancestors' client areas. Those pixels
        // cannot be painted until a later native expose, regardless of how often
        // we invalidate the entire control. Keep this distinct from ClipRectangle.
        var visible = _control.ClientRectangle;
        for (var parent = _control.Parent; parent is not null; parent = parent.Parent)
            visible = Rectangle.Intersect(visible,
                _control.RectangleToClient(parent.RectangleToScreen(parent.ClientRectangle)));
        return new Rect(visible.X / Info.ScaleX, visible.Y / Info.ScaleY,
            visible.Width / Info.ScaleX, visible.Height / Info.ScaleY);
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Render host must be accessed on its UI thread.");
    }
    private readonly DrawingFrameRequest _frameRequest = new();
    private bool _disposing;

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        if (_graphics != null) throw new InvalidOperationException("Cannot dispose the host during rendering.");
        _disposing = true;
        // Mark the platform wrapper dead before notifying handlers. A parent Form can also dispose
        // SurfaceControl directly, without calling the wrapper's Dispose method first.
        if (PlatformView is { IsDisposed: false } platformView) platformView.Dispose();
        _available = false;
        DrawingSessionCleanup.Run(
            () => SetSemanticRoot(null),
            () => _independentComposition?.Dispose(),
            CancelFrame,
            () => StateChanged?.Invoke(this, EventArgs.Empty),
            // Detach hosted native views before the surface control (and its children) are disposed.
            () => _nativeOverlay?.Dispose(),
            () => _disposed = true,
            () => { if (_gpuDrawing is IWinFormsGpuFrameFeature frames) frames.StateChanged -= OnGpuChanged; },
            () => { if (_gpuDrawing is IWinFormsGpuWindowAlphaFeature gpu) gpu.AlphaHost = null; },
            () => { if (_ownsGpuDrawing && _gpuDrawing is IDisposable backend) backend.Dispose(); },
            _effectCache.Clear,
            () => GdiTextLayout.ClearCachedLines(_layoutOwner),
            _imageCache.Dispose,
            _pathCache.Dispose,
            () => { _alphaBitmap?.Dispose(); _alphaBitmap = null; },
            () => _displayClock?.Dispose(),
            () => _control.HandleCreated -= OnCreated,
            () => _control.SurfaceDestroying -= OnDestroying,
            () => _control.SizeChanged -= OnChanged,
            () => _control.VisibleChanged -= OnChanged,
            () => _control.DpiChangedAfterParent -= OnChanged,
            () => _control.ParentChanged -= OnParentChanged,
            () => ClearAlphaGeometry(),
            () => { if (_alphaHost is { } alpha) { alpha.AlphaChanged -= OnAlphaChanged; _alphaHost = null; alpha.UnregisterSurface(_control); } },
            () => _control.Paint -= OnPaint,
            () => _control.Disposed -= OnControlDisposed,
            () => _control?.Dispose(),
            () => { StateChanged = null; Frame = null; Exposed = null; });
    }
}
