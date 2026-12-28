using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Real HarmonyOS 5.0 (API 12+) ArkUI_NativeNodeAPI_1 vtable backend.
/// All struct offsets and enum constants were verified directly against the official
/// OHOS NDK arkui/native_node.h and arkui/native_type.h headers via OHOS clang++.
/// </summary>
public sealed unsafe partial class NativeOhosArkUINodeBackend : IOhosArkUINodeBackend
{
    // Verified offsetof(ArkUI_NativeNodeAPI_1, ...) on 64-bit OHOS (aarch64 & x86_64).
    internal const int OffVersion = 0;
    internal const int OffCreateNode = 8;
    internal const int OffDisposeNode = 16;
    internal const int OffAddChild = 24;
    internal const int OffRemoveChild = 32;
    internal const int OffInsertChildAt = 56;
    internal const int OffSetAttribute = 64;
    internal const int OffGetAttribute = 72;
    internal const int OffResetAttribute = 80;
    internal const int OffRegisterNodeEvent = 88;
    internal const int OffUnregisterNodeEvent = 96;
    internal const int OffMarkDirty = 120;
    internal const int OffAddNodeEventReceiver = 256;
    internal const int OffRemoveNodeEventReceiver = 264;
    internal const int OffSetLengthMetricUnit = 304;
    internal const int OffGetParent = 312;
    internal const int OffRemoveAllChildren = 320;

    // Verified ArkUI_NodeEventType constants (native_node.h).
    internal const int EvFocus = 4;
    internal const int EvBlur = 5;
    internal const int EvClick = 6;
    internal const int EvTextInputChange = 7000;
    internal const int EvSubmit = 7001;
    internal const int EvSelection = 7004;
    internal const int EvWillInsert = 7009;
    internal const int EvWillDelete = 7011;
    internal const int EvPreview = 7013;
    internal const int EvDidScroll = 1002003;
    internal const int NaScrollDirection = 1002003;
    internal const int NaPadding = 4;
    internal const int NaPlaceholderFont = 7008;
    internal const int NaDirection = 47;
    internal const int NaFontStyle = 1003;
    internal const int NaFontWeight = 1004;
    internal const int NaLetterSpacing = 1008;
    internal const int NaFontFamily = 1012;
    internal const int NaFontFeature = 1024;
    internal const int NaEnterKey = 7006;
    internal const int NaKeyboardOnFocus = 7009;
    internal const int NaShowKeyboardOnFocus = 7030;
    internal const int NaEditing = 7013;
    internal const int NaSelection = 7015;

    // Verified ArkUI_NodeType constants (native_node.h).
    internal const int NtCustom = 0;
    internal const int NtText = 1;
    internal const int NtImage = 4;
    internal const int NtTextInput = 7;
    internal const int NtButton = 9;
    internal const int NtStack = 1000;
    internal const int NtScroll = 1002;
    internal const int NtXComponent = 12;

    // Verified ArkUI_LengthMetricUnit constant (native_type.h).
    internal const int UnitVp = 1;

    // Verified ArkUI_NodeAttributeType constants (native_node.h).
    internal const int NaWidth = 0;
    internal const int NaHeight = 1;
    internal const int NaBackgroundColor = 2;
    internal const int NaEnabled = 6;
    internal const int NaOpacity = 16;
    internal const int NaBorderWidth = 17;
    internal const int NaBorderRadius = 18;
    internal const int NaBorderColor = 19;
    internal const int NaZIndex = 21;
    internal const int NaVisibility = 22;
    internal const int NaClip = 23;
    internal const int NaHitTestBehavior = 26;
    internal const int NaPosition = 27;
    internal const int NaFocusable = 39;
    internal const int NaAccessibilityMode = 64;
    internal const int NaFocusStatus = 66;
    internal const int EvPenHoverMove = 29;
    internal const int EvSurfaceKey = 21;
    internal const int EvSurfaceAxis = 25;
    internal const int NaTextContent = 1000;
    internal const int NaFontColor = 1001;
    internal const int NaFontSize = 1002;
    internal const int NaTextLineHeight = 1005;
    internal const int NaTextMaxLines = 1009;
    internal const int NaTextAlign = 1010;
    internal const int NaTextOverflow = 1011;
    internal const int NaImageSrc = 4000;
    internal const int NaImageObjectFit = 4001;
    internal const int NaTextInputPlaceholder = 7000;
    internal const int NaTextInputText = 7001;
    internal const int NaTextInputMaxLength = 7005;
    internal const int NaTextInputPlaceholderColor = 7007;
    internal const int NaTextInputType = 7010;
    internal const int NaButtonLabel = 9000;
    internal const int NaScrollBarDisplayMode = 1002000;
    internal const int NaScrollOffset = 1002009;
    internal const int NaXComponentId = 12000;
    internal const int NaXComponentType = 12001;
    internal const int NaXComponentSurfaceSize = 12002;

