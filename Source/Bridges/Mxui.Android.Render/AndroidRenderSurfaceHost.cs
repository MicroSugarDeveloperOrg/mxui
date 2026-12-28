using global::Android.Content;
using global::Android.Content.Res;
using global::Android.Graphics;
using global::Android.OS;
using global::Android.Views;
using global::Android.Views.Accessibility;
using global::Android.Views.InputMethods;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using AView = global::Android.Views.View;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>
/// SurfaceView-based presentation host. Create with the owning Activity context on its main
/// thread. No graphics API is selected by default; drawing and HWUI GPU drawing are separate opt-ins.
/// Dispose before the Activity is destroyed.
/// SurfaceView is a separate composition surface, not an arbitrary transparent View layer.
/// </summary>
public sealed partial class AndroidRenderSurfaceHost : global::MicroSugar.Mxui.Typography.IFontCoverageSource, ITextLayoutProvider, IRenderSurfaceHost, IDeferredCompositionSurface, IRenderSurfaceDamageHost, IRenderSurfaceContinuationFeature, IAndroidSurfaceFeature, IDrawingSurfaceFeature, IRenderSurfaceRasterFrameFeature, IRenderSurfaceTransientPreShowTextLayoutFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceGpuDrawingFeature, IRenderSurfaceDefaultRendererFeature, IRenderSurfaceCursorFeature, IRenderSurfaceFrameClockFeature, IRenderSurfacePopupAlphaFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => AndroidDrawingSession.DetachedCoverage;

    public string FrameClock => "Android Choreographer";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    public void SetCursor(MicroSugar.Mxui.Input.CursorShape shape)
    {
        CheckThread();
        if (_disposed || _disposing) return;
        using var icon = PointerIcon.GetSystemIcon(_view.Context!, PanelHandler.MapCursor(shape));
        _view.PointerIcon = icon;
    }
    private sealed class SemanticProvider : AccessibilityNodeProvider
    {
        public override IList<AccessibilityNodeInfo>? FindAccessibilityNodeInfosByText(string? text, int virtualViewId)
        {
            if (_owner._disposed || string.IsNullOrEmpty(text)) return new List<AccessibilityNodeInfo>();
            var result = new List<AccessibilityNodeInfo>();
            foreach (var id in _owner._semantics.FindByText(virtualViewId == -1 ? 0 : virtualViewId, text))
                if (CreateAccessibilityNodeInfo(id) is { } node) result.Add(node);
            return result;
        }
        private readonly AndroidRenderSurfaceHost _owner;
        private int _accessibilityFocus = AView.NoId;
        public SemanticProvider(AndroidRenderSurfaceHost owner) => _owner = owner;
        public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId)
        {
            if (_owner._disposed) return null;
            var view = _owner._view;
            var nodes = _owner._semantics.Snapshot();
            if (virtualViewId == AView.NoId)
            {
                var root = CreateNode(view);
                if (root is null) return null;
                foreach (var child in nodes.Where(node => node.ParentId == 0)) root.AddChild(view, child.Id);
                return root;
            }
            if (!_owner._semantics.TryGetNode(virtualViewId, out var found)) return null;
            var info = CreateNode(view, virtualViewId);
            if (info is null) return null;
            info.PackageName = view.Context?.PackageName;
            info.ClassName = found.Role switch
            {
                DrawingSemanticRole.Slider or DrawingSemanticRole.ScrollBar => "android.widget.SeekBar",
                DrawingSemanticRole.ProgressBar => "android.widget.ProgressBar", DrawingSemanticRole.SpinButton => "android.widget.NumberPicker",
                DrawingSemanticRole.List => "android.widget.ListView", DrawingSemanticRole.Tree => "android.widget.ExpandableListView",
                DrawingSemanticRole.ComboBox => "android.widget.Spinner", DrawingSemanticRole.ScrollViewer => "android.widget.ScrollView",
                DrawingSemanticRole.Tab => "android.widget.TabWidget", DrawingSemanticRole.ListItem or DrawingSemanticRole.TreeItem or DrawingSemanticRole.TabItem => "android.view.View",
                DrawingSemanticRole.Expander => "android.widget.Button",
                DrawingSemanticRole.Image => "android.widget.ImageView",
                DrawingSemanticRole.TextBox => "android.widget.EditText",
                DrawingSemanticRole.CheckBox => "android.widget.CheckBox",
                DrawingSemanticRole.RadioButton => "android.widget.RadioButton",
                DrawingSemanticRole.ToggleButton => "android.widget.ToggleButton",
                DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid => "android.widget.GridView",
                DrawingSemanticRole.Row or DrawingSemanticRole.Group => "android.view.ViewGroup",
                DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader => "android.view.View",
                _ => "android.widget.Button"
            };
            info.ContentDescription = found.Name;
            ConfigurePatterns(info, found);
            if (found.Role is DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid)
            {
                var selection = found.CanSelectMultiple
                    ? global::Android.Views.Accessibility.SelectionMode.Multiple
                    : global::Android.Views.Accessibility.SelectionMode.Single;
                // The builder requires API 35, but these fields are already available
                // via the API 30 constructor. Obtain is retained only for API 24-29.
                using var collection = OperatingSystem.IsAndroidVersionAtLeast(30)
                    ? new AccessibilityNodeInfo.CollectionInfo(found.RowCount + 1, found.ColumnCount, found.Role==DrawingSemanticRole.TreeGrid, (int)selection)
                    : AccessibilityNodeInfo.CollectionInfo.Obtain(found.RowCount + 1, found.ColumnCount, found.Role==DrawingSemanticRole.TreeGrid, selection);
                info.SetCollectionInfo(collection);
            }
            if (found.TableId > 0 && found.ColumnIndex >= 0)
            {
                var heading = found.Role == DrawingSemanticRole.ColumnHeader;
                using var item = OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? new AccessibilityNodeInfo.CollectionItemInfo.Builder().SetRowIndex(found.RowIndex + 1)
                        .SetRowSpan(1).SetColumnIndex(found.ColumnIndex).SetColumnSpan(1)
                        .SetHeading(heading).SetSelected(found.IsSelected).Build()
                    : AccessibilityNodeInfo.CollectionItemInfo.Obtain(found.RowIndex + 1, 1, found.ColumnIndex, 1, heading, found.IsSelected);
                info.SetCollectionItemInfo(item);
            }
            if (found.Role == DrawingSemanticRole.Cell &&
                _owner._semantics.TryGetTableCellValue(found.Id, out var cellValue, out var cellReadOnly))
            {
                info.Text = cellValue;
                info.Editable = !cellReadOnly;
                if (!cellReadOnly) info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionSetText);
            }
            if (found.Role == DrawingSemanticRole.TextBox &&
                _owner._semantics.TryGetTextState(found.Id, out var text))
            {
                info.Text = text.Text;
                info.Editable = !text.IsReadOnly;
                info.MultiLine = text.AcceptsReturn || text.Text.IndexOfAny(['\r', '\n']) >= 0;
                info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionSetSelection);
                if (!text.IsReadOnly)
                    info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionSetText);
            }
            if (found.ValueState is { } scalar)
            {
                info.Text = scalar.Value; info.Editable = !scalar.IsReadOnly;
                if (!scalar.IsReadOnly) info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionSetText);
            }
            info.Clickable = (found.Role is DrawingSemanticRole.Button or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Expander || found.SelectionOwnerId > 0 || found.IsCheckable) && found.IsEnabled;
            info.Selected = found.IsSelected;
            info.Checkable = found.IsCheckable;
            if (OperatingSystem.IsAndroidVersionAtLeast(36))
                info.CheckedState = found.IsChecked switch
                {
                    true => CheckedState.True,
                    false => CheckedState.False,
                    _ => found.IsCheckable ? CheckedState.Partial : CheckedState.False
                };
            else
                info.Checked = found.IsChecked == true;
            if (found.IsCheckable && found.IsChecked is null && OperatingSystem.IsAndroidVersionAtLeast(30))
                info.StateDescription = "Mixed";
            info.Enabled = found.IsEnabled;
            info.Focusable = found.IsFocusable;
            info.Focused = found.IsFocused;
            info.VisibleToUser = view.IsShown && !found.IsVirtual && !found.IsOffscreen; // standard IsOffscreenBehavior (clipped bounds by default)
            if (found.Automation is { } automation) ApplyAutomation(info, view, automation); // standard AutomationProperties
            info.AccessibilityFocused = _accessibilityFocus == virtualViewId;
            if (info.AccessibilityFocused) info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionClearAccessibilityFocus);
            if (found.IsEnabled)
            {
                if (!info.AccessibilityFocused) info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionAccessibilityFocus);
                if (found.IsVirtual) info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionShowOnScreen);
            }
            var parentId = _owner._semantics.GetParent(virtualViewId);
            if (parentId == 0) info.SetParent(view); else info.SetParent(view, parentId);
            if ((found.TableId > 0 && found.RowIndex >= 0 || found.SelectionOwnerId > 0) && found.IsEnabled)
            {
                info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionSelect);
                if (found.IsSelected) info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionClearSelection);
            }
            // Enumerate logical child IDs only when Android requests this native node;
            // do not realize templates or build all item node bodies during rendering.
            foreach (var childId in _owner._semantics.GetChildren(virtualViewId)) info.AddChild(view, childId);
            var scale = _owner.Info.ScaleX;
            var rect = new global::Android.Graphics.Rect(
                (int)Math.Floor(found.Bounds.Left * scale), (int)Math.Floor(found.Bounds.Top * scale),
                (int)Math.Ceiling(found.Bounds.Right * scale), (int)Math.Ceiling(found.Bounds.Bottom * scale));
            var location = new int[2]; view.GetLocationOnScreen(location);
            info.SetBoundsInScreen(new global::Android.Graphics.Rect(rect.Left + location[0], rect.Top + location[1],
                rect.Right + location[0], rect.Bottom + location[1]));
            if ((found.Role is DrawingSemanticRole.Button or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Expander || found.SelectionOwnerId > 0 || found.IsCheckable) && found.IsEnabled)
                info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionClick);
            return info;
        }
        private void ConfigurePatterns(AccessibilityNodeInfo info, DrawingSemanticNode node)
        {
            if (node.Role == DrawingSemanticRole.ScrollViewer) {
                info.Scrollable = _owner._semantics.TryGetScrollState(node.Id,out var scroll) && (scroll.HorizontallyScrollable || scroll.VerticallyScrollable);
                if (node.IsEnabled && info.Scrollable) { info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollForward); info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollBackward); }
            }
            if (node.RangeState is { } range) {
                if (range.HasValue && !range.IsIndeterminate && range.Minimum >= -float.MaxValue && range.Maximum <= float.MaxValue) {
                    using var nativeRange = OperatingSystem.IsAndroidVersionAtLeast(30)
                        ? new AccessibilityNodeInfo.RangeInfo((int)RangeType.Float, (float)range.Minimum, (float)range.Maximum, (float)range.Value)
                        : AccessibilityNodeInfo.RangeInfo.Obtain(RangeType.Float, (float)range.Minimum, (float)range.Maximum, (float)range.Value);
                    info.SetRangeInfo(nativeRange);
                }
                if (node.IsEnabled && !range.IsReadOnly) {
                    info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionSetProgress);
                    info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollForward);
                    info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollBackward);
                }
            }
            if (node.HasSelection) {
                var selection = node.CanSelectMultiple ? global::Android.Views.Accessibility.SelectionMode.Multiple : global::Android.Views.Accessibility.SelectionMode.Single;
                using var collection = OperatingSystem.IsAndroidVersionAtLeast(30)
                    ? new AccessibilityNodeInfo.CollectionInfo(node.ItemCount, 1, node.Role == DrawingSemanticRole.Tree, (int)selection)
                    : AccessibilityNodeInfo.CollectionInfo.Obtain(node.ItemCount, 1, node.Role == DrawingSemanticRole.Tree, selection);
                info.SetCollectionInfo(collection);
            }
            if (node.SelectionOwnerId > 0) {
                using var item = OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? new AccessibilityNodeInfo.CollectionItemInfo.Builder().SetRowIndex(node.ItemIndex).SetRowSpan(1)
                        .SetColumnIndex(0).SetColumnSpan(1).SetSelected(node.IsSelected).Build()
                    : AccessibilityNodeInfo.CollectionItemInfo.Obtain(node.ItemIndex, 1, 0, 1, false, node.IsSelected);
                info.SetCollectionItemInfo(item);
            }
            if (node.ExpansionState is DrawingSemanticExpansionState.Expanded or DrawingSemanticExpansionState.Collapsed) {
                var expanded = node.ExpansionState == DrawingSemanticExpansionState.Expanded;
                if (OperatingSystem.IsAndroidVersionAtLeast(30)) info.StateDescription = expanded ? "Expanded" : "Collapsed";
                if (node.IsEnabled) info.AddAction(expanded ? AccessibilityNodeInfo.AccessibilityAction.ActionCollapse : AccessibilityNodeInfo.AccessibilityAction.ActionExpand);
            }
        }
        private static AccessibilityNodeInfo? CreateNode(AView view)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) return new AccessibilityNodeInfo(view);
            // API 24-29 has no public constructor; Obtain is only obsolete on API 33+.
            return AccessibilityNodeInfo.Obtain(view);
        }
        private static AccessibilityNodeInfo? CreateNode(AView view, int virtualViewId)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
                return new AccessibilityNodeInfo(view, virtualViewId);
            return AccessibilityNodeInfo.Obtain(view, virtualViewId);
        }
        public override bool PerformAction(int virtualViewId, global::Android.Views.Accessibility.Action action, Bundle? arguments)
        {
            if (_owner._disposed) return false;
            if (action == global::Android.Views.Accessibility.Action.ClearAccessibilityFocus)
            {
                if (_accessibilityFocus != virtualViewId) return false;
                _accessibilityFocus = AView.NoId;
                SendFocusEvent(virtualViewId, EventTypes.ViewAccessibilityFocusCleared);
                return true;
            }
            if (action == global::Android.Views.Accessibility.Action.AccessibilityFocus)
            {
                if (_accessibilityFocus == virtualViewId || !_owner._semantics.TryGetNode(virtualViewId, out var node) || !node.IsEnabled) return false;
                var previous = _accessibilityFocus;
                _accessibilityFocus = virtualViewId;
                if (previous != AView.NoId) SendFocusEvent(previous, EventTypes.ViewAccessibilityFocusCleared);
                // Accessibility browsing must not replace business selection or keyboard focus.
                SendFocusEvent(virtualViewId, EventTypes.ViewAccessibilityFocused);
                return true;
            }
            if ((int)action == AccessibilityNodeInfo.AccessibilityAction.ActionShowOnScreen!.Id)
                return _owner._semantics.Realize(virtualViewId);
            if (action == global::Android.Views.Accessibility.Action.Click)
                return _owner._semantics.Invoke(virtualViewId);
            if (action == global::Android.Views.Accessibility.Action.Select) return _owner._semantics.SelectItem(virtualViewId, true, true);
            if (action == global::Android.Views.Accessibility.Action.ClearSelection) return _owner._semantics.SelectItem(virtualViewId, false);
            if (action == global::Android.Views.Accessibility.Action.Expand) return _owner._semantics.SetExpanded(virtualViewId, true);
            if (action == global::Android.Views.Accessibility.Action.Collapse) return _owner._semantics.SetExpanded(virtualViewId, false);
            if ((int)action == AccessibilityNodeInfo.AccessibilityAction.ActionSetProgress!.Id)
                return arguments is not null && arguments.ContainsKey(AccessibilityNodeInfo.ActionArgumentProgressValue) &&
                    _owner._semantics.SetRangeValue(virtualViewId, arguments.GetFloat(AccessibilityNodeInfo.ActionArgumentProgressValue));
            if (action is global::Android.Views.Accessibility.Action.ScrollForward or global::Android.Views.Accessibility.Action.ScrollBackward)
                return _owner._semantics.TryGetScrollState(virtualViewId, out var scroll)
                    ? _owner._semantics.Scroll(virtualViewId, scroll.VerticallyScrollable ? DrawingSemanticScrollAmount.None : action == global::Android.Views.Accessibility.Action.ScrollForward ? DrawingSemanticScrollAmount.LargeIncrement : DrawingSemanticScrollAmount.LargeDecrement,
                        !scroll.VerticallyScrollable ? DrawingSemanticScrollAmount.None : action == global::Android.Views.Accessibility.Action.ScrollForward ? DrawingSemanticScrollAmount.LargeIncrement : DrawingSemanticScrollAmount.LargeDecrement)
                    : _owner._semantics.AdjustRangeValue(virtualViewId, action == global::Android.Views.Accessibility.Action.ScrollForward ? 1 : -1);
            if (arguments is null) return false;
            if (action == global::Android.Views.Accessibility.Action.SetText)
            {
                var value = arguments.GetCharSequence(AccessibilityNodeInfo.ActionArgumentSetTextCharsequence);
                return value is not null && (_owner._semantics.TryGetValueState(virtualViewId, out _)
                    ? _owner._semantics.SetValue(virtualViewId, value.ToString()!) : _owner._semantics.TryGetTableCellValue(virtualViewId, out _, out _)
                    ? _owner._semantics.SetTableCellValue(virtualViewId, value.ToString()!)
                    : _owner._semantics.SetText(virtualViewId, value.ToString()!));
            }
            if (action == global::Android.Views.Accessibility.Action.SetSelection)
                return _owner._semantics.SetSelection(virtualViewId,
                    arguments.GetInt(AccessibilityNodeInfo.ActionArgumentSelectionStartInt, -1),
                    arguments.GetInt(AccessibilityNodeInfo.ActionArgumentSelectionEndInt, -1));
            return false;
        }
        public override AccessibilityNodeInfo? FindFocus(NodeFocus focus)
        {
            if (_owner._disposed) return null;
            if (focus == NodeFocus.Accessibility)
            {
                if (_accessibilityFocus == AView.NoId) return null;
                var node = CreateAccessibilityNodeInfo(_accessibilityFocus);
                if (node is null) _accessibilityFocus = AView.NoId;
                return node;
            }
            var focused = _owner._semantics.Snapshot().FirstOrDefault(node => node.IsFocused);
            return focused.Id > 0 ? CreateAccessibilityNodeInfo(focused.Id) : null;
        }
        internal void PruneFocus()
        {
            if (_accessibilityFocus == AView.NoId || _owner._semantics.TryGetNode(_accessibilityFocus, out var node) && node.IsEnabled) return;
            var retired = _accessibilityFocus;
            _accessibilityFocus = AView.NoId;
            SendFocusEvent(retired, EventTypes.ViewAccessibilityFocusCleared);
        }
        private void SendFocusEvent(int id, EventTypes type)
        {
            var view = _owner._view;
            if (!view.IsAttachedToWindow) return;
            using var notification = OperatingSystem.IsAndroidVersionAtLeast(30)
                ? new AccessibilityEvent((int)type) : AccessibilityEvent.Obtain(type);
            if (notification is null) return;
            notification.PackageName = view.Context?.PackageName;
            notification.SetSource(view, id);
            view.Parent?.RequestSendAccessibilityEvent(view, notification);
        }
    }
    private readonly DrawingSemanticBridge _semantics;
    private SemanticProvider? _semanticProvider;
    public void SetSemanticRoot(IDrawingContent? content)
    { CheckThread(); _semantics.SetRoot(content); }
    private void UpdateSemantics()
    {
        if (_disposed) return;
        _semanticProvider?.PruneFocus();
        if (_view.IsAttachedToWindow) _view.SendAccessibilityEvent(EventTypes.WindowContentChanged);
    }
    private sealed class NativeView : SurfaceView, ISurfaceHolderCallback2
    {
        internal AndroidRenderSurfaceHost? Owner;
        public NativeView(Context context) : base(context) { }
        public override AccessibilityNodeProvider? AccessibilityNodeProvider
        {
            get
            {
                var owner = Owner;
                return owner is null ? base.AccessibilityNodeProvider :
                    owner._semanticProvider ??= new SemanticProvider(owner);
            }
        }
        public override bool OnCheckIsTextEditor() => Owner?._input?.HasTextCaret == true;
        public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs)
            => Owner?._input?.CreateInputConnection(outAttrs) ?? base.OnCreateInputConnection(outAttrs);
        public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
            => Owner?._input?.CommitFallbackKey(e) == true || base.OnKeyDown(keyCode, e);

        public override bool OnKeyMultiple(Keycode keyCode, int repeatCount, KeyEvent? e)
            => Owner?._input?.CommitFallbackCharacters(e) == true || base.OnKeyMultiple(keyCode, repeatCount, e);
        public void SurfaceCreated(ISurfaceHolder holder) => Owner?.OnCreated();
        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
            => Owner?.OnSurfaceChanged(format, width, height);
        public void SurfaceDestroyed(ISurfaceHolder holder) => Owner?.OnDestroyed();
        public void SurfaceRedrawNeeded(ISurfaceHolder holder) => Owner?.OnRedrawNeeded();
        protected override void OnAttachedToWindow()
        {
            Owner?.ConfigureClientTitleSurface();
            base.OnAttachedToWindow();
            Owner?.Refresh();
            Owner?.RetryInitialFocus();
        }
        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            // 启动时序里挂窗早于窗口获焦：挂窗时取焦若因窗口未获焦失败，这里补一次。
            if (hasFocus) Owner?.RetryInitialFocus();
            else Owner?._input?.ResetFallbackKeys();
        }
        protected override void OnDetachedFromWindow()
        {
            // Notify while renderer resources can still be released; the framework owns Surface destruction.
            DrawingSessionCleanup.Run(() => Owner?.OnDestroyed(),
                () => { if (Owner is { } owner) owner._clientTitleLayout = null; },
                () => base.OnDetachedFromWindow());
        }
        protected override void OnVisibilityChanged(AView changedView, ViewStates visibility)
        { base.OnVisibilityChanged(changedView, visibility); Owner?.Refresh(); }
        protected override void OnWindowVisibilityChanged(ViewStates visibility)
        { base.OnWindowVisibilityChanged(visibility); Owner?.Refresh(); }
        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        { base.OnSizeChanged(w, h, oldw, oldh); Owner?.Refresh(); }
        protected override void OnConfigurationChanged(Configuration? newConfig)
        { base.OnConfigurationChanged(newConfig); Owner?.Refresh(); }
    }

    private sealed class FrameCallback : Java.Lang.Object, Choreographer.IFrameCallback
    {
        internal long FrameTimeNanos;
        internal Action<FrameCallback>? Callback;
        public void DoFrame(long frameTimeNanos)
        {
            FrameTimeNanos = frameTimeNanos;
            var callback = Callback;
            Callback = null;
            callback?.Invoke(this);
            // Choreographer may already hold this Java peer in its current callback list.
            // Let the JNI GC bridge retire it after native code releases that reference;
            // explicitly disposing during delivery/cancellation permits a late JNI call
            // to try to recreate a callback whose managed state has been destroyed.
        }
    }

    private FrameCallback? _frameCallback;
    private readonly NativeView _view;
    // Exposed platform view: wraps the SurfaceView so native overlay slots can be layered above it.
    private readonly global::Android.Widget.FrameLayout _container = null!;
    private AndroidNativeOverlay? _nativeOverlay;
    private SurfaceLayoutLifetime? _layoutOwner;
    private SurfaceLayoutLifetime LayoutOwner => _layoutOwner ??= new(this);
    private readonly ISurfaceHolder _holder;
    private readonly Choreographer _choreographer;
    private bool _available, _visible, _pending, _disposed;
    private readonly bool _enableDrawing;
    private readonly bool _enableGpuDrawing;
    private bool _transparentOverlay;
    private bool _clientTitleSurface;
    private AndroidClientTitleLayout? _clientTitleLayout;
    private readonly Format _opaqueFormat;
    public void EnablePopupAlpha()
    {
        CheckThread(); ObjectDisposedException.ThrowIf(_disposed,this);
        if (_transparentOverlay) return;
        if (IsAvailable) throw new InvalidOperationException("Configure popup transparency before attaching its SurfaceView.");
        _transparentOverlay=true; _view.SetZOrderOnTop(true); _holder.SetFormat(Format.Translucent);
    }
    private readonly DrawingRasterEffectCache _effectCache = new();
    private readonly AndroidEffectBitmapCache _effectBitmaps = new();
    // 图片上传缓存宿主级跨帧存活（与 _effectBitmaps 同型同预算）：session 每帧新建，
    // session 级缓存等于每帧把每张 DrawingImage 重传一遍。
    private readonly AndroidEffectBitmapCache _imageBitmaps = new();
    private readonly DrawingKeyedEffectCache _keyedEffects = new(static native => ((global::Android.Graphics.Bitmap)native).Dispose());
    public DrawingRasterEffectStatistics EffectStatistics => _effectCache.Statistics;
    private bool _drawing;
    private AndroidDrawingSession? _drawingSession;
    private readonly AndroidSoftwareFrameBuffer _softwareFrames = new();
    private readonly AndroidRasterFrameBuffer _rasterFrames = new();
    private Rect? _damage, _drawingDamage;
    // Work of the running frame can still extend its damage until drawing begins.
    private bool _damageOpen;
    private AndroidSurfaceInput? _input;
    private long _generation;
    private int _pixelWidth, _pixelHeight;
    private Format _pixelFormat;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    private Exception? _frameError;
    private AndroidFrameRecovery? _recovery;
    public bool IsAvailable => !_disposed && _available && _frameError is null;

    private bool RecoverFrame()
    {
        CheckThread();
        if (_disposed || _disposing || _drawing) return false;
        if (_frameError is null) return true;
        _frameError = null;
        _damage = null;
        Refresh(force: true);
        return true;
    }
    public bool IsVisible => !_disposed && _visible;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    bool IDeferredCompositionSurface.IsCompositionPending => _independentSurface is not null && _independentGpu?.RenderError is null && _independentFailedGeneration != Info.Generation;
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;

    ISurfaceHolder IAndroidSurfaceFeature.Holder
    {
        get
        {
            CheckThread();
            if (_disposed) throw new ObjectDisposedException(nameof(AndroidRenderSurfaceHost));
            return _holder;
        }
    }

    public AndroidRenderSurfaceHost(Context context) : this(context, false, false) { }

    /// <summary>Opt in to opaque software Canvas. Never mix this producer with EGL/Vulkan on the same Surface.</summary>
    public AndroidRenderSurfaceHost(Context context, bool enableDrawing)
        : this(context, enableDrawing, false) { }

    /// <summary>Enable alpha composition only when the drawing surface must overlay native content.
    /// This choice is fixed when the SurfaceView is created; change it by recreating the host.</summary>
    public AndroidRenderSurfaceHost(Context context, bool enableDrawing, bool transparentOverlay)
        : this(context, enableDrawing, transparentOverlay, false) { }

    /// <summary>Opt in to native HWUI GPU 2D for the whole scene, without Skia or Render3D.
    /// It requires full redraws (no preserved HardwareCanvas pixels) and does not advertise
    /// same-device GLES texture import: Android owns that internal device/queue.</summary>
    public AndroidRenderSurfaceHost(Context context, bool enableDrawing, bool transparentOverlay, bool enableGpuDrawing)
        : this(context, enableDrawing, transparentOverlay, enableGpuDrawing, externalProducer: false) { }

    // External EGL producer owns the Surface. No Canvas/HWUI session is enabled.
    internal AndroidRenderSurfaceHost(Context context, bool enableDrawing, bool transparentOverlay, bool enableGpuDrawing, bool externalProducer)
        : this(context, enableDrawing, transparentOverlay, enableGpuDrawing, externalProducer, highPrecision: false) { }
    internal AndroidRenderSurfaceHost(Context context, bool enableDrawing, bool transparentOverlay, bool enableGpuDrawing, bool externalProducer, bool highPrecision)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (externalProducer && (enableDrawing || enableGpuDrawing))
            throw new ArgumentException("An external producer cannot share the Surface with Canvas/HWUI.", nameof(externalProducer));
        if (transparentOverlay && !enableDrawing && !externalProducer)
            throw new ArgumentException("Transparent overlay requires drawing.", nameof(transparentOverlay));
        if (enableGpuDrawing && !enableDrawing)
            throw new ArgumentException("GPU drawing requires drawing to be enabled.", nameof(enableGpuDrawing));
        if (enableGpuDrawing && !OperatingSystem.IsAndroidVersionAtLeast(23))
            throw new PlatformNotSupportedException("Hardware Canvas requires Android API 23.");
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, text =>
        {
#pragma warning disable CS0618, CA1422 // Explicit transient status, not a substitute for persistent node semantics.
            if (!_disposed && _view is { IsAttachedToWindow: true } view) view.AnnounceForAccessibility(text);
#pragma warning restore CS0618, CA1422
        });
        try
        {
            CheckThread();
            _enableDrawing = enableDrawing;
            _enableGpuDrawing = enableGpuDrawing;
            _transparentOverlay = transparentOverlay;
            // The default opaque SurfaceView can quantize the software canvas to RGB565.
            // Keep eight-bit channels even when returning from a translucent title surface.
            var software = enableDrawing && !enableGpuDrawing;
            _opaqueFormat = externalProducer && highPrecision ? (Format)0x16
                : externalProducer || software ? Format.Rgba8888 : Format.Opaque;
            _choreographer = Choreographer.Instance ?? throw new InvalidOperationException("No main-thread Choreographer.");
            _view = new NativeView(context);
            // Focus belongs to the rendered content, not the entire native surface.
            if (OperatingSystem.IsAndroidVersionAtLeast(26)) _view.DefaultFocusHighlightEnabled = false;
            _view.Owner = this;
            // Choose Z order and pixel format before attach. The default remains the cheaper
            // opaque SurfaceView behind native siblings; alpha overlay is explicit opt-in.
            if (_transparentOverlay) _view.SetZOrderOnTop(true);
            _holder = _view.Holder ?? throw new InvalidOperationException("SurfaceView has no holder.");
            if (_transparentOverlay) _holder.SetFormat(Format.Translucent);
            else if (_opaqueFormat != Format.Opaque) _holder.SetFormat(_opaqueFormat);
            _holder.AddCallback(_view);
            _container = new global::Android.Widget.FrameLayout(context);
            _container.AddView(_view, new global::Android.Widget.FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            PlatformView = new PlatformView<AView>(_container, 0, Dispose);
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
    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request) =>
        ((IRenderSurfaceTextLayoutFeature)this).CreateTextLayout(request)
        ?? throw new NotSupportedException("Text measurement is unavailable.");

    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    TextLayout IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request)
    {
        CheckThread();
        var generation = Info.Generation;
        TextLayout Shape(TextLayoutRequest value) => AndroidTextLayout.Create(value, LayoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (_enableDrawing && AndroidFrameRecovery.Handles<TFeature>())
            return (_recovery ??= new(() => _frameError, () => IsAvailable, RecoverFrame)) as TFeature;
        if ((_disposed || _disposing || !_enableDrawing) &&
            (typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature) ||
             typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) ||
             typeof(TFeature) == typeof(IRenderSurfaceTransientPreShowTextLayoutFeature))) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceRasterFrameFeature))
            return !_disposed && !_disposing && _enableDrawing && !_enableGpuDrawing ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceContinuationFeature))
            return !_disposed && !_disposing && _enableDrawing && !_enableGpuDrawing && _softwareFrames.HasValidFrame(Info, _pixelFormat)
                ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceGpuDrawingFeature) || typeof(TFeature) == typeof(IRenderSurfaceDefaultRendererFeature))
            return !_disposed && _enableGpuDrawing ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentSpringFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))) || typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionDiagnosticsFeature))
        {
            var independent = GetIndependentGpuComposition();
            if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionDiagnosticsFeature)) return (independent ?? _independentDiagnostics) as TFeature;
            return independent is IRenderSurfaceIndependentCompositionDiagnosticsFeature { IsReady: false } ? null : independent as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeCompositionFeature))
        {
            CheckThread();
            return !_disposed && !_disposing && _enableDrawing && !_transparentOverlay && _view.Parent is global::Android.Views.ViewGroup parent && parent.IsHardwareAccelerated ? this as TFeature : null;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed || !(_enableDrawing)) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, _enableGpuDrawing ? "Android HWUI / GPU 2D" : "Android Canvas / retained replay"));
        }
        if (_disposed) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceInitialFocusFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputContentFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputMethodFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextEditingFeature))
            return (TFeature)(object)(_input ??= new AndroidSurfaceInput(_view));
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
        {
            CheckThread();
            // A z-ordered-on-top SurfaceView covers every view of the window; native views cannot be layered above it.
            return _disposed || _disposing || _transparentOverlay ? null : (TFeature)(object)(_nativeOverlay ??= new AndroidNativeOverlay(_container));
        }
        return typeof(TFeature) == typeof(IDrawingSurfaceFeature) && !_enableDrawing ? null : this as TFeature;
    }

    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(AndroidRenderSurfaceHost));
        if (!_enableDrawing) throw new NotSupportedException("Drawing was not enabled for this host.");
        if (!_drawing || !IsAvailable) throw new InvalidOperationException("BeginDraw is only valid inside Render on an available surface.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        _damageOpen = false;
        var repaintAll = false;
        var bitmap = _enableGpuDrawing ? null : _softwareFrames.Acquire(Info, _pixelFormat, out repaintAll);
        var damage = repaintAll ? null : _drawingDamage;
        _drawingSession = new AndroidDrawingSession(bitmap is null ? _holder : null, Info, LayoutOwner,
            () =>
            {
                var aborted = _drawingSession?.IsAborted == true;
                _drawingSession = null;
                if (bitmap is not null)
                {
                    if (aborted) _softwareFrames.Invalidate();
                    else _softwareFrames.Present(_holder, Info, damage);
                }
            }, _effectCache, _effectBitmaps,
            damage: damage, transparentOverlay: _transparentOverlay || _clientTitleSurface,
            imageBitmaps: _imageBitmaps, keyedEffects: _keyedEffects, bitmapTarget: bitmap, hardwareDrawing: _enableGpuDrawing);
        var session = _enableGpuDrawing ? _drawingSession.WithGpuAbortSupport() :
            bitmap is not null ? _drawingSession.WithSoftwareAbortSupport() : _drawingSession;
        try { DrawClientTitleBackground(session.Context, Info); return session; }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, () => {
                if (session is IAbortableDrawingSession abortable) abortable.Abort(); else session.Dispose();
            });
            throw;
        }
    }

    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Rgba32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (!ReferenceEquals(info, Info) || _rasterFrames.TryCopy(info, pixels, rowBytes) is not { } bitmap) return false;
        using var drawing = BeginDraw();
        try { ((AndroidDrawingSession)drawing.Context).DrawRasterFrame(bitmap, info); }
        catch (Exception error)
        {
            if (drawing is IAbortableDrawingSession abortable) DrawingSessionCleanup.Rollback(error, abortable.Abort);
            throw;
        }
        return true;
    }

    string IRenderSurfaceGpuDrawingFeature.BackendName => "Android native HWUI";
    bool IRenderSurfaceGpuDrawingFeature.PreservesContents => false;
    void IRenderSurfaceGpuDrawingFeature.ResizeGpuDrawing(RenderSurfaceInfo info) { CheckThread(); }
    IDrawingSession IRenderSurfaceGpuDrawingFeature.BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        if (!_enableGpuDrawing) throw new NotSupportedException("GPU 2D was not enabled for this host.");
        return BeginDraw();
    }
    public IRenderSurfaceRenderer DecorateRenderer(IRenderSurfaceRenderer renderer) => renderer.UseGpu2DRender();

    public void SetDamage(Rect? logicalBounds)
    {
        CheckThread();
        _damage = logicalBounds;
        if (_damageOpen) _drawingDamage = logicalBounds;
    }

    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(AndroidRenderSurfaceHost));
        if (_drawing) throw new InvalidOperationException("Android layout cannot change during drawing.");
        MxuiPlatformCommands.ApplyFrame(_container, rect);
        RefreshIndependentGpu();
    }

    public void RequestFrame()
    {
        CheckThread();
        if (_disposed || _pending || !IsAvailable || !IsVisible) return;
        var callback = new FrameCallback { Callback = OnFrame };
        _frameCallback = callback;
        _pending = true;
        DrawingFrameScheduling.Register(() => _choreographer.PostFrameCallback(callback), CancelFrame);
    }

    public void CancelFrame()
    {
        CheckThread();
        if (!_pending) return;
        _pending = false;
        _damage = null;
        var callback = _frameCallback;
        _frameCallback = null;
        if (callback is null) return;
        callback.Callback = null;
        // Removal cannot revoke a callback already extracted for this frame. Its
        // cleared delegate makes late delivery inert without destroying its JNI peer.
        _choreographer.RemoveFrameCallback(callback);
    }

    private void OnFrame(FrameCallback callback)
    {
        if (!_pending || _disposed || !ReferenceEquals(callback, _frameCallback)) return;
        _frameCallback = null;
        _pending = false; // Choreographer callbacks are one-shot.
        if (IsAvailable && IsVisible) DrawFrame(timing: new RenderSurfaceFrameEventArgs(TimeSpan.FromTicks(callback.FrameTimeNanos / 100), "android-choreographer"));
    }

    private void DrawFrame(bool forceFull = false, RenderSurfaceFrameEventArgs? timing = null)
    {
        if (_drawing) return;
        _drawingDamage = forceFull ? null : _damage;
        _damageOpen = _drawingDamage is not null;
        _damage = null;
        _drawing = true;
        try
        {
            DrawingSessionCleanup.Run(
                () => Frame?.Invoke(this, timing ?? RenderSurfaceFrameEventArgs.MonotonicNow()),
                _semantics.FlushUpdates,
                () => _drawingSession?.Dispose(),
                () => { _drawingSession = null; _drawingDamage = null; _damageOpen = false; _drawing = false; });
        }
        catch (Exception error) when (_enableDrawing)
        {
            // A later Frame subscriber can reject after the renderer has already
            // requested the next vsync. Roll that request back before notification.
            _softwareFrames.Invalidate();
            _frameError = error;
            CancelFrame();
            try { StateChanged?.Invoke(this, EventArgs.Empty); }
            catch (Exception observer) { Console.Error.WriteLine(observer); }
        }
    }

    private void OnCreated()
    {
        if (_disposed || _available) return;
        _available = true;
        _generation++;
        // Wait for SurfaceChanged to give authoritative buffer dimensions before attaching.
        _pixelWidth = _pixelHeight = 0;
        Refresh(force: true);
    }

    private void OnSurfaceChanged(Format format, int width, int height)
    {
        if (_disposed) return;
        _pixelFormat = format;
        _pixelWidth = Math.Max(0, width);
        _pixelHeight = Math.Max(0, height);
        Refresh(force: true);
    }

    private void OnDestroyed()
    {
        if (_disposed || !_available) return;
        _available = false;
        // StateChanged synchronously causes Detach before SurfaceDestroyed returns.
        DrawingSessionCleanup.Run(CancelFrame, () => Refresh(force: true),
            () => _pixelWidth = _pixelHeight = 0, _softwareFrames.Dispose, _rasterFrames.Dispose,
            _effectBitmaps.Clear, _imageBitmaps.Clear, _keyedEffects.Clear);
    }

    private void OnRedrawNeeded()
    {
        if (_disposed || !IsAvailable || !IsVisible) return;
        // Callback2 requires content to be redrawn before returning. Invalidation makes the
        // controller pending; consume that request now instead of leaving a duplicate vsync.
        Refresh(force: true);
        var requested = _pending;
        CancelFrame();
        if (requested) DrawFrame(forceFull: true);
    }

    private double Density => Dpi.Of(_view);

    // 输入特性可能尚未创建（GetFeature 由 handler 构造时才触发）；未创建即无可聚焦视图，跳过。
    private void RetryInitialFocus() => _input?.RetryInitialFocus();

    private void Refresh(bool force = false)
    {
        if (_disposed) return;
        var density = Density;
        var width = _view.Width / density;
        var height = _view.Height / density;
        // Surface recreation (for example on rotation) does not hide the native view
        // or revoke input focus. Buffer availability has its own lifetime.
        var visible = _view.IsAttachedToWindow && _view.IsShown && _view.WindowVisibility == ViewStates.Visible;
        var changed = Info.LogicalSize.Width != width || Info.LogicalSize.Height != height ||
            Info.PixelWidth != _pixelWidth || Info.PixelHeight != _pixelHeight ||
            Info.ScaleX != density || Info.Generation != _generation;
        if (changed) Info = new RenderSurfaceInfo(new Size(width, height), _pixelWidth, _pixelHeight, density, _generation);
        var visibilityChanged = visible != _visible;
        _visible = visible;
        if (!visible || !IsAvailable) CancelFrame();
        RefreshNativeLayers();
        RefreshIndependentGpu();
        if (force || changed || visibilityChanged) StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void CheckThread()
    {
        if (Looper.MyLooper() != Looper.MainLooper)
            throw new InvalidOperationException("Render host must be accessed on the Android main thread.");
    }

    private bool _disposing;

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        if (_drawing) throw new InvalidOperationException("Android host cannot be disposed during drawing.");
        _disposing = true;
        _available = _visible = false;
        DrawingSessionCleanup.Run(
            ReleaseIndependentGpu,
            ClearNativeLayers,
            CancelFrame,
            () => _input?.Dispose(),
            () => StateChanged?.Invoke(this, EventArgs.Empty),
            () => { if (_layoutOwner is not null) _layoutOwner.IsDisposed = true; _disposed = true; },
            _semantics.Dispose,
            () => _semanticProvider?.Dispose(),
            _effectCache.Clear,
            _softwareFrames.Dispose,
            _rasterFrames.Dispose,
            _effectBitmaps.Clear,
            _imageBitmaps.Clear,
            _keyedEffects.Clear,
            () => _holder.RemoveCallback(_view),
            () => { _clientTitleLayout = null; _view.Owner = null; },
            () => _nativeOverlay?.Dispose(),
            () => { if (_view.Parent is ViewGroup parent) parent.RemoveView(_view); },
            () => _view?.Dispose(),
            () => { if (_container?.Parent is ViewGroup outer) outer.RemoveView(_container); },
            () => _container?.Dispose(),
            () => { StateChanged = null; Frame = null; });
        // The framework owns the holder/Surface and the shared Choreographer.
    }
    // Standard AutomationProperties on Android: hint (help), view id, heading, state / role descriptions, labelled-by.
    // Access and accelerator keys have no Android counterpart; landmarks become the pane title.
    private static void ApplyAutomation(AccessibilityNodeInfo info, global::Android.Views.View view, DrawingSemanticAutomationInfo automation)
    {
        if (!string.IsNullOrEmpty(automation.AutomationId)) info.ViewIdResourceName = automation.AutomationId;
        if (!string.IsNullOrEmpty(automation.HelpText) && OperatingSystem.IsAndroidVersionAtLeast(26)) info.HintText = automation.HelpText;
        if (automation.HeadingLevel > 0 && OperatingSystem.IsAndroidVersionAtLeast(28)) info.Heading = true;
        if (automation.LandmarkType is { } landmark && OperatingSystem.IsAndroidVersionAtLeast(28)) info.PaneTitle = landmark.ToString();
        if (!string.IsNullOrEmpty(automation.ItemStatus) && OperatingSystem.IsAndroidVersionAtLeast(30)) info.StateDescription = automation.ItemStatus;
        if (!string.IsNullOrEmpty(automation.ItemType)) info.Extras?.PutCharSequence("AccessibilityNodeInfo.roleDescription", automation.ItemType);
        if (automation.LabeledById > 0)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(36))
                info.AddLabeledBy(view, automation.LabeledById);
            else
                info.SetLabeledBy(view, automation.LabeledById);
        }
    }
}
