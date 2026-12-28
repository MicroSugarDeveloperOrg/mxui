using System.Collections.Concurrent;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Logical ArkUI native node kind mapped onto HarmonyOS ArkUI_NodeType (API 12+)
/// once OHOS_NDK_HOME headers are available to bind exact ArkUI_NativeNodeAPI_1 slots.
/// </summary>
public enum OhosArkUINodeType
{
    Stack,
    Scroll,
    Button,
    Text,
    TextInput,
    Image,
    Custom,
    XComponent,
}

/// <summary>
/// Optional native backend implementing actual ArkUI_NativeNodeAPI_1 calls.
/// Injecting this interface keeps all handlers and contract tests 100% executable
/// offline without fabricating unverified NDK vtable indices.
/// </summary>
public interface IOhosArkUINodeBackend
{
    nint CreateNode(OhosArkUINodeType nodeType);
    void DisposeNode(nint handle);
    void AddChild(nint parent, nint child);
    void InsertChildAt(nint parent, nint child, int index);
    void RemoveChild(nint parent, nint child);
    void ClearChildren(nint parent);
    void SetFramePx(nint handle, int leftPx, int topPx, int widthPx, int heightPx);
    void SetClipToBounds(nint handle, bool clip);
    void SetBackgroundColor(nint handle, Color? color);
    void SetForegroundColor(nint handle, Color? color);
    void SetBorder(nint handle, Thickness thickness, Color? color, CornerRadius cornerRadius);
    void SetEnabled(nint handle, bool enabled);
    void SetOpacity(nint handle, double opacity);
    void SetText(nint handle, string? text);
    void SetPlaceholder(nint handle, string? placeholder);
    void SetPassword(nint handle, bool isPassword);
    void SetReadOnly(nint handle, bool isReadOnly);
    void SetMaxLength(nint handle, int maxLength);
    void SetTextStyle(nint handle, FontDescriptor style);
    void SetTextAlignment(nint handle, TextLayoutAlignment alignment);
    void SetWrapping(nint handle, TextLayoutWrapping wrapping);
    void SetTrimming(nint handle, TextLayoutTrimming trimming);
    void SetDirection(nint handle, TextLayoutDirection direction);
    void SetMaxLines(nint handle, int? maxLines);
    void SetLineHeight(nint handle, double? lineHeight);
    void SetLanguage(nint handle, string? language);
    /// <summary>Shows a decoded picture, or nothing for zero. The caller keeps the pixel map alive while it is shown.</summary>
    void SetImage(nint handle, nint pixelMap);
    void SetImageStretch(nint handle, ImageStretch stretch);
    void SetScrollOffsetPx(nint handle, double horizontalPx, double verticalPx);
    void SetScrollBarVisibility(nint handle, ScrollBarVisibility horizontal, ScrollBarVisibility vertical);
    void SetExtentPx(nint handle, int widthPx, int heightPx);
    void SetContentNode(nint host, nint content);
    void ConfigureXComponent(nint handle, string id, int type = 0) { }
    void SetVisible(nint handle, bool visible) { }
    void SetZIndex(nint handle, int order) { }
    void SetFocusable(nint handle, bool focusable) { }
    /// <summary>Leaves every pointer to the nodes below and hides the node from accessibility.</summary>
    void SetDecorative(nint handle) { }
    bool RequestFocus(nint handle) => false;
    void BindEvents(nint handle, OhosArkUINode node) { }
    void UnbindEvents(nint handle) { }
}

/// <summary>
/// Process-level optional ArkUI node backend registration.
/// </summary>
public static class HarmonyOSArkUI
{
    /// <summary>Opens an owned stream for an application asset, or null to use HAP rawfile.</summary>
    internal static Func<string, Stream?>? OpenImageAsset { get; set; }
    /// <summary>Tests replace the system decoder.</summary>
    internal static Func<byte[], OhosPixelMap> DecodeImage { get; set; } = OhosPixelMap.Decode;
    public static IOhosArkUINodeBackend? Backend { get; set; }
}