    // Verified ArkUI_AttributeItem layout (32 bytes on 64-bit OHOS).
    [StructLayout(LayoutKind.Sequential)]
    internal struct ArkUIAttributeItem
    {
        public ArkUINumberValue* Value;
        public int Size;
        public byte* String;
        public void* Object;
    }

    [StructLayout(LayoutKind.Explicit, Size = 4)]
    internal struct ArkUINumberValue
    {
        [FieldOffset(0)] public float F32;
        [FieldOffset(0)] public int I32;
        [FieldOffset(0)] public uint U32;
    }

    private static readonly ConcurrentDictionary<nint, OhosArkUINode.EventTarget> EventTargets = new();
    private static long _nextToken;
    private readonly Dictionary<nint, (nint Token, List<int> Events)> _registrations = new();
    private readonly Dictionary<nint, nint> _embedded = new();
    private readonly delegate* unmanaged[Cdecl]<nint, int, ArkUIAttributeItem*> _getAttribute;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _resetAttribute;
    private readonly nint _api;
    private readonly Dictionary<nint, OhosArkUINodeType> _nodeTypes = new();
    private readonly delegate* unmanaged[Cdecl]<int, nint> _createNode;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _disposeNode;
    private readonly delegate* unmanaged[Cdecl]<nint, nint, int> _addChild;
    private readonly delegate* unmanaged[Cdecl]<nint, nint, int> _removeChild;
    private readonly delegate* unmanaged[Cdecl]<nint, nint, int, int> _insertChildAt;
    private readonly delegate* unmanaged[Cdecl]<nint, int, ArkUIAttributeItem*, int> _setAttribute;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int, nint, int> _registerNodeEvent;
    private readonly delegate* unmanaged[Cdecl]<nint, int, void> _unregisterNodeEvent;
    private readonly delegate* unmanaged[Cdecl]<nint, delegate* unmanaged[Cdecl]<nint, void>, int> _addNodeEventReceiver;
    private readonly delegate* unmanaged[Cdecl]<nint, delegate* unmanaged[Cdecl]<nint, void>, int> _removeNodeEventReceiver;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _removeAllChildren;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int> _setLengthMetricUnit;
    private readonly delegate* unmanaged[Cdecl]<nint, nint> _getParent;

    internal NativeOhosArkUINodeBackend(nint apiPointer)
    {
        if (apiPointer == 0)
            throw new ArgumentException("ArkUI_NativeNodeAPI_1 pointer cannot be zero.", nameof(apiPointer));

        _api = apiPointer;
        _getAttribute = (delegate* unmanaged[Cdecl]<nint, int, ArkUIAttributeItem*>)(*(nint*)(apiPointer + OffGetAttribute));
        _resetAttribute = (delegate* unmanaged[Cdecl]<nint, int, int>)(*(nint*)(apiPointer + OffResetAttribute));
        _createNode = (delegate* unmanaged[Cdecl]<int, nint>)(*(nint*)(apiPointer + OffCreateNode));
        _disposeNode = (delegate* unmanaged[Cdecl]<nint, void>)(*(nint*)(apiPointer + OffDisposeNode));
        _addChild = (delegate* unmanaged[Cdecl]<nint, nint, int>)(*(nint*)(apiPointer + OffAddChild));
        _removeChild = (delegate* unmanaged[Cdecl]<nint, nint, int>)(*(nint*)(apiPointer + OffRemoveChild));
        _insertChildAt = (delegate* unmanaged[Cdecl]<nint, nint, int, int>)(*(nint*)(apiPointer + OffInsertChildAt));
        _setAttribute = (delegate* unmanaged[Cdecl]<nint, int, ArkUIAttributeItem*, int>)(*(nint*)(apiPointer + OffSetAttribute));
        _registerNodeEvent = (delegate* unmanaged[Cdecl]<nint, int, int, nint, int>)(*(nint*)(apiPointer + OffRegisterNodeEvent));
        _unregisterNodeEvent = (delegate* unmanaged[Cdecl]<nint, int, void>)(*(nint*)(apiPointer + OffUnregisterNodeEvent));
        _addNodeEventReceiver = (delegate* unmanaged[Cdecl]<nint, delegate* unmanaged[Cdecl]<nint, void>, int>)(*(nint*)(apiPointer + OffAddNodeEventReceiver));
        _removeNodeEventReceiver = (delegate* unmanaged[Cdecl]<nint, delegate* unmanaged[Cdecl]<nint, void>, int>)(*(nint*)(apiPointer + OffRemoveNodeEventReceiver));
        _removeAllChildren = (delegate* unmanaged[Cdecl]<nint, int>)(*(nint*)(apiPointer + OffRemoveAllChildren));
        _setLengthMetricUnit = (delegate* unmanaged[Cdecl]<nint, int, int>)(*(nint*)(apiPointer + OffSetLengthMetricUnit));
        _getParent = (delegate* unmanaged[Cdecl]<nint, nint>)(*(nint*)(apiPointer + OffGetParent));
    }

