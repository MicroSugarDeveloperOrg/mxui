using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed class DomPresentation : IWasmDomPresentation, IRenderSurfaceTextLayoutFeature, IDrawingControlTemplateLayoutFeature, IDrawingDataTemplateLayoutPrototypeUpdateFeature, IDrawingNativeTablePresentationFeature
{
    public bool RequiresRealizedCellElements => true;
    private SurfaceLayoutLifetime _owner = null!;
    private WasmTextLayoutCache _text = null!;
    public void AttachTextOwner(SurfaceLayoutLifetime owner)
    {
        _owner = owner;
        _text = new(owner);
    }

    private readonly HashSet<IDrawingTextBox> _nativeEditors = new();
    private readonly Dictionary<int, DrawingTextBlock> _richTextBlocks = new();
    private readonly ConditionalWeakTable<DrawingTextBox, EditorRunPacket> _richEditorPackets = new();
    private readonly DomContentIdentities _contentIdentities = new();
    private readonly DomAxisScrolls _axisScrolls = new();
    private ConditionalWeakTable<object, DomTemplateLayoutPresentation.PrototypeSnapshot> _prototypes = new();
    private JSObject? _root;
    private DrawingSemanticBridge? _editorSemantics;
    private readonly bool _templateLayoutEnabled, _controlLayoutEnabled, _nativeScrollEnabled;
    internal DomPresentation(bool enableDataTemplateLayout = true, bool enableControlTemplateLayout = true, bool enableNativeScroll = true)
    { _templateLayoutEnabled = enableDataTemplateLayout; _controlLayoutEnabled = enableControlTemplateLayout; _nativeScrollEnabled = enableNativeScroll; }
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
        => typeof(TFeature) == typeof(IDrawingNativeTablePresentationFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature) ? this as TFeature
            : typeof(TFeature) == typeof(IDrawingDataTemplateLayoutPrototypeUpdateFeature) ? (_templateLayoutEnabled || _controlLayoutEnabled ? this as TFeature : null)
            : typeof(TFeature) == typeof(IDrawingDataTemplateLayoutPrototypeFeature) ? (_templateLayoutEnabled || _controlLayoutEnabled ? this as TFeature : null)
            : typeof(TFeature) == typeof(IDrawingControlTemplateLayoutFeature) ? (_controlLayoutEnabled ? this as TFeature : null)
            : typeof(TFeature) == typeof(IDrawingDataTemplateLayoutFeature) && _templateLayoutEnabled ? this as TFeature : null;
    public JSObject Create(Action changed, Action<double> frame)
    {
        var state = RenderInterop.CreateDom(changed, frame);
        _root = state.GetPropertyAsJSObject("canvas") ?? throw new InvalidOperationException("DOM surface has no root.");
        DomInterop.AttachRenderBridge(state);
        if (_nativeScrollEnabled)
        {
            DomInterop.AttachAxisScroll(state, _axisScrolls.Submit);
            DomInterop.AttachEditorScroll(state, SubmitEditorScroll);
        }
        return state;
    }
    public IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan,
        IReadOnlyList<IDrawingElement> styledPrototype, object? item)
        => _root is null || !(_templateLayoutEnabled || _controlLayoutEnabled) ? null : DomTemplateLayoutPresentation.TryCreate(_root, plan, styledPrototype, item, owner: _owner);
    public IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan,
        IReadOnlyList<IDrawingElement> styledPrototype, object? item, object prototypeIdentity, long prototypeVersion)
        => _root is null || !(_templateLayoutEnabled || _controlLayoutEnabled) ? null :
            DomTemplateLayoutPresentation.TryCreate(_root, plan, styledPrototype, item,
                _prototypes.GetValue(prototypeIdentity, static _ => new()), prototypeVersion, owner: _owner);
    public bool TryUpdate(IDrawingDataTemplateLayoutPresentation presentation, DrawingDataTemplateLayoutPlan plan,
        IReadOnlyList<IDrawingElement> styledPrototype, object? item, object prototypeIdentity, long prototypeVersion)
        => _root is not null && presentation is DomTemplateLayoutPresentation existing && existing.BelongsTo(_owner, plan) &&
            DomTemplateLayoutPresentation.TryCreate(_root, plan, styledPrototype, item,
                _prototypes.GetValue(prototypeIdentity, static _ => new()), prototypeVersion, _owner, existing) is not null;
    public TextLayout? CreateTextLayout(TextLayoutRequest request) =>
        _root is { } root && _owner.Info is { } info
            ? WasmDrawingSession.MeasureTextLayout(root, request, _text, _owner, info.Generation) : null;
    public IDrawingSession Begin(JSObject element, RenderSurfaceInfo info, Action completed, DrawingSemanticBridge semantics)
    {
        _root = element; // Borrowed from the host, never disposed by this backend.
        _nativeEditors.Clear();
        _richTextBlocks.Clear();
        _contentIdentities.SetEnvironment(info);
        var session = new WasmDrawingSession(element, info, _owner, _text, null, completed)
            { NativeEditors = _nativeEditors, RichTextBlocks = _richTextBlocks, NativeSemantics = semantics, NativeScrollEnabled = _nativeScrollEnabled, InteractiveTemplateLayoutEnabled = _controlLayoutEnabled, ContentIdentities = _contentIdentities, AxisScrolls = _axisScrolls };
        _axisScrolls.BeginFrame();
        session.PrepareRetainedContent();
        return session;
    }
    public void Reset(bool preservePrototypeStyles = false)
    {
        _axisScrolls.Reset();
        _editorSemantics = null;
        _text.Clear(); _nativeEditors.Clear(); _richTextBlocks.Clear(); _contentIdentities.Clear();
        if (!preservePrototypeStyles) _prototypes = new();
    }
    public void Dispose()
        => DrawingSessionCleanup.Run(() => { if (_root is not null) DomInterop.DisposeHost(_root); }, () => Reset(), () => _root = null);
    internal static DrawingTextBox? NativeEditor(IDrawingElement part, bool allowScrollingEditor, out Thickness insets)
    {
        insets = default;
        if (part is not DrawingTextBoxPresenter presenter) return null;
        var visited = new HashSet<IDrawingElement>();
        for (var node = part.TemplatedParent ?? part.VisualParent; node is not null && visited.Add(node); node = node.TemplatedParent ?? node.VisualParent)
            if (node is DrawingTextBox box)
                return CanPresentEditor(box) || allowScrollingEditor && DomNativeControlPolicy.TryGetScrollingEditorInsets(box, presenter, out insets) ? box : null;
        return null;
    }
    internal static bool CanPresentEditor(DrawingTextBox editor)
        => DomNativeControlPolicy.CanPresentTextEditor(editor) || DomNativeControlPolicy.CanPresentPasswordEditor(editor) ||
            DomNativeControlPolicy.CanPresentRichEditor(editor);
    private bool SubmitEditorScroll(int id, double horizontal, double vertical)
        => _editorSemantics is { } semantics && semantics.TryGetTextEditor(id, out var editor) &&
            _nativeEditors.Contains(editor) &&
            editor is DrawingTextBox { IsInputEnabled: true, ScrollViewer: { Content: DrawingTextBoxPresenter presenter } viewer } box &&
            DomNativeControlPolicy.TryGetScrollingEditorInsets(box, presenter, out _) && viewer.SetSemanticScrollPercent(horizontal, vertical);

    public bool? ApplyNativeEditorText(int id, string text, int caret)
        => _editorSemantics is { } semantics && semantics.TryGetTextEditor(id, out var editor) &&
            editor is DrawingTextBox { IsPassword: false, Mask: null, RichText: null } plain &&
            _nativeEditors.Contains(editor) ? plain.SetSemanticText(text, caret) : null;

    public bool ApplyRichEditorCommand(JSObject state, int id, string pattern, string text, int start, int end)
    {
        if (_richTextBlocks.TryGetValue(id, out var block))
        {
            if (_editorSemantics?.GetElementId(block) != id || !block.IsFocused) return false;
            if (pattern == "rich-portable-copy")
                return block.TryPublishRichClipboardSelection((plain, html) => RenderInterop.WriteRichEditorClipboard(state, plain, html));
            if (pattern != "rich-copy") return false;
            _ = block.CopyAsync();
            return true;
        }
        if (_editorSemantics is not { } semantics || !semantics.TryGetTextEditor(id, out var editor) ||
            editor is not DrawingTextBox { RichText: not null, IsFocused: true, IsInputEnabled: true } rich ||
            !_nativeEditors.Contains(editor)) return false;
        if (rich.ScrollViewer is { Content: DrawingTextBoxPresenter presenter })
        {
            if (!DomNativeControlPolicy.TryGetScrollingEditorInsets(rich, presenter, out _)) return false;
        }
        else if (!DomNativeControlPolicy.CanPresentRichEditor(rich)) return false;
        switch (pattern)
        {
            case "rich-replace": return semantics.ReplaceTextRange(id, start, end - start, text);
            case "rich-text": return semantics.SetText(id, text) && semantics.SetSelection(id, start, start);
            case "rich-copy": _ = rich.CopyAsync(); return true;
            case "rich-cut": _ = rich.CutAsync(); return true;
            case "rich-paste": _ = rich.PasteAsync(); return true;
            case "rich-portable-copy":
            case "rich-portable-cut":
                return rich.TryPublishRichClipboardSelection(pattern == "rich-portable-cut",
                    (plain, html) => RenderInterop.WriteRichEditorClipboard(state, plain, html));
            case "rich-native-copy":
            case "rich-native-cut":
                return rich.AuthorizeNativeRichClipboard(pattern == "rich-native-cut");
            case "rich-portable-paste": return PasteRichClipboard(state, rich);
            case "rich-undo": return rich.Undo();
            case "rich-redo": return rich.Redo();
            default: return false;
        }
    }

    private static bool PasteRichClipboard(JSObject state, DrawingTextBox editor)
    {
        var plain = RenderInterop.ReadRichEditorClipboard(state, DataTransferPackage.Text);
        var html = RenderInterop.ReadRichEditorClipboard(state, DataTransferPackage.Html);
        if (plain.Length == 0 && html.Length == 0) return false;
        try
        {
            var data = DataTransferPackage.Empty.WithText(plain);
            if (html.Length != 0) data = data.WithText(html, DataTransferPackage.Html);
            return editor.TryPasteRichClipboard(data);
        }
        catch (ArgumentException) { return false; }
    }

    public void SyncEditors(JSObject state, DrawingSemanticBridge semantics, IReadOnlyList<DrawingSemanticNode> nodes)
    {
        _editorSemantics = semantics;
        var rows = new StringBuilder();
        var errors = new StringBuilder();
        foreach (var node in nodes)
        {
            if (!semantics.TryGetTextEditor(node.Id, out var candidate) || !_nativeEditors.Contains(candidate) || candidate is not DrawingTextBox editor) continue;
            var font = editor.TextStyle;
            var hosted = editor.ScrollViewer;
            var viewport = editor.TextViewportInsets;
            if (hosted is not null && (hosted.Content is not DrawingTextBoxPresenter presenter ||
                !DomNativeControlPolicy.TryGetScrollingEditorInsets(editor, presenter, out viewport))) continue;
            // A hosted rich editor's slot already excludes the template's scrollbar strips.
            if (hosted is not null && editor.RichText is not null) viewport = Thickness.Zero;
            var inset = hosted is not null ? viewport : new Thickness(editor.Padding.Left + viewport.Left,
                editor.Padding.Top + viewport.Top, editor.Padding.Right + viewport.Right, editor.Padding.Bottom + viewport.Bottom);
            var border = hosted is null ? editor.BorderThickness : Thickness.Zero;
            var fields = new[] {
                node.Id.ToString(CultureInfo.InvariantCulture), WasmFonts.FamilyList(font) ?? "sans-serif",
                Number(font.FontSize), font.Weight.ToOpenTypeWeight().ToString(CultureInfo.InvariantCulture),
                font.Style == FontStyle.Italic ? "italic" : "normal", Css(editor.Foreground),
                Css(editor.CaretBrush), Css(editor.SelectionBrush),
                editor.Placeholder ?? "", Css(editor.PlaceholderBrush),
                Number(inset.Left + border.Left), Number(inset.Top + border.Top), Number(inset.Right + border.Right), Number(inset.Bottom + border.Bottom),
                EditorAlignment(editor),
                editor.Direction == TextLayoutDirection.RightToLeft ? "rtl" : editor.Direction == TextLayoutDirection.LeftToRight ? "ltr" : "auto",
                editor.LineHeight is { } lineHeight ? Number(lineHeight) + "px" : "normal",
                Number(viewport.Left), Number(viewport.Top), Number(viewport.Right), Number(viewport.Bottom) };
            rows.AppendJoin('\t', fields.Select(Uri.EscapeDataString));
            if (editor.RichText is { } rich)
            {
                rows.Append("\trich\t").Append(editor.Wrapping == TextLayoutWrapping.Wrap ? "wrap" : "pre")
                    .Append('\t').Append(Uri.EscapeDataString(EditorRuns(editor, rich)));
            }
            if (hosted is not null)
            {
                if (editor.RichText is null)
                    rows.Append('\t').Append(editor.Wrapping == TextLayoutWrapping.Wrap ? "soft" : "off");
                var scroll = hosted.SemanticScrollState;
                rows.Append('\t').Append(Number(scroll.HorizontalPercent))
                    .Append('\t').Append(Number(scroll.VerticalPercent));
            }
            rows.Append('\n');
            if (DomNativeControlPolicy.EditorValidationMessage(editor) is { Length: > 0 } error)
            {
                errors.Append(fields[0]).Append('\t').Append(Uri.EscapeDataString(error));
                if (editor.HasValidationErrors)
                    errors.Append('\t').Append(Uri.EscapeDataString(editor.AutomationName ?? editor.Placeholder ?? ""));
                errors.Append('\n');
            }
        }
        DomInterop.SyncEditors(state, rows.ToString(), errors.ToString());
    }

    private static string EditorAlignment(DrawingTextBox editor)
    {
        var paragraphs = editor.RichText is null ? null : editor.ParagraphOptions;
        var align = paragraphs?.PhysicalAlignment switch
        {
            TextLayoutAlignment.Start => "left",
            TextLayoutAlignment.Center => "center",
            TextLayoutAlignment.End => "right",
            _ => editor.TextAlignment == TextLayoutAlignment.Center ? "center" :
                editor.TextAlignment == TextLayoutAlignment.End ? "end" : "start"
        };
        return paragraphs?.Justify == true && editor.Wrapping == TextLayoutWrapping.Wrap ? align + "|justify" : align;
    }

    private string EditorRuns(DrawingTextBox editor, RichTextDocument rich)
    {
        var options = editor.ParagraphOptions;
        var language = editor.Language;
        var scale = editor.SystemTextScale;
        var font = editor.TextStyle;
        var cached = _richEditorPackets.GetValue(editor, static _ => new());
        if (ReferenceEquals(cached.Document, rich) && cached.Options == options && cached.Language == language &&
            cached.Scale == scale && Equals(cached.Font, font))
            return cached.Rows;
        var rows = new StringBuilder();
        if (language is not null) rows.Append("@language\t").Append(Uri.EscapeDataString(language)).Append('\n');
        if (font.HasTypography)
            rows.Append("@font\t").AppendJoin('\t', FontTypography(font).Select(Uri.EscapeDataString)).Append('\n');
        var breaks = options?.BreakProvider is { } provider
            ? AdvancedTextLayout.GetParagraphProviderBreaks(rich.Text, provider, language) : Array.Empty<TextBreakOpportunity>();
        var index = 0;
        var offset = 0;
        foreach (var run in rich.Runs)
        {
            var after = offset + run.Text.Length;
            var markers = new StringBuilder();
            if (run.InlineObject is null)
            {
                while (index < breaks.Count && breaks[index].Position <= after)
                {
                    var marker = breaks[index++];
                    if (marker.Position < offset) continue;
                    if (markers.Length != 0) markers.Append(',');
                    markers.Append((marker.Position - offset).ToString(CultureInfo.InvariantCulture))
                        .Append(marker.Hyphen ? 'h' : 'b');
                }
            }
            AppendRichRun(rows, run.Text, run.Style, run.InlineObject, scale, markers.ToString());
            offset = after;
        }
        cached.Document = rich;
        cached.Options = options;
        cached.Language = language;
        cached.Scale = scale;
        cached.Font = font;
        return cached.Rows = rows.ToString();
    }

    private sealed class EditorRunPacket
    {
        internal RichTextDocument? Document;
        internal TextParagraphOptions? Options;
        internal string? Language;
        internal double Scale;
        internal FontDescriptor? Font;
        internal string Rows = "";
    }

    internal static string[] FontTypography(FontDescriptor font) =>
        [WasmDrawingSession.StretchKeyword(font.Stretch), Number(font.LetterSpacing) + "px", font.Features.ToCss()];

    internal static void AppendRichRun(StringBuilder rows, string text, TextRunStyle style, TextInlineObject? ink, double scale, string markers = "")
    {
        var font = style.Font?.Scale(scale);
        var decoration = style.Decorations;
        var lines = new List<string>(3);
        if (decoration.HasFlag(TextDecorationKind.Underline)) lines.Add("underline");
        if (decoration.HasFlag(TextDecorationKind.Strikethrough)) lines.Add("line-through");
        if (decoration.HasFlag(TextDecorationKind.Overline)) lines.Add("overline");
        // CSS has no baseline line. A raised underline supplies it.
        if (decoration.HasFlag(TextDecorationKind.Baseline) && !decoration.HasFlag(TextDecorationKind.Underline)) lines.Add("baseline");
        var fields = new[] { text, font is not null ? WasmFonts.FamilyList(font) ?? "" : "",
            font is not null ? Number(font.FontSize) + "px" : "",
            font?.Weight.ToOpenTypeWeight().ToString(CultureInfo.InvariantCulture) ?? "",
            font is null ? "" : font.Style == FontStyle.Italic ? "italic" : "normal",
            style.Color is { } color ? $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}" : "",
            string.Join(" ", lines), VerticalAlign(style.BaselineAlignment),
            ink is not null ? Number(ink.Size.Width * scale) : "",
            ink is not null ? Number(ink.Size.Height * scale) : "",
            ink is not null ? Number((ink.Baseline - ink.Size.Height) * scale) : "", markers,
            style.FontVariant == TextRunFontVariant.SmallCaps ? "small-caps" :
                style.FontVariant == TextRunFontVariant.AllSmallCaps ? "all-small-caps" : "" };
        rows.AppendJoin('\t', fields.Select(Uri.EscapeDataString));
        if (style.HorizontalScale != 1 || font is not null)
        {
            rows.Append('\t').Append(Number(style.HorizontalScale));
            // A run's explicit descriptor can reset typography inherited from the editor.
            if (font is not null)
                rows.Append('\t').AppendJoin('\t', FontTypography(font).Select(Uri.EscapeDataString));
        }
        rows.Append('\n');
    }

    // CSS vertical-align for a run's BaselineAlignment; empty keeps the browser default (baseline).
    private static string VerticalAlign(BaselineAlignment alignment) => alignment switch
    {
        BaselineAlignment.Superscript => "super", BaselineAlignment.Subscript => "sub",
        BaselineAlignment.Top => "top", BaselineAlignment.Center => "middle", BaselineAlignment.Bottom => "bottom",
        BaselineAlignment.TextTop => "text-top", BaselineAlignment.TextBottom => "text-bottom", _ => "",
    };
    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    internal static string Css(Brush? brush) => brush is SolidColorBrush { Color: var c }
        ? $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}" : "transparent";
}