/// <summary>
/// Managed representation of a HarmonyOS ArkUI native node.
/// Stores authoritative applied state (frame, children order, visual attributes)
/// and forwards mutations to <see cref="IOhosArkUINodeBackend"/> when attached.
/// </summary>
public sealed class OhosArkUINode : IDisposable
{
    private readonly List<OhosArkUINode> _children = [];
    private readonly IOhosArkUINodeBackend? _backend;
    private bool _disposed;
    private bool _wrappingMapped, _stretchMapped, _barsMapped;

    public OhosArkUINode(OhosArkUINodeType nodeType, IOhosArkUINodeBackend? backend = null)
    {
        NodeType = nodeType;
        Target = new EventTarget(this);
        _backend = backend ?? HarmonyOSArkUI.Backend;
        NativeHandle = _backend?.CreateNode(nodeType) ?? 0;
        if (NativeHandle != 0)
        {
            try { _backend!.BindEvents(NativeHandle, this); }
            catch { Dispose(); throw; }
            _abandoned = new Abandoned(this);
            KeepWhileLoose();
        }
    }

    public OhosArkUINodeType NodeType { get; }
    public nint NativeHandle { get; private set; }
    public bool IsDisposed => _disposed;
    public OhosArkUINode? Parent
    {
        get => _parent;
        private set { _parent = value; KeepWhileLoose(); }
    }
    private OhosArkUINode? _parent;
    public IReadOnlyList<OhosArkUINode> Children => _children;
    public bool IsRootContent { get; internal set; }
    public long WindowId
    {
        get => _windowId;
        internal set { if (_windowId == value) return; _windowId = value; NotifyPlacement(); }
    }
    private long _windowId;

    public int LeftPx { get; private set; }
    public int TopPx { get; private set; }
    public int WidthPx { get; private set; }
    public int HeightPx { get; private set; }
    public Rect LastLogicalFrame { get; private set; }

    public bool? ClipToBounds { get; private set; }
    public Color? BackgroundColor { get; private set; }
    public Color? ForegroundColor { get; private set; }
    public Thickness BorderThickness { get; private set; }
    public Color? BorderColor { get; private set; }
    public CornerRadius BorderCornerRadius { get; private set; }
    public bool IsEnabled { get; private set; } = true;
    public double Opacity { get; private set; } = 1.0;

    public string? Text { get; private set; }
    public string? Placeholder { get; private set; }
    public bool IsPassword { get; private set; }
    public bool IsReadOnly { get; private set; }
    public int MaxLength { get; private set; }
    public FontDescriptor? TextStyle { get; private set; }
    public TextLayoutAlignment TextAlignment { get; private set; }
    public TextLayoutWrapping Wrapping { get; private set; }
    public TextLayoutTrimming Trimming { get; private set; }
    public TextLayoutDirection Direction { get; private set; }
    public int? MaxLines { get; private set; }
    public double? LineHeight { get; private set; }
    public string? Language { get; private set; }

    internal OhosPixelMap? Image { get; private set; }
    public ImageStretch ImageStretch { get; private set; } = ImageStretch.Uniform;

    public double HorizontalOffsetPx { get; private set; }
    public double VerticalOffsetPx { get; private set; }
    public int ExtentWidthPx { get; private set; }
    public int ExtentHeightPx { get; private set; }
    public ScrollBarVisibility HorizontalScrollBarVisibility { get; private set; } = ScrollBarVisibility.Auto;
    public ScrollBarVisibility VerticalScrollBarVisibility { get; private set; } = ScrollBarVisibility.Auto;

    public nint EmbeddedNativeViewHandle { get; private set; }

    public bool IsFocused { get; private set; }
    public bool Focusable { get; private set; }
    internal event Action? NativeSelectionChanged;
    internal event Action? NativeSubmitted;
    internal event Action<bool>? NativeCompositionChanged;
    internal event Action<double, double>? NativeScrolled;
    public event Action? NativeClicked;
    public event Action<string?>? NativeTextChanged;
    public event Action<bool>? NativeFocusChanged;
    internal bool HasAxisEvents { get; set; }
    internal Action<nint>? SurfaceAxis { get; set; }
    internal bool HasKeyEvents { get; set; }
    internal Action<nint>? SurfaceKey { get; set; }
    internal Action<nint>? PenHoverMove { get; set; }
    internal void SetSurfaceFocusable(bool value) => (_backend as NativeOhosArkUINodeBackend)?.SetSurfaceFocusable(NativeHandle, value);
    internal void FocusSurface() => (_backend as NativeOhosArkUINodeBackend)?.FocusSurface(NativeHandle);
    public event Action? FrameChanged;