    /// <summary>The node is in a tree of the system. A system that cannot tell counts as yes.</summary>
    internal bool HasParent(nint handle) => _getParent == null || _getParent(handle) != 0;

    public int ApiVersion => *(int*)(_api + OffVersion);

    /// <summary>
    /// Attempts to query <c>ArkUI_NativeNodeAPI_1</c> from <c>libace_ndk.z.so</c>.
    /// Returns <c>null</c> cleanly on non-HarmonyOS hosts or when the NDK is unavailable.
    /// </summary>
    public static NativeOhosArkUINodeBackend? TryCreate()
    {
        try
        {
            ReadOnlySpan<byte> name = "ArkUI_NativeNodeAPI_1\0"u8;
            nint api;
            fixed (byte* ptr = name)
            {
                api = Abi.OH_ArkUI_QueryModuleInterfaceByName((int)ArkUINativeApiVariantKind.NativeNode, (nint)ptr);
            }
            return api == 0 ? null : new NativeOhosArkUINodeBackend(api);
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return null;
        }
    }

    public static bool AttachToNodeContent(nint nodeContentHandle, nint rootNodeHandle)
    {
        if (nodeContentHandle == 0 || rootNodeHandle == 0) return false;
        return Abi.OH_ArkUI_NodeContent_AddNode(nodeContentHandle, rootNodeHandle) == 0;
    }

    public static bool DetachFromNodeContent(nint nodeContentHandle, nint rootNodeHandle)
    {
        if (nodeContentHandle == 0 || rootNodeHandle == 0) return false;
        return Abi.OH_ArkUI_NodeContent_RemoveNode(nodeContentHandle, rootNodeHandle) == 0;
    }

    public nint CreateNode(OhosArkUINodeType nodeType)
    {
        int arkType = nodeType switch
        {
            OhosArkUINodeType.Stack => NtStack,
            OhosArkUINodeType.Scroll => NtScroll,
            OhosArkUINodeType.Button => NtButton,
            OhosArkUINodeType.Text => NtText,
            OhosArkUINodeType.TextInput => NtTextInput,
            OhosArkUINodeType.Image => NtImage,
            OhosArkUINodeType.XComponent => NtXComponent,
            _ => NtCustom,
        };
        var handle = _createNode is null ? 0 : _createNode(arkType);
        if (handle != 0)
        {
            _nodeTypes[handle] = nodeType;
            // Font sizes are logical pixels. ArkUI takes them as fp, which grows with the text size of the system in
            // an application that follows it, while Core measures the size that was asked for. Sizes set later use this unit.
            if (nodeType is OhosArkUINodeType.Text or OhosArkUINodeType.Button or OhosArkUINodeType.TextInput && _setLengthMetricUnit != null)
                _ = _setLengthMetricUnit(handle, UnitVp);
            // Core measures single-line editors to a text line. ArkUI's default
            // vertical insets can consume that entire line.
            if (nodeType == OhosArkUINodeType.TextInput) SetFloat4(handle, NaPadding, 0, 0, 0, 0);
        }
        return handle;
    }

    public void DisposeNode(nint handle)
    {
        if (handle == 0) return;
        UnbindEvents(handle);
        if (_images.ContainsKey(handle)) ClearImage(handle);
        SetContentNode(handle, 0);
        _nodeTypes.Remove(handle);
        if (_disposeNode is not null)
            _disposeNode(handle);
    }

    public void AddChild(nint parent, nint child)
    {
        if (parent != 0 && child != 0 && _addChild is not null)
            _ = _addChild(parent, child);
    }

    public void InsertChildAt(nint parent, nint child, int index)
    {
        if (parent != 0 && child != 0 && _insertChildAt is not null)
            _ = _insertChildAt(parent, child, index);
    }

    public void RemoveChild(nint parent, nint child)
    {
        if (parent != 0 && child != 0 && _removeChild is not null)
            _ = _removeChild(parent, child);
    }