internal sealed partial class WasmDrawingSession : IDrawingNativeTextPresentationContext, IDrawingNativeControlPresentationContext, IDrawingDataTemplateLayoutDrawingContext,
    IAbortableDrawingSession, IDrawingSessionDamage
{
    // Retained DOM commits reconcile the visible tree, not a rectangular bitmap.
    // Repair the full viewport even when the controller supplies pixel damage.
    public Rect? RepaintBounds => null;
    internal HashSet<IDrawingTextBox>? NativeEditors { get; init; }
    internal DrawingSemanticBridge? NativeSemantics { get; init; }
    internal bool NativeScrollEnabled { get; init; }
    internal void PresentTemplateLayout(JSObject handle, Size size)
    { CheckAccess(); DomInterop.PresentTemplateLayout(ImmediateSession, handle, size.Width, size.Height); }
    public IDisposable? BeginNativeControl(IDrawingElement element)
    {
        CheckAccess();
        if (TryBeginMenu(element) is { } menuScope) return menuScope;
        if (TryBeginDropDownButton(element) is { } dropDownScope) return dropDownScope;
        if (TryBeginNavigationControl(element) is { } navigationScope) return navigationScope;
        if (TryBeginLayoutRegion(element) is { } regionScope) return regionScope;
        if (element is DrawingDisclosurePanel disclosure && TryBeginDisclosureLayout(disclosure) is { } disclosureScope)
            return disclosureScope;
        if (element is DrawingPopup popup && DomNativeControlPolicy.NativeTreeSelectPopupOwner(popup) is { } treePopup)
        {
            DomInterop.BeginPickerPanel(ImmediateSession, DomNativeControlPolicy.TreeSelectPopupId(treePopup),
                treePopup.SemanticName ?? "", element.LayoutRect.Width, element.LayoutRect.Height, false,
                NativeSemantics?.GetElementId(treePopup.DropDownSearch) ?? 0);
            return new NativeControlScope(this, pickerPanel: true);
        }
        if (element is DrawingFlyout flyout && DomNativeControlPolicy.NativeToolBarPopupOwner(flyout) is { } toolBarPopup)
        {
            DomInterop.BeginPickerPanel(ImmediateSession, DomNativeControlPolicy.ComboPopupId(toolBarPopup),
                toolBarPopup.OverflowButton?.SemanticName ?? "", element.LayoutRect.Width, element.LayoutRect.Height, false, 0);
            return new NativeControlScope(this, pickerPanel: true);
        }
        if (TryBeginTagPrimary(element) is { } tagScope) return tagScope;
        if (TryBeginStandaloneFeedback(element) is { } feedbackScope) return feedbackScope;
        if (TryBeginStandaloneControl(element) is { } standaloneScope) return standaloneScope;
        if (TryBeginPopupRegion(element) is { } popupScope) return popupScope;
        if (DomNativeControlPolicy.NativeToolBarTriggerOwner(element) is { } toolBar)
        {
            var overflowId = NativeSemantics?.GetElementId(element) ?? 0;
            if (overflowId <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, overflowId, ((DrawingButton)element).SemanticName ?? "", element.IsInputEnabled,
                element.LayoutRect.Width, element.LayoutRect.Height, "button", toolBar.IsOverflowOpen ? "true" : "false",
                false, DomNativeControlPolicy.ComboPopupId(toolBar), "toolbar-overflow", false);
            return new NativeControlScope(this);
        }
        if (DomNativeControlPolicy.NativeTreeSelectTriggerOwner(element) is { } treeSelect)
        {
            var triggerId = NativeSemantics?.GetElementId(treeSelect) ?? 0;
            if (triggerId <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, triggerId, treeSelect.SemanticName ?? "", treeSelect.IsSemanticEnabled && element.IsInputEnabled,
                element.LayoutRect.Width, element.LayoutRect.Height, "combobox", treeSelect.IsDropDownOpen ? "true" : "false",
                false, DomNativeControlPolicy.TreeSelectPopupId(treeSelect), "tree-select", false);
            return new NativeControlScope(this);
        }
        if (DomNativeControlPolicy.NativePickerPanelOwner(element) is { } pickerPanel)
        {
            DomInterop.BeginPickerPanel(ImmediateSession, DomNativeControlPolicy.ComboPopupId(pickerPanel),
                pickerPanel.SemanticName ?? "", element.LayoutRect.Width, element.LayoutRect.Height, element.IsFocused ||
                    pickerPanel is DrawingColorPicker colorPanel && (colorPanel.Editor.IsFocused || colorPanel.Editor.TemplateNameScope?.Find<DrawingColorSpectrum>("PART_Spectrum")?.IsFocused == true), 0);
            return new NativeControlScope(this, pickerPanel: true);
        }
        if (DomNativeControlPolicy.NativeColorTriggerOwner(element) is { } colorOwner)
        {
            var triggerId = NativeSemantics?.GetElementId(element) ?? 0;
            if (triggerId <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, triggerId, ((IDrawingSemanticElement)element).SemanticName ?? "",
                element.IsInputEnabled, element.LayoutRect.Width, element.LayoutRect.Height, "button", colorOwner.IsDropDownOpen ? "true" : "false",
                false, DomNativeControlPolicy.ComboPopupId(colorOwner), "color-picker", false);
            return new NativeControlScope(this);
        }
        // The actual template trigger is the native button; never wrap it in a
        // second interactive picker or nest its Popup editors inside a button.
        if (element is DrawingColorPicker) return null;
        if (DomNativeControlPolicy.NativeExpanderHeaderOwner(element) is { } expander)
        {
            var ownerId = NativeSemantics?.GetElementId(expander) ?? 0;
            if (ownerId <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, ownerId, expander.SemanticName ?? "", expander.IsSemanticEnabled,
                element.LayoutRect.Width, element.LayoutRect.Height, "expander", expander.IsExpanded ? "true" : "false", false, 0, "select", false);
            return new NativeControlScope(this);
        }
        if (DomNativeControlPolicy.NativeExpanderPanelOwner(element) is { } disclosureOwner)
        {
            var ownerId = NativeSemantics?.GetElementId(disclosureOwner) ?? 0;
            if (ownerId <= 0) return null;
            DomInterop.BeginExpanderPanel(ImmediateSession, ownerId, element.LayoutRect.Width, element.LayoutRect.Height);
            return new NativeControlScope(this, expanderPanel: true);
        }
        if (DomNativeControlPolicy.NativeTabPanelOwner(element) is { } panelOwner)
        {
            var ownerId = NativeSemantics?.GetElementId(panelOwner) ?? 0;
            if (ownerId <= 0) return null;
            DomInterop.BeginTabPanel(ImmediateSession, ownerId, element.LayoutRect.Width, element.LayoutRect.Height);
            return new NativeControlScope(this, panel: true);
        }
        if (DomNativeControlPolicy.NativeTabStripOwner(element) is { } tabOwner)
        {
            var ownerId = NativeSemantics?.GetElementId(tabOwner) ?? 0;
            if (ownerId <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, ownerId, tabOwner.SemanticName ?? "", tabOwner.IsSemanticEnabled,
                element.LayoutRect.Width, element.LayoutRect.Height, "tablist", "false", tabOwner.TabStripPlacement is Dock.Left or Dock.Right, 0, "select", false);
            return new NativeControlScope(this);
        }
        if (DomNativeControlPolicy.NativeSegmentedOwner(element) is { } segmented)
        {
            var ownerId = NativeSemantics?.GetElementId(segmented) ?? 0;
            if (ownerId <= 0) return null;
            DomInterop.BeginNativeControl(ImmediateSession, ownerId, segmented.SemanticName ?? "", segmented.IsSemanticEnabled,
                element.LayoutRect.Width, element.LayoutRect.Height, "radiogroup", "false", false, 0, "select", false);
            return new NativeControlScope(this);
        }
        if (InteractiveTemplateLayoutEnabled && element is DrawingStack stack &&
            TryBeginPageStack(stack) is { } childLayout) return childLayout;
        if (InteractiveTemplateLayoutEnabled && element is DrawingGrid grid &&
            TryBeginPageGrid(grid) is { } gridLayout) return gridLayout;
        if (InteractiveTemplateLayoutEnabled && element is DrawingPanel regions && regions is DrawingDockPanel or DrawingRelativePanel &&
            TryBeginPageRegions(regions) is { } regionLayout) return regionLayout;
        if (InteractiveTemplateLayoutEnabled && element is DrawingWrapPanel wrap &&
            TryBeginPageWrap(wrap) is { } wrapLayout) return wrapLayout;
        if (element is DrawingCalendarPresenter calendarGrid && TryBeginCalendarGrid(calendarGrid) is { } calendarLayout)
            return calendarLayout;
        if (InteractiveTemplateLayoutEnabled && element is DrawingUniformGrid uniform &&
            TryBeginPageUniformGrid(uniform) is { } uniformLayout) return uniformLayout;
        if (InteractiveTemplateLayoutEnabled && element is DrawingCanvas canvas &&
            TryBeginPageCanvas(canvas) is { } canvasLayout) return canvasLayout;
        if (InteractiveTemplateLayoutEnabled && element is DrawingPanel tableLane &&
            TryBeginTableTracks(tableLane) is { } tableTracks) return tableTracks;
        var editorInsets = Thickness.Zero;
        var nativeEditor = element is DrawingTextBox box && DomPresentation.CanPresentEditor(box) ? box
            : NativeScrollEnabled && element is DrawingTextBoxPresenter &&
                DomPresentation.NativeEditor(element, true, out editorInsets) is { ScrollViewer: not null } hostedEditor ? hostedEditor : null;
        if (nativeEditor is not null)
        {
            var editorId = NativeSemantics?.GetElementId(nativeEditor) ?? 0;
            if (editorId <= 0) return null;
            var rich = nativeEditor.RichText is not null;
            if (!rich) editorInsets = Thickness.Zero;
            // The browser must see the same visible viewport when it reveals a rich caret.
            DomInterop.BeginNativeEditor(ImmediateSession, editorId,
                element.LayoutRect.Width - editorInsets.Left - editorInsets.Right,
                element.LayoutRect.Height - editorInsets.Top - editorInsets.Bottom, rich, editorInsets.Left, editorInsets.Top);
            return new NativeControlScope(this, editor: true);
        }
        if (NativeScrollEnabled && AxisScrolls?.Present(element, ImmediateSession, NativeSemantics) == true)
            return new NativeScrollScope(this, null);
        if (NativeScrollEnabled && DomNativeControlPolicy.NativeScrollOwner(element) is { } scroll)
        {
            var scrollId = NativeSemantics?.GetElementId(scroll) ?? 0;
            if (scrollId <= 0) return null;
            var ownsInput = DomNativeControlPolicy.NativeScrollOwnsInput(element, out var completeContent);
            var buffer = ownsInput && completeContent ? Math.Min(512, element.LayoutRect.Height) : 0;
            DomInterop.BeginNativeScroll(ImmediateSession, scrollId, element.LayoutRect.Width, element.LayoutRect.Height,
                scroll.ExtentHeight, scroll.VerticalOffset, ownsInput, buffer, DomNativeControlPolicy.NativeListBoxOwner(scroll) is not null,
                DomNativeControlPolicy.NativeTreeScrollOwner(scroll) is not null);
            if (buffer > 0) _bufferedContentDepth++;
            return new NativeScrollScope(this, buffer > 0 ? new Rect(0, -buffer, element.LayoutRect.Width, element.LayoutRect.Height + buffer * 2) : null);
        }
        DrawingControl? selectionOwner = null;
        var interactiveRow = false;
        if (element is DrawingListBoxItem or DrawingTreeViewRow)
            selectionOwner = DomNativeControlPolicy.NativeStandaloneSelectionRow(element, out interactiveRow);
        if (selectionOwner is null && !DomNativeControlPolicy.IsSupported(element)) return null;
        var id = NativeSemantics?.GetElementId(element) ?? 0;
        if (id <= 0) return null;
        var control = (IDrawingSemanticElement)element;
        if (element is DrawingMenuItem menuItem) return BeginMenuItem(menuItem, id);
        var kind = element is DrawingToolBar ? "toolbar" : element is DrawingPagination or DrawingBreadcrumb ? "navigation" :
            element is DrawingCarousel ? "carousel" : element is DrawingCarouselDot ? "carousel-dot" :
            element is DrawingGridSplitter ? "splitter" :
            element is DrawingPaginationPageButton ? "pagebutton" : element is DrawingStepsItem ? "step" :
            element is DrawingColorSpectrum ? "color-spectrum" : element is DrawingHyperlinkButton ? "link" :
            element is DrawingProgressBar ? "progressbar" :
            element is DrawingTag tag ? DomNativeControlPolicy.MultiTagOwner(tag) is null ? "tag" : "token" :
            element is DrawingListBoxItem option && control.SemanticRole == DrawingSemanticRole.ListItem
            ? option.IsSelected ? "active-option" : "option" : element.GetType() == typeof(DrawingSwitch) ? "switch" : element.GetType() == typeof(DrawingRepeatButton) ? "repeatbutton" : control.SemanticRole switch
        {
            DrawingSemanticRole.DataGrid => "grid", DrawingSemanticRole.TreeGrid => "treegrid",
            DrawingSemanticRole.Row => "row", DrawingSemanticRole.Cell => "gridcell", DrawingSemanticRole.ColumnHeader => "columnheader",
            DrawingSemanticRole.ToggleButton => "togglebutton", DrawingSemanticRole.CheckBox => "checkbox", DrawingSemanticRole.RadioButton => "radio",
            DrawingSemanticRole.List when element is DrawingRadioGroup => "radiogroup",
            DrawingSemanticRole.Slider => "slider", DrawingSemanticRole.SpinButton => "spinbutton",
            DrawingSemanticRole.ComboBox => "combobox", DrawingSemanticRole.List => "listbox",
            DrawingSemanticRole.Tab => "tablist", DrawingSemanticRole.TabItem => "tab",
            DrawingSemanticRole.Tree => "tree", DrawingSemanticRole.TreeItem => "treeitem", _ => "button"
        };
        var check = element is DrawingPaginationPageButton page ? page.IsCurrent : element is DrawingCarouselDot dot ? dot.IsCurrent :
            element is DrawingStepsItem step ? step.IsCurrent : (control as IDrawingSemanticToggleElement)?.SemanticIsChecked;
        var name = (element is DrawingElement drawing ? DrawingAutomation.GetName(drawing) : null) ?? control.SemanticName;
        DomInterop.BeginNativeControl(ImmediateSession, id, name ?? "", control.IsSemanticEnabled && element.IsInputEnabled,
            element.LayoutRect.Width, element.LayoutRect.Height, kind, check is null ? "mixed" : check == true ? "true" : "false",
            element is DrawingSlider { Orientation: Orientation.Vertical } or DrawingToolBar { Orientation: Orientation.Vertical } or
                DrawingGridSplitter { ResizesColumns: true } ||
                element is DrawingSteps steps && steps.TemplateNameScope?.Find<DrawingStepsPresenter>("PART_ItemsPresenter") is { EffectiveOrientation: Orientation.Vertical },
            DomNativeControlPolicy.ComboPopupId(element),
            element is DrawingPickerBase picker ? picker is DrawingTimePicker ? "time-picker" : picker is DrawingDateRangePicker ? "date-range-picker" : "date-picker" :
            element is DrawingSteps ? "steps" :
            element is DrawingListBox { Scroll: DrawingScrollViewer { Items.IsHorizontal: true } } ? "horizontal-list" :
            element is DrawingMultiSelect multi ? multi.IsSearchEnabled ? "multiple-search" : "multiple-select" :
            element is DrawingAutoCompleteBox auto ? auto.IsTextCompletionEnabled ? "autocomplete-inline" : "autocomplete" :
            element is DrawingComboBox combo ? combo.IsSearchEnabled ? "search" : combo.IsEditable ? "editable" : "select" : "select",
            element is DrawingSwitch { IsLoading: true } or DrawingComboBox { IsSearching: true },
            selectionOwner is null ? 0 : NativeSemantics?.GetElementId(selectionOwner) ?? 0, interactiveRow,
            element is DrawingTreeViewRow { Row: { } treeRow } ? treeRow.Index : (element as DrawingListBoxItem)?.SemanticItemIndex ?? -1,
            element is DrawingTreeView tree ? tree.VisibleItemCount : element is DrawingListBox list ? list.SemanticItemCount : -1);
        return new NativeControlScope(this);
    }
    private sealed class NativeScrollScope(WasmDrawingSession owner, Rect? paintBounds) : IDrawingNativeViewportPresentationScope
    {
        public Rect? ContentPaintBounds => paintBounds;
        private WasmDrawingSession? _owner = owner;
        public void Dispose()
        {
            var session = _owner; _owner = null;
            if (session is null) return;
            try { session.CheckAccess(); DomInterop.EndNativeScroll(session.ImmediateSession); }
            finally { if (paintBounds is not null) session._bufferedContentDepth--; }
        }
    }
    private sealed class NativeControlScope(WasmDrawingSession owner, bool editor = false, bool panel = false, bool expanderPanel = false, bool pickerPanel = false) : IDisposable
    {
        private WasmDrawingSession? _owner = owner;
        public void Dispose()
        {
            var session = _owner; _owner = null;
            if (session is null) return;
            session.CheckAccess();
            if (pickerPanel) DomInterop.EndPickerPanel(session.ImmediateSession);
            else if (expanderPanel) DomInterop.EndExpanderPanel(session.ImmediateSession);
            else if (panel) DomInterop.EndTabPanel(session.ImmediateSession);
            else if (editor) DomInterop.EndNativeEditor(session.ImmediateSession);
            else DomInterop.EndNativeControl(session.ImmediateSession);
        }
    }
    public bool TryPresentText(IDrawingElement part, IDrawingTextBoxPresentationFrame frame)
    {
        if (DomPresentation.NativeEditor(part, NativeScrollEnabled, out _) is not { } editor) return false;
        if (editor.RichText is { } document && NativeSemantics is { } semantics && frame.Foreground is SolidColorBrush brush)
        {
            var scale = editor.SystemTextScale;
            for (var index = 0; index < document.Runs.Count; index++)
            {
                var run = document.Runs[index];
                if (run.InlineObject is not { } ink) continue;
                DomInterop.BeginRichInline(ImmediateSession, semantics.GetElementId(editor), index);
                try
                {
                    using var state = Save();
                    if (scale != 1) ConcatTransform(DrawingTransform.Scaling(scale, scale));
                    ink.Draw(this, Point.Zero, run.Style.Color ?? brush.Color);
                }
                finally { DomInterop.EndRichInline(ImmediateSession); }
            }
        }
        NativeEditors?.Add(editor);
        return true;
    }
    public void Abort()
    {
        CheckThread(); if (_disposed) return; _disposed = true;
        DrawingSessionCleanup.Run(() => DomInterop.Abort(_session), () => AxisScrolls?.Reset(), _commands.Dispose, _session.Dispose, _onDisposed);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginRichInline", WasmDrawingInterop.Module)]
    internal static partial void BeginRichInline(JSObject session, int id, int runIndex);
    [JSImport("endRichInline", WasmDrawingInterop.Module)]
    internal static partial void EndRichInline(JSObject session);
    [JSImport("beginPickerPanel", WasmDrawingInterop.Module)]
    internal static partial void BeginPickerPanel(JSObject session, int popupId, string name, double width, double height, bool focused, int searchId);
    [JSImport("endPickerPanel", WasmDrawingInterop.Module)]
    internal static partial void EndPickerPanel(JSObject session);
    [JSImport("beginExpanderPanel", WasmDrawingInterop.Module)]
    internal static partial void BeginExpanderPanel(JSObject session, int ownerId, double width, double height);
    [JSImport("endExpanderPanel", WasmDrawingInterop.Module)]
    internal static partial void EndExpanderPanel(JSObject session);
    [JSImport("beginTabPanel", WasmDrawingInterop.Module)]
    internal static partial void BeginTabPanel(JSObject session, int ownerId, double width, double height);
    [JSImport("endTabPanel", WasmDrawingInterop.Module)]
    internal static partial void EndTabPanel(JSObject session);
    [JSImport("attachRenderBridge", WasmDrawingInterop.Module)]
    internal static partial void AttachRenderBridge(JSObject state);
    [JSImport("attachEditorScroll", WasmDrawingInterop.Module)]
    internal static partial void AttachEditorScroll(JSObject state,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number, JSType.Number, JSType.Boolean>>] Func<int, double, double, bool> submit);
    [JSImport("beginNativeEditor", WasmDrawingInterop.Module)]
    internal static partial void BeginNativeEditor(JSObject session, int id, double width, double height, bool rich, double left, double top);
    [JSImport("endNativeEditor", WasmDrawingInterop.Module)]
    internal static partial void EndNativeEditor(JSObject session);
    [JSImport("beginNativeScroll", WasmDrawingInterop.Module)]
    internal static partial void BeginNativeScroll(JSObject session, int id, double width, double height, double extent, double offset, bool ownsInput, double paintBuffer, bool listBox, bool tree);
    [JSImport("endNativeScroll", WasmDrawingInterop.Module)]
    internal static partial void EndNativeScroll(JSObject session);
    [JSImport("beginNativeControl", WasmDrawingInterop.Module)]
    internal static partial void BeginNativeControl(JSObject session, int id, string name, bool enabled, double width, double height,
        string kind, string check, bool vertical, int popupId, string comboMode, bool busy, int rowOwner = 0, bool interactiveRow = false,
        int selectionIndex = -1, int selectionCount = -1);
    [JSImport("endNativeControl", WasmDrawingInterop.Module)]
    internal static partial void EndNativeControl(JSObject session);
    [JSImport("syncEditors", WasmDrawingInterop.Module)]
    internal static partial void SyncEditors(JSObject state, string rows, string errors);
    [JSImport("abort", WasmDrawingInterop.Module)]
    internal static partial void Abort(JSObject session);
    [JSImport("disposeHost", WasmDrawingInterop.Module)]
    internal static partial void DisposeHost(JSObject element);
}