    // Nodes whose place somebody watches: a few system components that the host draws above the tree.
    private static readonly List<EventTarget> Watched = [];
    private Action? _placementChanged;

    /// <summary>The node moved on the screen, was clipped differently, or entered or left it, by itself or with any node
    /// above it. For content that is not drawn inside the node, such as a page of the system's web component.</summary>
    public event Action? PlacementChanged
    {
        add
        {
            if (_disposed || value is null) return;
            if (_placementChanged is null) Watched.Add(Target);
            _placementChanged += value;
        }
        remove
        {
            if (_placementChanged is null) return;
            _placementChanged -= value;
            if (_placementChanged is null) Watched.Remove(Target);
        }
    }

    private void NotifyPlacement()
    {
        if (Watched.Count == 0) return;
        foreach (var target in Watched.ToArray())
            for (var (above, node) = (target.Node, target.Node); above is not null; above = above.Parent)
                if (ReferenceEquals(above, this)) { node!._placementChanged?.Invoke(); break; }
    }

    /// <summary>Where the node is in its window, in vp, and the part that no node above it cuts off. False while the node
    /// or one above it is hidden, or while the node is in no window.</summary>
    public bool TryGetPlacement(out Rect bounds, out Rect visible)
    {
        bounds = visible = default;
        double left = 0, top = 0, clipLeft = 0, clipTop = 0, clipRight = WidthPx, clipBottom = HeightPx;
        var node = this;
        while (true)
        {
            if (node._disposed || !node.IsVisible) return false;
            double x = node.LeftPx, y = node.TopPx;
            var parent = node.Parent;
            if (parent is { NodeType: OhosArkUINodeType.Scroll }) { x -= parent.HorizontalOffsetPx; y -= parent.VerticalOffsetPx; }
            left += x; clipLeft += x; clipRight += x;
            top += y; clipTop += y; clipBottom += y;
            if (parent is null) break;
            if (parent.ClipToBounds == true || parent.NodeType == OhosArkUINodeType.Scroll)
            {
                clipLeft = Math.Max(clipLeft, 0); clipRight = Math.Min(clipRight, parent.WidthPx);
                clipTop = Math.Max(clipTop, 0); clipBottom = Math.Min(clipBottom, parent.HeightPx);
            }
            node = parent;
        }
        if (node.WindowId == 0) return false;
        double density = MxuiPlatformCommands.ResolveWindow(node)?.Density is > 0 and var value ? value : 1;
        bounds = new Rect(left / density, top / density, WidthPx / density, HeightPx / density);
        visible = new Rect(clipLeft / density, clipTop / density, Math.Max(0, clipRight - clipLeft) / density, Math.Max(0, clipBottom - clipTop) / density);
        return true;
    }

    internal void RaiseNativeClicked()
    {
        HarmonyOSPastePrompt.Touched(this, new Point(LastLogicalFrame.Width / 2, LastLogicalFrame.Height / 2));
        NativeClicked?.Invoke();
    }
    internal void RaiseNativeTextChanged(string? text) => NativeTextChanged?.Invoke(text);
    internal void RaiseNativeSelectionChanged() => NativeSelectionChanged?.Invoke();
    internal void RaiseNativeSubmitted() => NativeSubmitted?.Invoke();
    internal void RaiseNativeCompositionChanged(bool composing) => NativeCompositionChanged?.Invoke(composing);
    internal void RaiseNativeScrolled(double x, double y) => NativeScrolled?.Invoke(x, y);
    internal void RaiseNativeFocusChanged(bool focused)
    {
        if (_disposed || IsFocused == focused) return;
        IsFocused = focused;
        NativeFocusChanged?.Invoke(focused);
    }

    internal void SetFocusable(bool focusable)
    {
        if (_disposed) return;
        Focusable = focusable;
        if (NativeHandle != 0) _backend?.SetFocusable(NativeHandle, focusable);
    }