    public void ClearChildren(nint parent)
    {
        if (parent != 0 && _removeAllChildren is not null)
            _ = _removeAllChildren(parent);
    }

    public void SetFramePx(nint handle, int leftPx, int topPx, int widthPx, int heightPx)
        => SetFramePx(handle, leftPx, topPx, widthPx, heightPx, position: true);

    internal void SetFramePx(nint handle, int leftPx, int topPx, int widthPx, int heightPx, bool position)
    {
        if (handle == 0 || _setAttribute is null) return;
        float density = (float)(HarmonyOSContext.Windows.Primary?.Density ?? 1.0);
        if (density <= 0f) density = 1.0f;

        if (position) SetFloat2(handle, NaPosition, leftPx / density, topPx / density);
        SetFloat1(handle, NaWidth, Math.Max(0, widthPx) / density);
        SetFloat1(handle, NaHeight, Math.Max(0, heightPx) / density);
    }

    public void SetClipToBounds(nint handle, bool clip)
        => SetInt1(handle, NaClip, clip ? 1 : 0);

    // ARKUI_VISIBILITY_VISIBLE = 0, ARKUI_VISIBILITY_NONE = 2: hidden slots take no input.
    public void SetVisible(nint handle, bool visible) => SetInt1(handle, NaVisibility, visible ? 0 : 2);

    public void SetZIndex(nint handle, int order) => SetInt1(handle, NaZIndex, order);

    // ARKUI_HIT_TEST_MODE_NONE = 3, ARKUI_ACCESSIBILITY_MODE_DISABLED_FOR_DESCENDANTS = 3.
    public void SetDecorative(nint handle)
    {
        SetInt1(handle, NaHitTestBehavior, 3);
        SetInt1(handle, NaAccessibilityMode, 3);
        SetInt1(handle, NaFocusable, 0);
    }

    public void SetBackgroundColor(nint handle, Color? color)
    {
        if (handle == 0 || _setAttribute is null) return;
        if (color is { } c) SetUInt1(handle, NaBackgroundColor, ToArgb(c));
        else Reset(handle, NaBackgroundColor);
    }

    public void SetForegroundColor(nint handle, Color? color)
    {
        if (handle == 0 || _setAttribute is null || !_nodeTypes.TryGetValue(handle, out var kind))
            return;
        if (kind is OhosArkUINodeType.Text or OhosArkUINodeType.Button or OhosArkUINodeType.TextInput)
        {
            if (color is { } c) SetUInt1(handle, NaFontColor, ToArgb(c));
            else Reset(handle, NaFontColor);
        }
    }

    public void SetBorder(nint handle, Thickness thickness, Color? color, CornerRadius cornerRadius)
    {
        if (handle == 0 || _setAttribute is null) return;
        SetFloat4(handle, NaBorderWidth, (float)thickness.Top, (float)thickness.Right, (float)thickness.Bottom, (float)thickness.Left);
        SetFloat4(handle, NaBorderRadius, (float)cornerRadius.TopLeft, (float)cornerRadius.TopRight, (float)cornerRadius.BottomLeft, (float)cornerRadius.BottomRight);
        SetUInt1(handle, NaBorderColor, color is { } c ? ToArgb(c) : 0u);
    }

    public void SetEnabled(nint handle, bool enabled)
        => SetInt1(handle, NaEnabled, enabled ? 1 : 0);

    public void SetOpacity(nint handle, double opacity)
        => SetFloat1(handle, NaOpacity, (float)Math.Clamp(opacity, 0.0, 1.0));

    public void SetText(nint handle, string? text)
    {
        if (handle == 0 || _setAttribute is null || !_nodeTypes.TryGetValue(handle, out var kind))
            return;
        switch (kind)
        {
            case OhosArkUINodeType.Text:
                SetString(handle, NaTextContent, text);
                break;
            case OhosArkUINodeType.Button:
                SetString(handle, NaButtonLabel, text);
                break;
            case OhosArkUINodeType.TextInput:
                SetString(handle, NaTextInputText, text);
                break;
        }
    }

    public void SetPlaceholder(nint handle, string? placeholder)
    {
        if (IsKind(handle, OhosArkUINodeType.TextInput))
            SetString(handle, NaTextInputPlaceholder, placeholder);
    }

    internal void SetPlaceholderColor(nint handle, Color color)
    {
        if (IsKind(handle, OhosArkUINodeType.TextInput)) SetUInt1(handle, NaTextInputPlaceholderColor, ToArgb(color));
    }

