using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.Win2D;
using AutomationControlType = Microsoft.UI.Xaml.Automation.Peers.AutomationControlType;
using AutomationLandmarkType = Microsoft.UI.Xaml.Automation.Peers.AutomationLandmarkType;

// WinUI marshals this concrete list in its AutomationPeer.GetChildrenCore override stub.
[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(List<AutomationPeer>))]

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>
/// Engine-independent WinUI presentation host. Keeps one CompositionTarget.Rendering subscription
/// while frames follow each other and none when idle; in default mode the renderer alone creates, binds and presents its swap chain.
/// Optional 2D mode presents native XAML shapes or Win2D raster output and does not create a swap chain.
/// Construct and dispose on the WinUI thread, while the XAML application is alive.
/// </summary>
public sealed partial class WinUIRenderSurfaceHost : IRenderSurfaceHost, IRenderSurface, IWinUISwapChainPanelFeature, IDrawingSurfaceFeature, IRenderSurfaceTransientPreShowTextLayoutFeature, ITextLayoutProvider, MicroSugar.Mxui.Typography.IFontCoverageSource, IRenderSurfaceSemanticFeature, IRenderSurfaceDefaultRendererFeature, IRenderSurfaceCursorFeature, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceFailureFeature, IRenderSurfaceFrameClockFeature
{
    public string FrameClock => "WinUI CompositionTarget.Rendering";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    private Exception? _nativeError;
    public Exception? LastError => _nativeError ?? (_gpuDrawing as IRenderSurfaceFailureFeature)?.LastError;
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && LastError is null;
    public bool RequestRecovery()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
        ClearIndependentLayers(); ClearDrawing();
        if (_gpuDrawing is not null && (_gpuDrawing is not IRenderSurfaceRecoveryFeature recovery || !recovery.RequestRecovery())) return false;
        if (_drawingDeviceProvider is not null) _drawingDevice = _drawingDeviceProvider();
        else if (_ownsDrawingDevice) { _drawingDevice?.Dispose(); _drawingDevice = new CanvasDevice(); }
        _nativeError = null; _generation++; Refresh(); return true;
    }
    public void SetCursor(MicroSugar.Mxui.Input.CursorShape shape)
    {
        CheckThread();
        if (!_disposed && !_disposing) _cursor.Set(shape);
    }
    /// <summary>The platform default uses native Win2D for whole-subtree effects. Explicit
    /// application renderer decoration bypasses this default.</summary>
    public IRenderSurfaceRenderer DecorateRenderer(IRenderSurfaceRenderer renderer)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
        if (!_enableDrawing) throw new NotSupportedException("Drawing was not enabled for this WinUI host.");
        return _gpuDrawing is null ? renderer.UseWin2DRender() : renderer.UseGpu2DRender();
    }
    // These managed XAML types cross the WinRT boundary in both JIT and NativeAOT applications.
    [WinRT.GeneratedWinRTExposedType]
    private sealed partial class SemanticProxy : FrameworkElement
    {
        internal WinUIRenderSurfaceHost Owner { get; }
        internal int Id { get; }
        public SemanticProxy(WinUIRenderSurfaceHost owner, int id)
        { Owner = owner; Id = id; IsHitTestVisible = false; }
        protected override AutomationPeer OnCreateAutomationPeer() => new SemanticPeer(this);
    }
    // Proxies stay physically flat so their coordinates remain surface-relative. UIA
    // must expose the logical tree once, not list every cell again below the Canvas.
    [WinRT.GeneratedWinRTExposedType]
    private sealed partial class SemanticCanvas : Canvas
    {
        internal WinUIRenderSurfaceHost? Host { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new SemanticCanvasPeer(this);
    }
    [WinRT.GeneratedWinRTExposedType]
    private sealed partial class SemanticCanvasPeer : FrameworkElementAutomationPeer
    {
        public SemanticCanvasPeer(SemanticCanvas owner) : base(owner) { }
        protected override List<AutomationPeer> GetChildrenCore()
            => ((SemanticCanvas)Owner).Host?.SemanticChildren(0) ?? new();
    }
    private List<AutomationPeer> SemanticChildren(int parentId) => _semantics.Snapshot()
        .Where(node => node.ParentId == parentId && _semanticProxies.ContainsKey(node.Id))
        .Select(node => FrameworkElementAutomationPeer.CreatePeerForElement(_semanticProxies[node.Id])).ToList();
    [WinRT.GeneratedWinRTExposedType]
    private sealed partial class SemanticPeer : FrameworkElementAutomationPeer, IInvokeProvider, IValueProvider, IToggleProvider, ISelectionItemProvider, IGridProvider, IGridItemProvider,
        IRangeValueProvider, ISelectionProvider, IExpandCollapseProvider, IItemContainerProvider, IVirtualizedItemProvider, IScrollProvider
    {
        private SemanticProxy Proxy => (SemanticProxy)Owner;
        public SemanticPeer(SemanticProxy owner) : base(owner) { }
        protected override string GetNameCore() => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.Name : string.Empty;
        // Standard AutomationProperties from the shared semantic node.
        private DrawingSemanticAutomationInfo? Automation => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.Automation : null;
        protected override string GetHelpTextCore() => Automation?.HelpText ?? base.GetHelpTextCore();
        protected override string GetAutomationIdCore() => Automation?.AutomationId ?? base.GetAutomationIdCore();
        protected override string GetAcceleratorKeyCore() => Automation?.AcceleratorKey ?? base.GetAcceleratorKeyCore();
        protected override string GetAccessKeyCore() => Automation?.AccessKey ?? base.GetAccessKeyCore();
        protected override string GetItemStatusCore() => Automation?.ItemStatus ?? base.GetItemStatusCore();
        protected override string GetItemTypeCore() => Automation?.ItemType ?? base.GetItemTypeCore();
        protected override string GetClassNameCore() => Automation?.ClassName ?? base.GetClassNameCore();
        protected override bool IsRequiredForFormCore() => Automation?.IsRequiredForForm ?? false;
        protected override bool IsControlElementCore() => Automation?.IsControlElement ?? base.IsControlElementCore();
        protected override AutomationPeer? GetLabeledByCore() => Automation is { LabeledById: > 0 } labeled && Proxy.Owner._semanticProxies.TryGetValue(labeled.LabeledById, out var proxy)
            ? FrameworkElementAutomationPeer.CreatePeerForElement(proxy) : base.GetLabeledByCore();
        protected override AutomationHeadingLevel GetHeadingLevelCore() => Automation?.HeadingLevel is > 0 and var level ? (AutomationHeadingLevel)level : AutomationHeadingLevel.None;
        protected override AutomationLandmarkType GetLandmarkTypeCore() => Automation?.LandmarkType switch
        {
            MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Form => AutomationLandmarkType.Form, MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Main => AutomationLandmarkType.Main,
            MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Navigation => AutomationLandmarkType.Navigation, MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Search => AutomationLandmarkType.Search,
            null => AutomationLandmarkType.None, _ => AutomationLandmarkType.Custom
        };
        protected override string GetLocalizedLandmarkTypeCore() => Automation?.LandmarkType is MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Banner or
            MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Complementary or MicroSugar.Mxui.DrawControls.AutomationLandmarkType.ContentInfo or
            MicroSugar.Mxui.DrawControls.AutomationLandmarkType.Region ? Automation!.LandmarkType.ToString()! : base.GetLocalizedLandmarkTypeCore();
        protected override AutomationControlType GetAutomationControlTypeCore()
            => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.Role switch
            {
                DrawingSemanticRole.Image => AutomationControlType.Image,
                DrawingSemanticRole.Slider => AutomationControlType.Slider,
                DrawingSemanticRole.ScrollBar => AutomationControlType.ScrollBar,
                DrawingSemanticRole.ProgressBar => AutomationControlType.ProgressBar,
                DrawingSemanticRole.SpinButton => AutomationControlType.Spinner,
                DrawingSemanticRole.List => AutomationControlType.List,
                DrawingSemanticRole.ComboBox => AutomationControlType.ComboBox,
                DrawingSemanticRole.ScrollViewer => AutomationControlType.Pane,
                DrawingSemanticRole.ListItem => AutomationControlType.ListItem,
                DrawingSemanticRole.Tree => AutomationControlType.Tree,
                DrawingSemanticRole.TreeItem => AutomationControlType.TreeItem,
                DrawingSemanticRole.Tab => AutomationControlType.Tab,
                DrawingSemanticRole.TabItem => AutomationControlType.TabItem,
                DrawingSemanticRole.Expander or DrawingSemanticRole.Group => AutomationControlType.Group,
                DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox => AutomationControlType.CheckBox,
                DrawingSemanticRole.RadioButton => AutomationControlType.RadioButton,
                DrawingSemanticRole.TextBox => AutomationControlType.Edit,
                DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid => AutomationControlType.DataGrid,
                DrawingSemanticRole.Row or DrawingSemanticRole.Cell => AutomationControlType.DataItem,
                DrawingSemanticRole.ColumnHeader => AutomationControlType.HeaderItem,
                _ => AutomationControlType.Button
            } : AutomationControlType.Custom;
        protected override object? GetPatternCore(PatternInterface patternInterface)
        {
            if (Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node))
            {
                if (patternInterface == PatternInterface.ItemContainer && node.HasVirtualItems) return this;
                if (patternInterface == PatternInterface.Scroll && node.Role == DrawingSemanticRole.ScrollViewer) return this;
                if (patternInterface == PatternInterface.VirtualizedItem && node.IsVirtual) return this;
                if (patternInterface == PatternInterface.Invoke && node.Role is DrawingSemanticRole.Button or DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Cell)
                    return this;
                if (patternInterface == PatternInterface.Grid && node.Role is DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid) return this;
                if (patternInterface == PatternInterface.RangeValue && node.RangeState is { HasValue: true, IsIndeterminate: false }) return this;
                if (patternInterface == PatternInterface.Selection && node.HasSelection) return this;
                if (patternInterface == PatternInterface.Value && node.ValueState.HasValue) return this;
                if (patternInterface == PatternInterface.SelectionItem && node.SelectionOwnerId > 0) return this;
                if (patternInterface == PatternInterface.ExpandCollapse && node.ExpansionState.HasValue) return this;
                if (node.Role == DrawingSemanticRole.Cell && patternInterface is PatternInterface.GridItem or PatternInterface.Value) return this;
                if (patternInterface == PatternInterface.SelectionItem && node.TableId > 0 && node.RowIndex >= 0) return this;
                if (patternInterface == PatternInterface.Toggle && node.IsCheckable && node.Role != DrawingSemanticRole.RadioButton) return this;
                if (patternInterface == PatternInterface.SelectionItem && node.Role == DrawingSemanticRole.RadioButton) return this;
                if (patternInterface == PatternInterface.Value && node.Role == DrawingSemanticRole.TextBox)
                    return this;
                if (patternInterface == PatternInterface.Text && node.Role == DrawingSemanticRole.TextBox)
                    return this;
            }
            return base.GetPatternCore(patternInterface);
        }
        protected override int GetLevelCore() => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.HierarchyState?.Level ?? 0 : 0;
        protected override int GetPositionInSetCore() => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.HierarchyState?.PositionInSet ?? node.ItemIndex + 1 : 0;
        protected override int GetSizeOfSetCore() => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.HierarchyState?.SetSize ?? (Proxy.Owner._semantics.TryGetNode(node.SelectionOwnerId, out var container) ? container.ItemCount : 0) : 0;
        protected override bool IsEnabledCore() => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && node.IsEnabled;
        // Standard IsOffscreenBehavior and AutomationLiveSetting from the shared semantic node.
        protected override bool IsOffscreenCore() => !Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) || node.IsOffscreen;
        protected override Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting GetLiveSettingCore() => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.LiveSetting switch
            { MicroSugar.Mxui.DrawControls.AutomationLiveSetting.Polite => Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite, MicroSugar.Mxui.DrawControls.AutomationLiveSetting.Assertive => Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive, _ => Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Off } : Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Off;
        protected override bool IsPasswordCore() => Proxy.Owner._semantics.TryGetTextState(Proxy.Id, out var state) && state.IsPassword;
        protected override List<AutomationPeer> GetChildrenCore() => Proxy.Owner.SemanticChildren(Proxy.Id);
        public void Invoke() => Proxy.Owner._semantics.Invoke(Proxy.Id);
        public ToggleState ToggleState => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.IsChecked switch
        { true => ToggleState.On, false => ToggleState.Off, null => ToggleState.Indeterminate } : ToggleState.Off;
        public void Toggle() => Invoke();
        public bool IsSelected => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && (node.SelectionOwnerId > 0 || node.TableId > 0 ? node.IsSelected : node.IsChecked == true);
        public IRawElementProviderSimple? SelectionContainer => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && (node.SelectionOwnerId > 0 || node.TableId > 0) ? Provider(node.SelectionOwnerId > 0 ? node.SelectionOwnerId : node.TableId) : null;
        public void Select() => Proxy.Owner._semantics.Select(Proxy.Id);
        public void AddToSelection() { if (!(Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && node.Role == DrawingSemanticRole.RadioButton ? Proxy.Owner._semantics.Select(Proxy.Id) : Proxy.Owner._semantics.SelectItem(Proxy.Id, true, true))) throw new InvalidOperationException("Selection is unavailable."); }
        public void RemoveFromSelection() { if (!Proxy.Owner._semantics.SelectItem(Proxy.Id, false)) throw new InvalidOperationException("This item cannot be deselected."); }
        public int RowCount => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.RowCount : 0;
        public int ColumnCount => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.ColumnCount : 0;
        public int Row => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.RowIndex : -1;
        public int Column => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.ColumnIndex : -1;
        public int RowSpan => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.RowSpan : 1;
        public int ColumnSpan => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.ColumnSpan : 1;
        public IRawElementProviderSimple? ContainingGrid => SelectionContainer;
        private IRawElementProviderSimple Provider(int id)
        {
            Proxy.Owner.UpdateSemantics();
            if (!Proxy.Owner._semanticProxies.ContainsKey(id) && Proxy.Owner._semantics.TryGetNode(id, out var logical) && logical.IsVirtual)
                Proxy.Owner._semanticProxies.Add(id, new SemanticProxy(Proxy.Owner, id));
            if (!Proxy.Owner._semanticProxies.TryGetValue(id, out var proxy)) throw new InvalidOperationException("Cell is unavailable.");
            var provider = ProviderFromPeer(FrameworkElementAutomationPeer.CreatePeerForElement(proxy));
            if (Proxy.Owner._semantics.TryGetNode(id, out var item) && item.SelectionOwnerId == Proxy.Id)
                _itemProviders.GetValue(provider, _ => new(id));
            return provider;
        }
        public IRawElementProviderSimple GetItem(int row, int column)
        { var id = Proxy.Owner._semantics.GetTableCell(Proxy.Id, row, column); return id > 0 ? Provider(id) : throw new ArgumentOutOfRangeException(nameof(row)); }
        public bool IsReadOnly => Proxy.Owner._semantics.TryGetValueState(Proxy.Id, out var scalar) ? scalar.IsReadOnly : Proxy.Owner._semantics.TryGetTableCellValue(Proxy.Id, out _, out var readOnly) ? readOnly : !Proxy.Owner._semantics.TryGetTextState(Proxy.Id, out var state) || state.IsReadOnly;
        public string Value => Proxy.Owner._semantics.TryGetValueState(Proxy.Id, out var scalar) ? scalar.Value : Proxy.Owner._semantics.TryGetTableCellValue(Proxy.Id, out var value, out _) ? value : Proxy.Owner._semantics.TryGetTextState(Proxy.Id, out var state) ? state.Text : string.Empty;
        public void SetValue(string value)
        {
            if (!(Proxy.Owner._semantics.TryGetValueState(Proxy.Id, out _) ? Proxy.Owner._semantics.SetValue(Proxy.Id, value) : Proxy.Owner._semantics.TryGetTableCellValue(Proxy.Id, out _, out _) ? Proxy.Owner._semantics.SetTableCellValue(Proxy.Id, value) : Proxy.Owner._semantics.SetText(Proxy.Id, value)))
                throw new InvalidOperationException("Text editor is unavailable or read-only.");
        }
    }
    private readonly DrawingSemanticBridge _semantics;
    private readonly Grid _semanticRoot = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly SemanticCanvas _semanticCanvas = new() { IsHitTestVisible = false };
    private readonly Dictionary<int, SemanticProxy> _semanticProxies = new();
    private readonly Dictionary<int, DrawingSemanticNode> _semanticNodes = new();
    private readonly Dictionary<int, DrawingSemanticTextState> _semanticTextStates = new();
    private readonly Dictionary<int, bool?> _semanticCheckStates = new();
    public void SetSemanticRoot(IDrawingContent? content)
    { CheckThread(); _semantics.SetRoot(content); }
    private void UpdateSemantics()
    {
        if (_disposed) return;
        var live = new HashSet<int>();
        foreach (var node in _semantics.Snapshot())
        {
            live.Add(node.Id);
            if (!_semanticProxies.TryGetValue(node.Id, out var proxy))
            { _semanticProxies.Add(node.Id, proxy = new SemanticProxy(this, node.Id)); _semanticCanvas.Children.Add(proxy); }
            var known = _semanticNodes.TryGetValue(node.Id, out var previousNode);
            if (!known || !previousNode.Bounds.Equals(node.Bounds))
            {
                Canvas.SetLeft(proxy, node.Bounds.X); Canvas.SetTop(proxy, node.Bounds.Y);
                proxy.Width = node.Bounds.Width; proxy.Height = node.Bounds.Height;
            }
            _semanticNodes[node.Id] = node;
            if (known && FrameworkElementAutomationPeer.FromElement(proxy) is SemanticPeer statePeer)
            {
                if (previousNode.ValueState is { } oldValue && node.ValueState is { } scalar) {
                    if (oldValue.Value != scalar.Value) statePeer.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, oldValue.Value, scalar.Value);
                    if (oldValue.IsReadOnly != scalar.IsReadOnly) statePeer.RaisePropertyChangedEvent(ValuePatternIdentifiers.IsReadOnlyProperty, oldValue.IsReadOnly, scalar.IsReadOnly);
                }
                if (previousNode.RangeState is { } oldRange && node.RangeState is { } range && oldRange != range) {
                    statePeer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, oldRange.Value, range.Value);
                    if (oldRange.Minimum != range.Minimum) statePeer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.MinimumProperty, oldRange.Minimum, range.Minimum);
                    if (oldRange.Maximum != range.Maximum) statePeer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.MaximumProperty, oldRange.Maximum, range.Maximum);
                    if (oldRange.IsReadOnly != range.IsReadOnly) statePeer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.IsReadOnlyProperty, oldRange.IsReadOnly, range.IsReadOnly);
                }
                if (previousNode.ExpansionState != node.ExpansionState && node.ExpansionState.HasValue)
                    statePeer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
                        NativeExpansion(previousNode.ExpansionState), NativeExpansion(node.ExpansionState));
                if (previousNode.Name != node.Name)
                    statePeer.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, previousNode.Name, node.Name);
                if (previousNode.IsEnabled != node.IsEnabled)
                    statePeer.RaisePropertyChangedEvent(AutomationElementIdentifiers.IsEnabledProperty, previousNode.IsEnabled, node.IsEnabled);
                if (previousNode.IsFocused != node.IsFocused)
                    statePeer.RaisePropertyChangedEvent(AutomationElementIdentifiers.HasKeyboardFocusProperty, previousNode.IsFocused, node.IsFocused);
                if ((node.TableId > 0 && node.RowIndex >= 0 || node.SelectionOwnerId > 0) && previousNode.IsSelected != node.IsSelected)
                {
                    statePeer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty,
                        previousNode.IsSelected, node.IsSelected);
                    var multiple = node.SelectionOwnerId > 0 && _semantics.TryGetNode(node.SelectionOwnerId, out var owner) && owner.CanSelectMultiple && _semantics.GetSelectedIndexes(owner.Id).Count > 1;
                    statePeer.RaiseAutomationEvent(node.IsSelected
                        ? (multiple ? AutomationEvents.SelectionItemPatternOnElementAddedToSelection : AutomationEvents.SelectionItemPatternOnElementSelected)
                        : AutomationEvents.SelectionItemPatternOnElementRemovedFromSelection);
                }
            }
            // Newly mounted editors also need a focus event; they have no old node/peer.
            if (node.IsFocused && (!known || !previousNode.IsFocused))
                FrameworkElementAutomationPeer.CreatePeerForElement(proxy)?.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
            if (node.IsCheckable)
            {
                if (_semanticCheckStates.TryGetValue(node.Id, out var oldChecked) && oldChecked != node.IsChecked &&
                    FrameworkElementAutomationPeer.FromElement(proxy) is SemanticPeer checkPeer)
                {
                    if (node.Role == DrawingSemanticRole.RadioButton)
                    {
                        checkPeer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty,
                            oldChecked == true, node.IsChecked == true);
                        if (node.IsChecked == true) checkPeer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
                    }
                    else checkPeer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty,
                        CheckState(oldChecked), CheckState(node.IsChecked));
                }
                _semanticCheckStates[node.Id] = node.IsChecked;
            }
            if (node.Role == DrawingSemanticRole.TextBox && _semantics.TryGetTextState(node.Id, out var text))
            {
                if (_semanticTextStates.TryGetValue(node.Id, out var previous) &&
                    FrameworkElementAutomationPeer.FromElement(proxy) is SemanticPeer peer)
                {
                    if (previous.Text != text.Text)
                    {
                        peer.RaisePropertyChangedEvent(Microsoft.UI.Xaml.Automation.ValuePatternIdentifiers.ValueProperty,
                            previous.Text, text.Text);
                        peer.RaiseAutomationEvent(AutomationEvents.TextPatternOnTextChanged);
                    }
                    if (previous.Selection != text.Selection || previous.Caret != text.Caret)
                        peer.RaiseAutomationEvent(AutomationEvents.TextPatternOnTextSelectionChanged);
                    if (previous.IsReadOnly != text.IsReadOnly)
                        peer.RaisePropertyChangedEvent(Microsoft.UI.Xaml.Automation.ValuePatternIdentifiers.IsReadOnlyProperty,
                            previous.IsReadOnly, text.IsReadOnly);
                }
                _semanticTextStates[node.Id] = text;
            }
        }
        foreach (var id in _semanticProxies.Keys.Where(id => !live.Contains(id)).ToArray())
        { _semanticCanvas.Children.Remove(_semanticProxies[id]); _semanticProxies.Remove(id);
            _semanticTextStates.Remove(id); _semanticCheckStates.Remove(id); _semanticNodes.Remove(id); }
    }
    private static ToggleState CheckState(bool? value) => value switch
    { true => ToggleState.On, false => ToggleState.Off, null => ToggleState.Indeterminate };
    private readonly SwapChainPanel _panel = new();
    // WinUI only commits CompositionDrawingSurface updates on every other Rendering callback
    // unless a XAML element changes in the same frame. Keep one invisible, non-interactive marker
    // on the panel and flip its Opacity once per presented composition frame; remove once WinUI fixes it.
    private Microsoft.UI.Xaml.Shapes.Rectangle? _commitMarker;
    private WinUICompositionCommit? _compositionCommit;
    private readonly Border _inputRoot;
    private readonly WinUICursor _cursor;
    private readonly bool _enableDrawing;
    private readonly IRenderSurfaceGpuDrawingFeature? _gpuDrawing;
    private readonly bool _ownsGpuDrawing;
    private readonly object _layoutOwner = new();
    private CanvasDevice? _drawingDevice;
    private readonly Func<CanvasDevice>? _drawingDeviceProvider;
    private readonly bool _ownsDrawingDevice;
    private Canvas? _drawingCanvas;
    private WinUIDrawingSession? _drawingSession;
    private WinUISurfaceInput? _input;
    private WinUINativeOverlay? _nativeOverlay;
    private bool _drawing;
    private readonly List<(UIElement Element, long Token)> _visibilitySubscriptions = new();
    private XamlRoot? _root;
    private bool _available, _visible, _disposed;
    private long _generation;

    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => !_disposed && _available && LastError is null && _gpuDrawing is not IWinUIGpuFrameFeature { IsAvailable: false };
    public bool IsVisible => !_disposed && _visible;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;

    SwapChainPanel IWinUISwapChainPanelFeature.Panel
    {
        get
        {
            CheckThread();
            if (_disposed) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
            return _panel;
        }
    }

    public WinUIRenderSurfaceHost() : this(false) { }

    /// <summary>Opt in to 2D drawing. Default hosts remain swap-chain integration points.</summary>
    public WinUIRenderSurfaceHost(bool enableDrawing) : this(enableDrawing, null) { }

    /// <summary>Explicit optional GPU backend. The normal host has no dependency on a
    /// shared device or 3D engine; pointer, IME and semantics stay on this same host.</summary>
    public WinUIRenderSurfaceHost(bool enableDrawing, IRenderSurfaceGpuDrawingFeature? gpuDrawing,
        bool ownsGpuDrawing = true, CanvasDevice? drawingDevice = null, Func<CanvasDevice>? drawingDeviceProvider = null)
    {
        if (!enableDrawing && gpuDrawing is not null)
            throw new ArgumentException("GPU 2D requires drawing mode.", nameof(enableDrawing));
        if (!enableDrawing && drawingDevice is not null)
            throw new ArgumentException("A native drawing device requires drawing mode.", nameof(drawingDevice));
        _gpuDrawing = gpuDrawing; _ownsGpuDrawing = ownsGpuDrawing;
        _drawingDeviceProvider = drawingDeviceProvider;
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, text =>
        {
            if (!_disposed && FrameworkElementAutomationPeer.CreatePeerForElement(_semanticCanvas) is { } peer)
                peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.CurrentThenMostRecent, text, "Mxui.Status");
        });
        _semanticCanvas.Host = this;
        try
        {
            CheckThread();
            _enableDrawing = enableDrawing;
            _ownsDrawingDevice = enableDrawing && drawingDevice is null && gpuDrawing is not IWinUIGpuFrameFeature;
            if (enableDrawing && gpuDrawing is not IWinUIGpuFrameFeature) _drawingDevice = drawingDevice ?? new CanvasDevice();
            // An explicit GPU drawing device can measure text before the XAML panel loads.
            EnablePreShowTextLayout = drawingDevice is not null && gpuDrawing is IRenderSurfaceTextLayoutFeature;
            // SwapChainPanel never sees pointer events: its content is composition-drawn, so XAML
            // hit testing treats it as transparent (and setting its Background fail-fasts). Pointer
            // input and keyboard focus therefore live on this filled Border wrapper — the single
            // hit-test target owns both (Border draws its background without a template and, unlike
            // the panel, keeps focus across pointer release).
            _semanticRoot.Children.Add(_panel);
            _semanticRoot.Children.Add(_semanticCanvas);
            if (_enableDrawing && gpuDrawing is not IWinUIGpuFrameFeature)
            {
                var marker = new Microsoft.UI.Xaml.Shapes.Rectangle
                {
                    Width = 1,
                    Height = 1,
                    Fill = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    IsHitTestVisible = false,
                    HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
                    VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Top
                };
                AutomationProperties.SetAccessibilityView(marker, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
                _panel.Children.Add(marker);
                _commitMarker = marker;
                _compositionCommit = new WinUICompositionCommit(phase => marker.Opacity = phase ? 1.0 : 0.5);
            }
            _inputRoot = new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Child = _semanticRoot };
            _cursor = new WinUICursor(_inputRoot);
            // XAML elements have no HWND of their own. Do not manufacture a window handle.
            PlatformView = new PlatformView<Border>(_inputRoot, 0, Dispose);
            _panel.Loaded += OnLoaded;
            _panel.Unloaded += OnUnloaded;
            _panel.SizeChanged += OnSizeChanged;
            _panel.CompositionScaleChanged += OnScaleChanged;
            _panel.LayoutUpdated += OnLayoutUpdated;
            if (_gpuDrawing is IWinUIGpuFrameFeature frames) frames.StateChanged += OnGpuChanged;
            WinUIWindowSurfaceLifetime.Register(_inputRoot, ResumeAfterReparent, RetireAfterWindowClose);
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
    internal bool EnablePreShowTextLayout { get; init; }
    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request) =>
        ((IRenderSurfaceTextLayoutFeature)this).CreateTextLayout(request)
            ?? throw new NotSupportedException("The active text backend is unavailable.");
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new System.ArgumentNullException(nameof(paragraph)));

    MicroSugar.Mxui.Typography.IFontCoverage MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage
        => DetachedCoverage;
    /// <summary>DirectWrite's shared factory answers coverage without a drawing session.</summary>
    internal static readonly MicroSugar.Mxui.Typography.IFontCoverage DetachedCoverage =
        new MicroSugar.Mxui.Typography.ProbeFontCoverage(MicroSugar.Mxui.Rendering.Direct3D11.DirectWriteCoverage.Probe);
    private TextLayoutScope? _textScope;
    private CanvasDevice? _textScopeDevice;
    // Shared by layouts created inside and outside a frame.
    private TextLayoutScope TextScope(RenderSurfaceInfo info)
    {
        var device = _drawingDevice;
        if (_textScope is { } current && ReferenceEquals(device, _textScopeDevice) && current.Matches(info)) return current;
        _textScopeDevice = device;
        return _textScope = new(info, () => !_disposed && ReferenceEquals(device, _drawingDevice) ? Info : null);
    }

    TextLayout IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request)
    {
        CheckThread();
        var device = _drawingDevice ?? throw new InvalidOperationException("The text device is unavailable.");
        var generation = Info.Generation;
        var scope = TextScope(Info);
        TextLayout Shape(TextLayoutRequest value) => WinUITextLayout.Create(device, value, _layoutOwner, generation).BindGeometry(scope);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    private static readonly GlassSnapshotFeature GlassBackdrop = new(new WinUIDrawingSnapshotBackend());
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(GlassSnapshotFeature)) return GlassBackdrop as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature))
            return EnablePreShowTextLayout && !_disposed && !_disposing && _drawingDevice is not null ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature))
            return _disposed ? null : _gpuDrawing is not null ? _gpuDrawing as TFeature :
                _drawingDevice is not null ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceRecoveryFeature) || typeof(TFeature) == typeof(IRenderSurfaceFailureFeature)) return !_disposed ? this as TFeature : null;
        if (_gpuDrawing is IWinUIGpuFrameFeature)
        {
            CheckThread(); if (_disposed) return null;
            if (_gpuDrawing is TFeature feature) return feature;
            if (typeof(TFeature) == typeof(IDrawingSurfaceFeature) || typeof(TFeature) == typeof(IWinUICanvasPresentationFeature) ||
                typeof(TFeature) == typeof(IWinUISwapChainPanelFeature) || typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature) ||
                typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature)))))) return null;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed || !(_enableDrawing)) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, _gpuDrawing?.BackendName ?? "WinUI host / retained replay",
                directPresentation: _gpuDrawing is not null, gpuSurfaceImport: _gpuDrawing is ICompositionSurfaceInteropFeature));
        }
        CheckThread();
        if (_disposed) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceRasterFrameFeature))
            return _enableDrawing && !_disposing && _gpuDrawing is null ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceDamageFeature))
            return ReferenceEquals(_canvasSourceInfo, Info) ? CanvasDamage as TFeature : null;
        // BeginDraw rejects explicit GPU hosts; do not advertise a CPU drawing
        // capability that a software renderer cannot actually use.
        if (typeof(TFeature) == typeof(IDrawingSurfaceFeature) && _gpuDrawing is not null) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceGpuDrawingFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceGraphicsDeviceFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceGpuFeature) ||
            typeof(TFeature) == typeof(ICompositionSurfaceInteropFeature)) return _gpuDrawing as TFeature;
        if ((typeof(TFeature) == typeof(IDrawingSurfaceFeature) || typeof(TFeature) == typeof(IWinUICanvasPresentationFeature) ||
             typeof(TFeature) == typeof(IRenderSurfaceDefaultRendererFeature) || typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature)))))) && !_enableDrawing) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputContentFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputMethodFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature))
            return (TFeature)(object)(_input ??= new WinUISurfaceInput(_inputRoot));
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
        {
            CheckThread();
            return _disposed || _disposing ? null : (TFeature)(object)(_nativeOverlay ??= new WinUINativeOverlay(_semanticRoot));
        }
        return this as TFeature;
    }

    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
        if (!_enableDrawing) throw new NotSupportedException("XAML drawing was not enabled for this host.");
        if (_gpuDrawing is not null) throw new NotSupportedException("This explicit GPU host does not provide software/XAML drawing fallback.");
        if (!_drawing || !IsAvailable) throw new InvalidOperationException("BeginDraw is only valid inside Render.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        var info = Info;
        return _drawingSession = new WinUIDrawingSession(info, _drawingDevice!, _layoutOwner, canvas =>
        {
            if (!IsAvailable || !ReferenceEquals(info, Info)) throw new InvalidOperationException("Surface changed during drawing.");
            // The published Canvas owns all XAML shapes and their frame-local brushes. Removing the
            // previous Canvas releases that visual tree as one unit; do not retain child brushes here.
            ClearCanvasPresentation();
            DrawingFramePublication.Replace(_drawingCanvas, canvas,
                next => _panel.Children.Add(next), old => { _panel.Children.Remove(old); WinUIDrawingSession.ReleaseFrame(old); });
            _drawingCanvas = canvas;
        }, () => _drawingSession = null, TextScope(info));
    }

    private void ClearDrawing()
    {
        ClearCanvasPresentation();
        if (_drawingCanvas != null)
        {
            _panel.Children.Remove(_drawingCanvas);
            WinUIDrawingSession.ReleaseFrame(_drawingCanvas);
        }
        _drawingCanvas = null;
    }

    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
        if (_drawing) throw new InvalidOperationException("WinUI layout cannot change during drawing.");
        // XAML layout coordinates are logical units, not physical pixels.
        Canvas.SetLeft(_inputRoot, rect.X);
        Canvas.SetTop(_inputRoot, rect.Y);
        _inputRoot.Width = Math.Max(0, rect.Width);
        _inputRoot.Height = Math.Max(0, rect.Height);
    }

    public void RequestFrame()
    {
        CheckThread();
        if (_disposed || !IsAvailable || !IsVisible) return;
        Frames.Request();
    }

    public void CancelFrame()
    {
        CheckThread();
        _frames?.Cancel();
        _compositionCommit?.Reset();
    }

    private WinUIFrameSubscription<object>? _frames;
    // When DCompositionWaitForCompositorClock is absent (Windows 10) or failing, WinUI falls back
    // to Sleep(16), which takes ~31 ms at default timer resolution. Probe without waiting on each
    // subscription start and raise to 1 ms only while active. See https://github.com/microsoft/microsoft-ui-xaml/issues/12073
    private MicroSugar.Mxui.Rendering.NativeWindows.WindowsTimerResolution.FallbackController? _timerPrecision;
    private MicroSugar.Mxui.Rendering.NativeWindows.WindowsTimerResolution.FallbackController TimerPrecision =>
        _timerPrecision ??= new(MicroSugar.Mxui.Rendering.NativeWindows.WindowsTimerResolution.ProbeCompositorClock,
            MicroSugar.Mxui.Rendering.NativeWindows.WindowsTimerResolution.Shared);
    private WinUIFrameSubscription<object> Frames => _frames ??= new(
        handler =>
        {
            TimerPrecision.SetActive(true);
            try { CompositionTarget.Rendering += handler; }
            catch { TimerPrecision.SetActive(false); throw; }
        },
        handler =>
        {
            try { CompositionTarget.Rendering -= handler; }
            finally { _timerPrecision?.SetActive(false); }
        },
        OnRendering);
    private void OnRendering(object args)
    {
        try { OnRenderingCore(args); }
        catch (Exception error)
        {
            _nativeError = error; CancelFrame();
            try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception observer) { Console.Error.WriteLine(observer); }
        }
    }
    private void OnRenderingCore(object args)
    {
        if (!IsAvailable || !IsVisible || _drawing) return;
        var timing = args is RenderingEventArgs rendering
            ? new RenderSurfaceFrameEventArgs(rendering.RenderingTime, "winui-rendering") : RenderSurfaceFrameEventArgs.MonotonicNow();
        _drawing = true;
        if (_gpuDrawing is IWinUIGpuFrameFeature frames)
        {
            try
            {
                if (Info.PixelWidth <= 0 || Info.PixelHeight <= 0) return;
                frames.BeginFrame(Info);
                Frame?.Invoke(this, timing); _semantics.FlushUpdates(); frames.CompleteFrame(true);
            }
            catch (Exception error) { DrawingSessionCleanup.Rollback(error, () => frames.CompleteFrame(false)); throw; }
            finally { _drawing = false; }
            return;
        }
        _compositionCommit?.BeginFrame();
        var frameCompleted = false;
        try
        {
            DrawingSessionCleanup.Run(
                () => Frame?.Invoke(this, timing),
                () => _drawingSession?.Dispose(),
                () => { _drawingSession = null; _drawing = false; },
                _semantics.FlushUpdates);
            frameCompleted = true;
        }
        finally
        {
            if (frameCompleted) _compositionCommit?.EndFrame(IsAvailable && IsVisible && !_disposed);
            else _compositionCommit?.Reset();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs args) => LoadPanel();

    private void LoadPanel()
    {
        if (_disposed || _disposing || _available) return;
        _available = true;
        (_gpuDrawing as IWinUIGpuFrameFeature)?.AttachPanel(_panel);
        _generation++;
        WatchRoot();
        WatchVisibility();
        Refresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (_disposed) return;
        _available = false;
        // The panel is still alive while Detach unbinds renderer-owned resources.
        DrawingSessionCleanup.Run(CancelFrame, Refresh,
            // Refresh may synchronously retire the host through popup/focus callbacks.
            () => { if (!_disposed && !_disposing) (_gpuDrawing as IWinUIGpuFrameFeature)?.DetachPanel(); },
            ClearDrawing, UnwatchRoot, UnwatchVisibility);

        // An Unloaded queued by the old parent can arrive after the new Loaded.
        // Recheck on the dispatcher after this notification has settled.
        if (_panel.IsLoaded && _panel.XamlRoot is not null) ResumeAfterReparent();
    }

    private void OnGpuChanged(object? sender, EventArgs args) { _generation++; Refresh(); }

    private void OnSizeChanged(object sender, SizeChangedEventArgs args) => Refresh();
    private void OnScaleChanged(SwapChainPanel sender, object args) => Refresh();
    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => Refresh();
    private void OnVisibilityChanged(DependencyObject sender, DependencyProperty property) => Refresh();
    private void OnLayoutUpdated(object? sender, object args)
    {
        if (!_available || _disposed) return;
        WatchRoot();
        WatchVisibility();
        Refresh();
    }

    private void WatchRoot()
    {
        if (ReferenceEquals(_root, _panel.XamlRoot)) return;
        UnwatchRoot();
        _root = _panel.XamlRoot;
        if (_root is not null) _root.Changed += OnRootChanged;
    }

    private void UnwatchRoot()
    {
        if (_root is not null) _root.Changed -= OnRootChanged;
        _root = null;
    }

    private void WatchVisibility()
    {
        var elements = new List<UIElement>();
        for (DependencyObject? node = _panel; node is not null; node = VisualTreeHelper.GetParent(node))
            if (node is UIElement element) elements.Add(element);
        if (elements.Count == _visibilitySubscriptions.Count &&
            elements.Select((element, i) => ReferenceEquals(element, _visibilitySubscriptions[i].Element)).All(same => same)) return;
        UnwatchVisibility();
        foreach (var element in elements)
            _visibilitySubscriptions.Add((element, element.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, OnVisibilityChanged)));
    }

    private void UnwatchVisibility()
    {
        DrawingSessionCleanup.Run(
            () => DrawingSessionCleanup.Run(_visibilitySubscriptions.Select(subscription => (Action)(() =>
                subscription.Element.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, subscription.Token))).ToArray()),
            () => _visibilitySubscriptions.Clear());
    }

    private void Refresh()
    {
        if (_disposed) return;
        var visible = _available && _root?.IsHostVisible == true &&
            _visibilitySubscriptions.All(subscription => subscription.Element.Visibility == Visibility.Visible);
        var width = _panel.ActualWidth;
        var height = _panel.ActualHeight;
        var scaleX = (double)_panel.CompositionScaleX;
        var scaleY = (double)_panel.CompositionScaleY;
        // Unloaded panels can temporarily have no composition scale.
        if (!double.IsFinite(scaleX) || scaleX <= 0) scaleX = 1;
        if (!double.IsFinite(scaleY) || scaleY <= 0) scaleY = 1;
        var pixelsX = checked((int)Math.Ceiling(width * scaleX));
        var pixelsY = checked((int)Math.Ceiling(height * scaleY));
        var changed = Info.LogicalSize.Width != width || Info.LogicalSize.Height != height ||
            Info.PixelWidth != pixelsX || Info.PixelHeight != pixelsY || Info.ScaleX != scaleX ||
            Info.ScaleY != scaleY || Info.Generation != _generation;
        if (changed) Info = new RenderSurfaceInfo(new Size(width, height), pixelsX, pixelsY, scaleX, scaleY, _generation);
        var visibilityChanged = _visible != visible;
        _visible = visible;
        RefreshIndependentLayers();
        if (!visible) CancelFrame();
        // Unload must also notify when the host was already hidden.
        if (changed || visibilityChanged || !_available) StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CheckThread()
    {
        if (!_panel.DispatcherQueue.HasThreadAccess)
            throw new InvalidOperationException("Render host must be accessed on its WinUI thread.");
    }

    private bool _disposing;

    private void ResumeAfterReparent()
    {
        // WinUI can reinsert a previously loaded subtree without delivering
        // another Loaded event. Wait until XAML has attached the existing panel.
        if (_generation == 0 || _disposed || _disposing) return;
        _panel.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!_disposed && !_disposing && _panel.IsLoaded && _panel.XamlRoot is not null) LoadPanel();
        });
    }

    private void RetireAfterWindowClose()
    {
        // The window can be closed by code running in a rendering callback.
        // The host still owns the drawing session until that callback returns.
        if (_drawing)
        {
            _panel.DispatcherQueue.TryEnqueue(RetireAfterWindowClose);
            return;
        }

        var view = _input?.BoundView as DrawingContentView;
        PlatformView.Dispose();
        if (view is { IsDisposed: false, Handler: null })
            view.ParentChanged += RestoreDrawingHandler;
    }

    private static void RestoreDrawingHandler(object? sender, EventArgs args)
    {
        if (sender is not DrawingContentView { Parent: not null } view) return;
        view.ParentChanged -= RestoreDrawingHandler;
        if (view is { IsDisposed: false, Handler: null, Content.IsDisposed: false })
        {
            // Recreate from the same registration before the new parent maps its native
            // content. The retired XAML element belongs to the old window's XamlRoot.
            MxuiApplication.SharedApplication?.ViewHandlerProvider.CreateViewHandler<DrawingContentView>()?.SetVirtualView(view);
            view.NotifyRecovery();
        }
    }

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        if (_drawing) throw new InvalidOperationException("WinUI host cannot be disposed during drawing.");
        _disposing = true;
        _available = _visible = false;
        var inputRoot = _inputRoot;
        if (inputRoot is not null) WinUIWindowSurfaceLifetime.Unregister(inputRoot);
        _semanticCanvas.Host = null;
        DrawingSessionCleanup.Run(
            () => _independentObservation?.Dispose(),
            ClearIndependentLayers,
            CancelFrame,
            () => _timerPrecision?.Dispose(),
            () => _input?.Dispose(),
            () => _cursor?.Dispose(),
            // The handler may disconnect here and clear its semantic root.
            () => StateChanged?.Invoke(this, EventArgs.Empty),
            _semantics.Dispose,
            () => _nativeOverlay?.Dispose(),
            () => _disposed = true,
            () => _compositionCommit?.Reset(),
            ClearDrawing,
            () =>
            {
                if (_commitMarker is { } marker) _panel.Children.Remove(marker);
                _commitMarker = null;
                _compositionCommit = null;
            },
            () => { if (_gpuDrawing is IWinUIGpuFrameFeature frames) frames.StateChanged -= OnGpuChanged; },
            () => (_gpuDrawing as IWinUIGpuFrameFeature)?.DetachPanel(),
            () => { if (_ownsGpuDrawing && _gpuDrawing is IDisposable backend) backend.Dispose(); },
            UnwatchRoot,
            UnwatchVisibility,
            () => _panel.Loaded -= OnLoaded,
            () => _panel.Unloaded -= OnUnloaded,
            () => _panel.SizeChanged -= OnSizeChanged,
            () => _panel.CompositionScaleChanged -= OnScaleChanged,
            () => _panel.LayoutUpdated -= OnLayoutUpdated,
            () => { if (_ownsDrawingDevice) _drawingDevice?.Dispose(); },
            () => { StateChanged = null; Frame = null; });
    }
}