    internal bool RequestFocus() => !_disposed && IsEnabled && Focusable && NativeHandle != 0 &&
        _backend?.RequestFocus(NativeHandle) == true;

    internal void AcceptText(string text)
    {
        if (!_disposed) Text = text;
    }

    internal void AcceptOffset(double x, double y)
    {
        if (_disposed) return;
        HorizontalOffsetPx = x;
        VerticalOffsetPx = y;
        NotifyPlacement();
    }

    internal NativeOhosArkUINodeBackend? NativeBackend => _backend as NativeOhosArkUINodeBackend;

    public void AddChild(OhosArkUINode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (_disposed || child._disposed || ReferenceEquals(child, this)) return;
        child.Parent?.RemoveChild(child);
        _children.Add(child);
        child.Parent = this;
        if (NativeHandle != 0 && child.NativeHandle != 0)
            _backend?.AddChild(NativeHandle, child.NativeHandle);
        child.NotifyPlacement();
    }

    public void InsertChild(OhosArkUINode child, int index)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (_disposed || child._disposed || ReferenceEquals(child, this)) return;
        child.Parent?.RemoveChild(child);

        int clamped = index < 0 || index >= _children.Count ? _children.Count : index;
        _children.Insert(clamped, child);
        child.Parent = this;

        if (NativeHandle != 0 && child.NativeHandle != 0)
        {
            if (clamped == _children.Count - 1)
                _backend?.AddChild(NativeHandle, child.NativeHandle);
            else
                _backend?.InsertChildAt(NativeHandle, child.NativeHandle, clamped);
        }
        child.NotifyPlacement();
    }

    public bool RemoveChild(OhosArkUINode child)
    {
        if (child is null) return false;
        int idx = _children.IndexOf(child);
        if (idx < 0) return false;
        _children.RemoveAt(idx);
        if (ReferenceEquals(child.Parent, this))
            child.Parent = null;
        if (NativeHandle != 0 && child.NativeHandle != 0)
            _backend?.RemoveChild(NativeHandle, child.NativeHandle);
        child.NotifyPlacement();
        return true;
    }

    public void ClearChildren()
    {
        if (_children.Count == 0) return;
        foreach (var child in _children)
        {
            if (ReferenceEquals(child.Parent, this))
                child.Parent = null;
        }
        var removed = _children.ToArray();
        _children.Clear();
        if (NativeHandle != 0)
            _backend?.ClearChildren(NativeHandle);
        foreach (var child in removed) child.NotifyPlacement();
    }

    public void SetFrame(Rect logicalFrame, int leftPx, int topPx, int widthPx, int heightPx)
    {
        if (_disposed) return;
        LastLogicalFrame = logicalFrame;
        LeftPx = leftPx;
        TopPx = topPx;
        WidthPx = Math.Max(0, widthPx);
        HeightPx = Math.Max(0, heightPx);
        // ArkUI Scroll positions its child. NODE_POSITION would pin it to the viewport.
        if (NativeHandle != 0 && Parent?.NodeType == OhosArkUINodeType.Scroll && NativeBackend is { } native)
            native.SetFramePx(NativeHandle, LeftPx, TopPx, WidthPx, HeightPx, position: false);
        else if (NativeHandle != 0)
            _backend?.SetFramePx(NativeHandle, LeftPx, TopPx, WidthPx, HeightPx);
        FrameChanged?.Invoke();
        NotifyPlacement();
    }

    public void SetClipToBounds(bool clip)
    {
        if (_disposed || ClipToBounds == clip) return;
        ClipToBounds = clip;
        if (NativeHandle != 0)
            _backend?.SetClipToBounds(NativeHandle, clip);
    }

    public bool IsVisible { get; private set; } = true;
    public int ZIndex { get; private set; }

    internal void SetVisible(bool visible)
    {
        if (_disposed || IsVisible == visible) return;
        IsVisible = visible;
        if (NativeHandle != 0) _backend?.SetVisible(NativeHandle, visible);
        NotifyPlacement();
    }

    internal void SetZIndex(int order)
    {
        if (_disposed || ZIndex == order) return;
        ZIndex = order;
        if (NativeHandle != 0) _backend?.SetZIndex(NativeHandle, order);
    }

    public bool IsDecorative { get; private set; }

    internal void SetDecorative()
    {
        if (_disposed || IsDecorative) return;
        IsDecorative = true;
        if (NativeHandle != 0) _backend?.SetDecorative(NativeHandle);
    }

    public void SetBackgroundColor(Color? color)
    {
        if (_disposed || Nullable.Equals(BackgroundColor, color)) return;
        BackgroundColor = color;
        if (NativeHandle != 0)
            _backend?.SetBackgroundColor(NativeHandle, color);
    }

    public void SetForegroundColor(Color? color)
    {
        if (_disposed || Nullable.Equals(ForegroundColor, color)) return;
        ForegroundColor = color;
        if (NativeHandle != 0)
            _backend?.SetForegroundColor(NativeHandle, color);
    }

    public void SetBorder(Thickness thickness, Color? color, CornerRadius cornerRadius)
    {
        if (_disposed) return;
        if (BorderThickness == thickness && Nullable.Equals(BorderColor, color) && BorderCornerRadius == cornerRadius)
            return;
        BorderThickness = thickness;
        BorderColor = color;
        BorderCornerRadius = cornerRadius;
        if (NativeHandle != 0)
            _backend?.SetBorder(NativeHandle, thickness, color, cornerRadius);
    }

    public void SetEnabled(bool enabled)
    {
        if (_disposed || IsEnabled == enabled) return;
        IsEnabled = enabled;
        if (NativeHandle != 0)
            _backend?.SetEnabled(NativeHandle, enabled);
    }

    public void SetOpacity(double opacity)
    {
        double clamped = Math.Clamp(double.IsNaN(opacity) ? 1.0 : opacity, 0.0, 1.0);
        if (_disposed || Math.Abs(Opacity - clamped) < 1e-6) return;
        Opacity = clamped;
        if (NativeHandle != 0)
            _backend?.SetOpacity(NativeHandle, clamped);
    }

    public void SetText(string? text)
    {
        if (_disposed || string.Equals(Text, text, StringComparison.Ordinal)) return;
        Text = text;
        if (NativeHandle != 0)
            _backend?.SetText(NativeHandle, text);
    }

    public void SetPlaceholder(string? placeholder)
    {
        if (_disposed || string.Equals(Placeholder, placeholder, StringComparison.Ordinal)) return;
        Placeholder = placeholder;
        if (NativeHandle != 0)
            _backend?.SetPlaceholder(NativeHandle, placeholder);
    }

    public void SetPassword(bool isPassword)
    {
        if (_disposed || IsPassword == isPassword) return;
        IsPassword = isPassword;
        if (NativeHandle != 0)
            _backend?.SetPassword(NativeHandle, isPassword);
    }

    public void SetReadOnly(bool isReadOnly)
    {
        if (_disposed || IsReadOnly == isReadOnly) return;
        IsReadOnly = isReadOnly;
        if (NativeHandle != 0)
            _backend?.SetReadOnly(NativeHandle, isReadOnly);
    }

    public void SetMaxLength(int maxLength)
    {
        int normalized = Math.Max(0, maxLength);
        if (_disposed || MaxLength == normalized) return;
        MaxLength = normalized;
        if (NativeHandle != 0)
            _backend?.SetMaxLength(NativeHandle, normalized);
    }

    public void SetTextStyle(FontDescriptor style)
    {
        if (_disposed || Equals(TextStyle, style)) return;
        TextStyle = style;
        if (NativeHandle != 0)
            _backend?.SetTextStyle(NativeHandle, style);
    }

    public void SetTextAlignment(TextLayoutAlignment alignment)
    {
        if (_disposed || TextAlignment == alignment) return;
        TextAlignment = alignment;
        if (NativeHandle != 0)
            _backend?.SetTextAlignment(NativeHandle, alignment);
    }

    public void SetWrapping(TextLayoutWrapping wrapping)
    {
        if (_disposed || (_wrappingMapped && Wrapping == wrapping)) return;
        _wrappingMapped = true;
        Wrapping = wrapping;
        if (NativeHandle == 0) return;
        _backend?.SetWrapping(NativeHandle, wrapping);
        if (wrapping == TextLayoutWrapping.Wrap && MaxLines is > 0)
            _backend?.SetMaxLines(NativeHandle, MaxLines);
    }

    public void SetTrimming(TextLayoutTrimming trimming)
    {
        if (_disposed || Trimming == trimming) return;
        Trimming = trimming;
        if (NativeHandle != 0)
            _backend?.SetTrimming(NativeHandle, trimming);
    }

    public void SetDirection(TextLayoutDirection direction)
    {
        if (_disposed || Direction == direction) return;
        Direction = direction;
        if (NativeHandle != 0)
            _backend?.SetDirection(NativeHandle, direction);
    }

    public void SetMaxLines(int? maxLines)
    {
        if (_disposed || MaxLines == maxLines) return;
        MaxLines = maxLines;
        if (NativeHandle != 0 && Wrapping == TextLayoutWrapping.Wrap)
            _backend?.SetMaxLines(NativeHandle, maxLines);
    }

    public void SetLineHeight(double? lineHeight)
    {
        if (_disposed || Nullable.Equals(LineHeight, lineHeight)) return;
        LineHeight = lineHeight;
        if (NativeHandle != 0)
            _backend?.SetLineHeight(NativeHandle, lineHeight);
    }

    public void SetLanguage(string? language)
    {
        if (_disposed || string.Equals(Language, language, StringComparison.Ordinal)) return;
        Language = language;
        if (NativeHandle != 0)
            _backend?.SetLanguage(NativeHandle, language);
    }

    internal void SetImage(OhosPixelMap? image)
    {
        if (_disposed || ReferenceEquals(Image, image)) return;
        Image = image;
        if (NativeHandle != 0) _backend?.SetImage(NativeHandle, image?.Handle ?? 0);
    }

    public void SetImageStretch(ImageStretch stretch)
    {
        if (_disposed || (_stretchMapped && ImageStretch == stretch)) return;
        _stretchMapped = true;
        ImageStretch = stretch;
        if (NativeHandle != 0)
            _backend?.SetImageStretch(NativeHandle, stretch);
    }

    public void SetScrollOffsetPx(double horizontalPx, double verticalPx)
    {
        if (_disposed || !double.IsFinite(horizontalPx) || !double.IsFinite(verticalPx)) return;
        double x = Math.Max(0, horizontalPx), y = Math.Max(0, verticalPx);
        if (HorizontalOffsetPx == x && VerticalOffsetPx == y) return;
        AcceptOffset(x, y);
        if (NativeHandle != 0)
            _backend?.SetScrollOffsetPx(NativeHandle, HorizontalOffsetPx, VerticalOffsetPx);
    }

    public void SetScrollBarVisibility(ScrollBarVisibility horizontal, ScrollBarVisibility vertical)
    {
        if (_disposed) return;
        if (_barsMapped && HorizontalScrollBarVisibility == horizontal && VerticalScrollBarVisibility == vertical)
            return;
        _barsMapped = true;
        HorizontalScrollBarVisibility = horizontal;
        VerticalScrollBarVisibility = vertical;
        if (NativeHandle != 0)
            _backend?.SetScrollBarVisibility(NativeHandle, horizontal, vertical);
    }

    public void SetExtentPx(int widthPx, int heightPx)
    {
        int w = Math.Max(0, widthPx);
        int h = Math.Max(0, heightPx);
        if (_disposed || (ExtentWidthPx == w && ExtentHeightPx == h)) return;
        ExtentWidthPx = w;
        ExtentHeightPx = h;
        if (NativeHandle != 0)
            _backend?.SetExtentPx(NativeHandle, w, h);
    }

    public void SetEmbeddedNativeView(nint contentHandle)
    {
        if (_disposed || EmbeddedNativeViewHandle == contentHandle) return;
        EmbeddedNativeViewHandle = contentHandle;
        if (NativeHandle != 0)
            _backend?.SetContentNode(NativeHandle, contentHandle);
    }

    public void ConfigureXComponent(string id, int type = 0)
    {
        if (_disposed || NativeHandle == 0 || string.IsNullOrEmpty(id)) return;
        _backend?.ConfigureXComponent(NativeHandle, id, type);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Parent?.RemoveChild(this);
        ClearChildren();
        var handle = NativeHandle;
        NativeHandle = 0;
        EmbeddedNativeViewHandle = 0;
        NativeClicked = null;
        NativeTextChanged = null;
        NativeSelectionChanged = null;
        NativeSubmitted = null;
        NativeCompositionChanged = null;
        NativeScrolled = null;
        IsFocused = false;
        Image = null;
        Text = null;
        NativeFocusChanged = null;
        PenHoverMove = null;
        SurfaceKey = null;
        SurfaceAxis = null;
        FrameChanged = null;
        if (_placementChanged is not null) Watched.Remove(Target);
        _placementChanged = null;
        Target.Kept = null;
        if (_abandoned is { } abandoned) GC.SuppressFinalize(abandoned);
        _abandoned = null;
        if (handle != 0)
        {
            try { _backend?.UnbindEvents(handle); }
            finally { _backend?.DisposeNode(handle); }
        }
    }

    // Lifetime. The system's events and the placement list are static, and a node leads to its view and from there to
    // the whole page, so they do not hold it. A node in a tree lives with its parent. A node that the application made
    // itself may be known to the system alone and stays until it is disposed. What is left of a page that nobody
    // disposed goes with the garbage collection, as on the other platforms (GitHub #15).
    internal sealed class EventTarget(OhosArkUINode node)
    {
        private readonly WeakReference<OhosArkUINode> _node = new(node);
        internal OhosArkUINode? Kept;
        internal OhosArkUINode? Node
        {
            get => _node.TryGetTarget(out var node) ? node : null;
            set => _node.SetTarget(value!);
        }
    }

    internal EventTarget Target { get; }
    private bool _belongsToView, _usedNatively;
    private Abandoned? _abandoned;

    /// <summary>The node of a framework view, which owns it: unlike other nodes it goes with its view.</summary>
    internal static OhosArkUINode ForView(OhosArkUINodeType type)
    {
        var node = new OhosArkUINode(type) { _belongsToView = true };
        node.KeepWhileLoose();
        return node;
    }

    private void KeepWhileLoose()
        => Target.Kept = NativeHandle != 0 && Parent is null && (!_belongsToView || _usedNatively) ? this : null;

    private static readonly ConcurrentQueue<OhosArkUINode> Collected = new();
    private static int _cleaning;

    /// <summary>Runs the clean-up of collected nodes on the UI thread.</summary>
    internal static Action<Action> PostCleanUp { get; set; } = DefaultPostCleanUp;
    private static void DefaultPostCleanUp(Action action)
    {
        if (MxuiApplication.SharedApplication?.Dispatcher.InvokeAsync(action) is not { IsFaulted: false, IsCanceled: false })
            throw new InvalidOperationException("The user interface thread is gone.");
    }

    private sealed class Abandoned(OhosArkUINode node)
    {
        ~Abandoned()
        {
            Collected.Enqueue(node);
            if (Interlocked.Exchange(ref _cleaning, 1) != 0) return;
            try { PostCleanUp(CleanUp); }
            catch (Exception error) // The application has ended.
            {
                Interlocked.Exchange(ref _cleaning, 0);
                HarmonyOSErrors.Log(error);
            }
        }
    }

    private static void CleanUp()
    {
        Interlocked.Exchange(ref _cleaning, 0);
        while (Collected.TryDequeue(out var node))
        {
            try
            {
                if (node._disposed) continue;
                // Nothing of the tree is in use: whoever has a node of it also has its parents.
                var root = node;
                while (root.Parent is { } parent) root = parent;
                if (!root._belongsToView || root.Target.Kept is not null) continue;
                // The application may have put the native node of a view into a tree of its own, and forgotten the view.
                if (root.WindowId != 0 || root.NativeBackend?.HasParent(root.NativeHandle) == true)
                {
                    root._usedNatively = true;
                    root.KeepWhileLoose();
                    root.Revive();
                }
                else root.DisposeTree();
            }
            catch (Exception error) { HarmonyOSErrors.Report(error); }
        }
    }

    private void Revive()
    {
        Target.Node = this;
        if (_abandoned is not null) _abandoned = new Abandoned(this);
        foreach (var child in _children) child.Revive();
    }

    private void DisposeTree()
    {
        foreach (var child in _children.ToArray()) child.DisposeTree();
        Dispose();
    }
}