    public void SetPassword(nint handle, bool isPassword)
    {
        if (IsKind(handle, OhosArkUINodeType.TextInput))
            SetInt1(handle, NaTextInputType, isPassword ? 7 : 0); // ARKUI_TEXTINPUT_TYPE_PASSWORD=7, NORMAL=0
    }

    public void SetReadOnly(nint handle, bool isReadOnly)
    {
        if (!IsKind(handle, OhosArkUINodeType.TextInput)) return;
        if (isReadOnly) SetEditing(handle, false);
    }

    public void SetMaxLength(nint handle, int maxLength)
    {
        if (IsKind(handle, OhosArkUINodeType.TextInput))
        {
            if (maxLength > 0) SetInt1(handle, NaTextInputMaxLength, maxLength);
            else Reset(handle, NaTextInputMaxLength);
        }
    }

    public void SetTextStyle(nint handle, FontDescriptor style)
    {
        if (handle == 0 || style.FontSize <= 0 || !_nodeTypes.TryGetValue(handle, out var kind))
            return;
        if (kind is OhosArkUINodeType.Text or OhosArkUINodeType.Button or OhosArkUINodeType.TextInput)
        {
            SetFloat1(handle, NaFontSize, (float)style.FontSize);
            var font = OhosTextStyle.FontStyle(style);
            var families = OhosTextStyle.ControlFamilies(style);
            if (kind == OhosArkUINodeType.TextInput) SetPlaceholderFont(handle, (float)style.FontSize, font, families);
            SetInt1(handle, NaFontWeight, font.Weight);
            SetInt1(handle, NaFontStyle, font.Slant);
            SetFloat1(handle, NaLetterSpacing, (float)style.LetterSpacing);
            if (families is not null) SetString(handle, NaFontFamily, families);
            else Reset(handle, NaFontFamily);
            // Buttons have no such attribute.
            if (kind == OhosArkUINodeType.Button) return;
            if (style.Features.Count > 0) SetString(handle, NaFontFeature, style.Features.ToCss());
            else Reset(handle, NaFontFeature);
        }
    }

    private void SetPlaceholderFont(nint handle, float size, OhosFontStyle font, string? families)
    {
        if (_setAttribute is null) return;
        ArkUINumberValue* v = stackalloc ArkUINumberValue[3];
        v[0].F32 = size;
        v[1].I32 = font.Slant;
        v[2].I32 = font.Weight;
        fixed (byte* text = families is null ? null : OhosTextStyle.Utf8(families))
        {
            ArkUIAttributeItem item = new() { Value = v, Size = 3, String = text };
            _ = _setAttribute(handle, NaPlaceholderFont, &item);
        }
    }

    public void SetTextAlignment(nint handle, TextLayoutAlignment alignment)
    {
        if (!IsKind(handle, OhosArkUINodeType.Text) && !IsKind(handle, OhosArkUINodeType.TextInput))
            return;
        int ark = alignment switch
        {
            TextLayoutAlignment.Center => 1,
            TextLayoutAlignment.End => 2,
            _ => 0,
        };
        SetInt1(handle, NaTextAlign, ark);
    }

    public void SetWrapping(nint handle, TextLayoutWrapping wrapping)
    {
        SetMaxLines(handle, wrapping == TextLayoutWrapping.NoWrap ? 1 : null);
    }

    public void SetTrimming(nint handle, TextLayoutTrimming trimming)
    {
        if (!IsKind(handle, OhosArkUINodeType.Text)) return;
        int ark = trimming switch
        {
            TextLayoutTrimming.CharacterEllipsis or TextLayoutTrimming.WordEllipsis => 2, // ELLIPSIS
            _ => 0,
        };
        SetInt1(handle, NaTextOverflow, ark);
    }

    public void SetDirection(nint handle, TextLayoutDirection direction)
        => SetInt1(handle, NaDirection, direction switch
        {
            TextLayoutDirection.LeftToRight => 0, TextLayoutDirection.RightToLeft => 1, _ => 3
        });

    public void SetMaxLines(nint handle, int? maxLines)
    {
        if (!IsKind(handle, OhosArkUINodeType.Text)) return;
        if (maxLines is > 0) SetInt1(handle, NaTextMaxLines, maxLines.Value);
        else Reset(handle, NaTextMaxLines);
    }

    public void SetLineHeight(nint handle, double? lineHeight)
    {
        if (!IsKind(handle, OhosArkUINodeType.Text)) return;
        if (lineHeight is > 0) SetFloat1(handle, NaTextLineHeight, (float)lineHeight.Value);
        else Reset(handle, NaTextLineHeight);
    }

    private bool IsKind(nint handle, OhosArkUINodeType expected)
        => handle != 0 && _nodeTypes.TryGetValue(handle, out var actual) && actual == expected;

    public void SetLanguage(nint handle, string? language) { }

    public void SetImageStretch(nint handle, ImageStretch stretch)
    {
        int ark = stretch switch
        {
            ImageStretch.UniformToFill => 1, // COVER
            ImageStretch.Fill => 3,          // FILL
            ImageStretch.None => 5,          // NONE
            _ => 0,                          // CONTAIN
        };
        SetInt1(handle, NaImageObjectFit, ark);
    }

    public void SetScrollOffsetPx(nint handle, double horizontalPx, double verticalPx)
    {
        float density = (float)(HarmonyOSContext.Windows.Primary?.Density ?? 1.0);
        if (density <= 0f) density = 1.0f;
        SetFloat2(handle, NaScrollOffset, (float)(horizontalPx / density), (float)(verticalPx / density));
    }

    public void SetScrollBarVisibility(nint handle, ScrollBarVisibility horizontal, ScrollBarVisibility vertical)
    {
        bool x = horizontal != ScrollBarVisibility.Disabled, y = vertical != ScrollBarVisibility.Disabled;
        var direction = !x && !y ? 3 : !y ? 1 : x && Sdk >= 20 ? 4 : 0;
        SetInt1(handle, NaScrollDirection, direction);
        var effective = !x ? vertical : !y ? horizontal :
            horizontal == ScrollBarVisibility.Visible || vertical == ScrollBarVisibility.Visible ? ScrollBarVisibility.Visible :
            horizontal == ScrollBarVisibility.Hidden && vertical == ScrollBarVisibility.Hidden ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        int ark = effective switch
        {
            ScrollBarVisibility.Disabled or ScrollBarVisibility.Hidden => 0, // OFF
            ScrollBarVisibility.Visible => 2,                                // ON
            _ => 1,                                                          // AUTO
        };
        SetInt1(handle, NaScrollBarDisplayMode, ark);
    }

    public void SetExtentPx(nint handle, int widthPx, int heightPx) { }

    public void SetContentNode(nint host, nint content)
    {
        if (host == 0) return;
        // The host is an ArkUI Stack, not a NodeContent slot. Borrowed nodes
        // must be unparented before the owner destroys them.
        if (_embedded.Remove(host, out var old)) RemoveChild(host, old);
        if (content == 0 || content == host || _addChild is null) return;
        if (_addChild(host, content) == 0) _embedded[host] = content;
    }

    public void ConfigureXComponent(nint handle, string id, int type = 0)
    {
        if (!IsKind(handle, OhosArkUINodeType.XComponent) || string.IsNullOrEmpty(id))
            return;
        SetString(handle, NaXComponentId, id);
        SetInt1(handle, NaXComponentType, type);
    }

    internal void SetSurfaceFocusable(nint handle, bool enabled) => SetInt1(handle, NaFocusable, enabled ? 1 : 0);
    internal void FocusSurface(nint handle) => SetInt1(handle, NaFocusStatus, 1);

    private static int Sdk => HarmonyOSContext.HasHostApi ? Abi.OH_GetSdkApiVersion() : 0;

    private void Reset(nint handle, int attribute)
    {
        if (handle != 0 && _resetAttribute != null) _resetAttribute(handle, attribute);
    }

    public void SetFocusable(nint handle, bool value)
    {
        // ArkUI disables descendant focus when a focus scope is explicitly
        // marked non-focusable. Leave traversal to the scope in this case.
        var scope = IsKind(handle, OhosArkUINodeType.Stack) || IsKind(handle, OhosArkUINodeType.Scroll);
        SetSurfaceFocusable(handle, scope || value);
    }
    public bool RequestFocus(nint handle) => SetInt1(handle, NaFocusStatus, 1);

    internal bool SetEditing(nint handle, bool value) => SetInt1(handle, NaEditing, value ? 1 : 0);

    internal void ConfigureInput(nint handle, bool password, TextInputContentType type, TextInputReturnKey key, bool keyboard)
    {
        SetInt1(handle, NaTextInputType, password ? 7 : type switch
        {
            TextInputContentType.Pin => 8, TextInputContentType.Digits => 2,
            TextInputContentType.Number => 12, TextInputContentType.Email => 5,
            TextInputContentType.Password => 7, _ => 0
        });
        SetInt1(handle, NaEnterKey, key switch
        {
            TextInputReturnKey.Go => 2, TextInputReturnKey.Search => 3, TextInputReturnKey.Send => 4,
            TextInputReturnKey.Next => 5, TextInputReturnKey.Previous => 7, TextInputReturnKey.Return => 8, _ => 6
        });
        SetInt1(handle, NaKeyboardOnFocus, keyboard ? 1 : 0);
        SetInt1(handle, NaShowKeyboardOnFocus, keyboard ? 1 : 0);
    }

    internal (int Start, int End) GetSelection(nint handle, int fallback)
    {
        var item = _getAttribute == null ? null : _getAttribute(handle, NaSelection);
        return item != null && item->Value != null && item->Size >= 2
            ? (item->Value[0].I32, item->Value[1].I32) : (fallback, fallback);
    }

    internal void SetSelection(nint handle, int start, int end)
    {
        if (handle == 0 || _setAttribute == null) return;
        ArkUINumberValue* range = stackalloc ArkUINumberValue[2];
        range[0].I32 = start;
        range[1].I32 = end;
        ArkUIAttributeItem item = new() { Value = range, Size = 2 };
        _setAttribute(handle, NaSelection, &item);
    }

    private void ReportOffset(OhosArkUINode node)
    {
        // OnDidScroll carries deltas. Query both absolute vp offsets after layout.
        var item = _getAttribute == null ? null : _getAttribute(node.NativeHandle, NaScrollOffset);
        if (item != null && item->Value != null && item->Size >= 2)
            node.RaiseNativeScrolled(item->Value[0].F32, item->Value[1].F32);
    }

    public void BindEvents(nint handle, OhosArkUINode node)
    {
        if (handle == 0 || _registerNodeEvent == null || _addNodeEventReceiver == null ||
            !_nodeTypes.TryGetValue(handle, out var kind) || _registrations.ContainsKey(handle)) return;
        if (_addNodeEventReceiver(handle, &OnNativeNodeEvent) != 0) return;
        // Native handles can be recycled while old async events are queued.
        var token = (nint)Interlocked.Increment(ref _nextToken);
        var events = new List<int>(7);
        _registrations.Add(handle, (token, events));
        EventTargets[token] = node.Target;
        bool Register(int type)
        {
            if (_registerNodeEvent(handle, type, type, token) != 0) return false;
            events.Add(type);
            return true;
        }

        Register(EvFocus);
        Register(EvBlur);
        switch (kind)
        {
            case OhosArkUINodeType.Button:
                Register(EvClick);
                break;
            case OhosArkUINodeType.TextInput:
                if (Sdk < 15 || !Register(EvPreview)) Register(EvTextInputChange);
                Register(EvSelection);
                Register(EvSubmit);
                Register(EvWillInsert);
                Register(EvWillDelete);
                break;
            case OhosArkUINodeType.Scroll:
                Register(EvDidScroll);
                break;
            case OhosArkUINodeType.XComponent:
                int sdk = Sdk;
                if (sdk >= 14) node.HasKeyEvents = Register(EvSurfaceKey);
                if (sdk >= 17) node.HasAxisEvents = Register(EvSurfaceAxis);
                if (sdk >= 15) Register(EvPenHoverMove);
                break;
        }
    }

    public void UnbindEvents(nint handle)
    {
        if (!_registrations.Remove(handle, out var binding)) return;
        EventTargets.TryRemove(binding.Token, out _);
        if (_unregisterNodeEvent != null)
            foreach (var type in binding.Events) _unregisterNodeEvent(handle, type);
        if (_removeNodeEventReceiver != null) _removeNodeEventReceiver(handle, &OnNativeNodeEvent);
    }

    internal void RegisterClick(nint handle)
    {
        if (handle == 0 || _registerNodeEvent == null ||
            !_registrations.TryGetValue(handle, out var binding) ||
            binding.Events.Contains(EvClick))
            return;
        if (_registerNodeEvent(handle, EvClick, EvClick, binding.Token) == 0)
            binding.Events.Add(EvClick);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeNodeEvent(nint nodeEvent)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (nodeEvent == 0) return;
            nint nodeHandle = Abi.OH_ArkUI_NodeEvent_GetNodeHandle(nodeEvent);
            if (nodeHandle == 0 || !EventTargets.TryGetValue(Abi.OH_ArkUI_NodeEvent_GetUserData(nodeEvent), out var registered) ||
                registered.Node is not { } target || target.NativeHandle != nodeHandle)
                return;

            int eventType = Abi.OH_ArkUI_NodeEvent_GetEventType(nodeEvent);
            DispatchNodeEvent(target, eventType, nodeEvent);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    internal static void DispatchNodeEvent(OhosArkUINode target, int eventType, nint nodeEvent)
    {
        switch (eventType)
        {
            case EvSurfaceAxis:
                if (nodeEvent != 0) target.SurfaceAxis?.Invoke(Abi.OH_ArkUI_NodeEvent_GetInputEvent(nodeEvent));
                break;
            case EvSurfaceKey:
                if (nodeEvent != 0) target.SurfaceKey?.Invoke(Abi.OH_ArkUI_NodeEvent_GetInputEvent(nodeEvent));
                break;
            case EvPenHoverMove:
                if (nodeEvent != 0) target.PenHoverMove?.Invoke(Abi.OH_ArkUI_NodeEvent_GetInputEvent(nodeEvent));
                break;
            case EvClick:
                target.RaiseNativeClicked();
                break;
            case EvFocus:
                target.RaiseNativeFocusChanged(true);
                break;
            case EvBlur:
                target.RaiseNativeFocusChanged(false);
                break;
            case EvWillInsert:
            case EvWillDelete:
                if (nodeEvent != 0)
                {
                    ArkUINumberValue allow = new() { I32 = target.IsReadOnly ? 0 : 1 };
                    Abi.OH_ArkUI_NodeEvent_SetReturnNumberValue(nodeEvent, (nint)(&allow), 1);
                }
                break;
            case EvSelection:
                target.RaiseNativeSelectionChanged();
                break;
            case EvSubmit:
                target.RaiseNativeSubmitted();
                break;
            case EvDidScroll:
                target.NativeBackend?.ReportOffset(target);
                break;
            case EvPreview:
                var change = nodeEvent == 0 ? null : (nint*)Abi.OH_ArkUI_NodeEvent_GetTextChangeEvent(nodeEvent);
                if (change == null) break;
                bool composing = change[1] != 0 && *(byte*)change[1] != 0;
                target.RaiseNativeCompositionChanged(composing);
                if (!composing && change[0] != 0) target.RaiseNativeTextChanged(Marshal.PtrToStringUTF8(change[0]));
                break;
            case EvTextInputChange:
                nint strEvent = nodeEvent != 0 ? Abi.OH_ArkUI_NodeEvent_GetStringAsyncEvent(nodeEvent) : 0;
                string? text = null;
                if (strEvent != 0)
                {
                    nint pStr = *(nint*)strEvent;
                    if (pStr != 0)
                        text = Marshal.PtrToStringUTF8(pStr);
                }
                if (text != null) target.RaiseNativeTextChanged(text);
                break;
        }
    }

    private bool SetInt1(nint handle, int attr, int value)
    {
        if (handle == 0 || _setAttribute is null) return false;
        ArkUINumberValue v = default;
        v.I32 = value;
        ArkUIAttributeItem item = new() { Value = &v, Size = 1 };
        return _setAttribute(handle, attr, &item) == 0;
    }

    private void SetUInt1(nint handle, int attr, uint value)
    {
        if (handle == 0 || _setAttribute is null) return;
        ArkUINumberValue v = default;
        v.U32 = value;
        ArkUIAttributeItem item = new() { Value = &v, Size = 1 };
        _ = _setAttribute(handle, attr, &item);
    }

    private void SetFloat1(nint handle, int attr, float value)
    {
        if (handle == 0 || _setAttribute is null) return;
        ArkUINumberValue v = default;
        v.F32 = value;
        ArkUIAttributeItem item = new() { Value = &v, Size = 1 };
        _ = _setAttribute(handle, attr, &item);
    }

    private void SetFloat2(nint handle, int attr, float a, float b)
    {
        if (handle == 0 || _setAttribute is null) return;
        ArkUINumberValue* v = stackalloc ArkUINumberValue[2];
        v[0].F32 = a;
        v[1].F32 = b;
        ArkUIAttributeItem item = new() { Value = v, Size = 2 };
        _ = _setAttribute(handle, attr, &item);
    }

    private void SetFloat4(nint handle, int attr, float a, float b, float c, float d)
    {
        if (handle == 0 || _setAttribute is null) return;
        ArkUINumberValue* v = stackalloc ArkUINumberValue[4];
        v[0].F32 = a;
        v[1].F32 = b;
        v[2].F32 = c;
        v[3].F32 = d;
        ArkUIAttributeItem item = new() { Value = v, Size = 4 };
        _ = _setAttribute(handle, attr, &item);
    }

    private void SetString(nint handle, int attr, string? text)
    {
        if (handle == 0 || _setAttribute is null) return;
        byte[] utf8 = Encoding.UTF8.GetBytes((text ?? string.Empty) + "\0");
        fixed (byte* ptr = utf8)
        {
            ArkUIAttributeItem item = new() { String = ptr };
            _ = _setAttribute(handle, attr, &item);
        }
    }

    private static uint ToArgb(Color c)
        => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
}
