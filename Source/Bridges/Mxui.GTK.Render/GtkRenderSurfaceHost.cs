using TextLayout = MicroSugar.Mxui.Rendering.TextLayout;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Rendering;

using Atk = MicroSugar.Mxui.GTK.Native.Atk;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

/// <summary>GTK3 DrawingArea host. Construct after Gtk.Application.Init on the UI-loop thread.
/// Drawing is paced by one-shot widget frame-clock ticks and native draw signals.</summary>
public sealed partial class GtkRenderSurfaceHost : global::MicroSugar.Mxui.Typography.IFontCoverageSource, ITextLayoutProvider, IRenderSurfaceHost, IRenderSurface, IRenderSurfaceFailureFeature, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceDamageHost, IRenderSurfaceRegionDamageFeature, IRenderSurfaceExposeHost, IGtkCairoFeature, IDrawingSurfaceFeature, IRenderSurfacePreRealizeTextLayoutFeature, IRenderSurfaceCursorFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceFrameClockFeature, IRenderSurfaceRasterFrameFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => GtkDrawingSession.DetachedCoverage;

    public string FrameClock => "GTK widget frame clock";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    private sealed class SemanticAccessible : Atk.Object
    {
        // ATK can retain the native peer across reparenting. The peer must
        // not extend the lifetime of the drawing surface or its scene.
        private readonly WeakReference<GtkRenderSurfaceHost> _owner;
        public SemanticAccessible(GtkRenderSurfaceHost owner) : base(true)
        { _owner = new(owner); Role = Atk.Role.Panel; Native.Abi.gtk_accessible_set_widget(Handle, owner._area.Handle); }
        protected override int OnGetNChildren()
            => _owner.TryGetTarget(out var owner) ? owner._semantics.Snapshot().Count(node => node.ParentId == 0) : 0;
        protected override Atk.Object OnRefChild(int index)
        {
            if (!_owner.TryGetTarget(out var owner)) return null!;
            var nodes = owner._semantics.Snapshot().Where(node => node.ParentId == 0).ToArray();
            if (index < 0 || index >= nodes.Length) return null!;
            return owner.GetSemanticNode(nodes[index]);
        }
        public void NotifyAdded(uint index, Atk.Object child)
            => Native.AccessibleSignals.TryEmit(Handle, "children-changed::add", index, child.Handle);
        public void NotifyRemoved(uint index, Atk.Object child)
            => Native.AccessibleSignals.TryEmit(Handle, "children-changed::remove", index, child.Handle);
    }
    // GtkSharp's consumer interfaces alone did not register native GInterfaces.
    // The Implementor interfaces install the ATK vtables and their signals.
    private class SemanticNodeAccessible : Atk.Object, Atk.IAction, Atk.IComponent
    {
        private readonly GtkRenderSurfaceHost _owner;
        private readonly int _id;
        public SemanticNodeAccessible(GtkRenderSurfaceHost owner, int id)
        { _owner = owner; _id = id; Role = Atk.Role.PushButton; }
        protected override int OnGetNChildren() => _owner._semantics.GetChildCount(_id);
        protected override Atk.Object OnRefChild(int index)
        {
            var id=_owner._semantics.GetChild(_id,index);
            return id>0 && _owner._semantics.TryGetNode(id,out var child) ? _owner.GetSemanticNode(child) : null!;
        }
        public virtual int NActions => !_owner._semantics.TryGetNode(_id, out var node) ? 0 :
            node.Role == DrawingSemanticRole.ScrollViewer ? 2 :
            node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded ? node.SelectionOwnerId > 0 ? 2 : 1 :
            node.Role is DrawingSemanticRole.Button or DrawingSemanticRole.TextBox or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Expander || node.IsCheckable || node.SelectionOwnerId > 0 ? 1 : 0;
        public bool DoAction(int i)
        {
            if (i < 0 || i >= NActions || !_owner._semantics.TryGetNode(_id, out var node)) return false;
            if (node.Role == DrawingSemanticRole.ScrollViewer) return _owner._semantics.Scroll(_id, DrawingSemanticScrollAmount.None, i == 0 ? DrawingSemanticScrollAmount.LargeDecrement : DrawingSemanticScrollAmount.LargeIncrement);
            if (node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded &&
                (node.SelectionOwnerId == 0 || i == 1)) return _owner._semantics.SetExpanded(_id, node.ExpansionState != DrawingSemanticExpansionState.Expanded);
            return node.Role == DrawingSemanticRole.TextBox ? _owner._semantics.Focus(_id) : _owner._semantics.Invoke(_id);
        }
        public string GetName(int i) => i < 0 || i >= NActions || !_owner._semantics.TryGetNode(_id, out var node) ? string.Empty :
            node.Role == DrawingSemanticRole.ScrollViewer ? i == 0 ? "scroll-backward" : "scroll-forward" :
            node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded && (node.SelectionOwnerId == 0 || i == 1)
                ? node.ExpansionState == DrawingSemanticExpansionState.Expanded ? "collapse" : "expand" : node.SelectionOwnerId > 0 ? "select" : node.Role == DrawingSemanticRole.TextBox ? "focus" : "click";
        public string GetDescription(int i) => string.Empty;
        public string GetKeybinding(int i) => string.Empty;
        public string GetLocalizedName(int i) => GetName(i);
        public bool SetDescription(int i, string description) => false;
        public void NotifyRangeChanged(DrawingSemanticRangeState? range)
        {
            if (range is { } current) Native.AccessibleSignals.TryEmit(Handle, "value-changed", new object[] {
                current.HasValue && !current.IsIndeterminate ? current.Value : double.NaN, string.Empty });
        }
        public double Alpha => 1;
        public Atk.Layer Layer => Atk.Layer.Widget;
        public int MdiZorder => 0;
        public void GetExtents(out int x, out int y, out int width, out int height, Atk.CoordType coords)
        {
            x = y = width = height = 0;
            if (!_owner._semantics.TryGetNode(_id, out var node)) return;
            if (!_owner.TrySemanticCoordinates(node.Bounds, coords, out var rectangle)) return;
            x = rectangle.X; y = rectangle.Y;
            width = rectangle.Width; height = rectangle.Height;
        }
        public void GetPosition(out int x, out int y, Atk.CoordType coords)
        { GetExtents(out x, out y, out _, out _, coords); }
        public void GetSize(out int width, out int height)
        { GetExtents(out _, out _, out width, out height, Atk.CoordType.Window); }
        public bool Contains(int x, int y, Atk.CoordType coords)
        {
            GetExtents(out var left, out var top, out var width, out var height, coords);
            return x >= left && y >= top && x < left + width && y < top + height;
        }
        public bool GrabFocus() => _owner._semantics.Focus(_id);
        public Atk.Object? RefAccessibleAtPoint(int x, int y, Atk.CoordType coords)
            => Contains(x, y, coords) ? this : null;
        public bool SetExtents(int x, int y, int width, int height, Atk.CoordType coords) => false;
        public bool SetPosition(int x, int y, Atk.CoordType coords) => false;
        public bool SetSize(int width, int height) => false;
        protected override Atk.StateSet OnRefStateSet()
        {
            var states = base.OnRefStateSet();
            if (_owner._semantics.TryGetNode(_id, out var node))
            {
                if (node.IsEnabled) states.AddState(Atk.StateType.Enabled);
                else states.RemoveState(Atk.StateType.Enabled);
                if (node.IsFocused) states.AddState(Atk.StateType.Focused);
                else states.RemoveState(Atk.StateType.Focused);
                if ((node.TableId > 0 && node.RowIndex >= 0 || node.SelectionOwnerId > 0)) states.AddState(Atk.StateType.Selectable);
                if (node.CanSelectMultiple) states.AddState(Atk.StateType.Multiselectable);
                if (node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded) states.AddState(Atk.StateType.Expandable);
                if (node.ExpansionState == DrawingSemanticExpansionState.Expanded) states.AddState(Atk.StateType.Expanded);
                if (node.RangeState is { IsReadOnly: true }) states.AddState(Atk.StateType.ReadOnly);
                if (node.ValueState is { } scalar) {
                    if (scalar.IsReadOnly) { states.AddState(Atk.StateType.ReadOnly); states.RemoveState(Atk.StateType.Editable); }
                    else { states.AddState(Atk.StateType.Editable); states.RemoveState(Atk.StateType.ReadOnly); }
                }
                if (node.RangeState is { IsIndeterminate: true }) states.AddState(Atk.StateType.Indeterminate);
                if (node.IsSelected) states.AddState(Atk.StateType.Selected); else states.RemoveState(Atk.StateType.Selected);
                if (node.Role == DrawingSemanticRole.TextBox &&
                    _owner._semantics.TryGetTextState(_id, out var text))
                {
                    var multiline = text.AcceptsReturn || text.Text.IndexOfAny(['\r', '\n']) >= 0;
                    if (multiline)
                    { states.AddState(Atk.StateType.MultiLine); states.RemoveState(Atk.StateType.SingleLine); }
                    else
                    { states.AddState(Atk.StateType.SingleLine); states.RemoveState(Atk.StateType.MultiLine); }
                    if (text.IsReadOnly)
                    { states.AddState(Atk.StateType.ReadOnly); states.RemoveState(Atk.StateType.Editable); }
                    else
                    { states.AddState(Atk.StateType.Editable); states.RemoveState(Atk.StateType.ReadOnly); }
                }
            }
            return states;
        }
    }
    private class SemanticTextAccessible : SemanticNodeAccessible, Atk.IText, Atk.IEditableText
    {
        private readonly GtkRenderSurfaceHost _owner;
        private readonly int _id;
        private DrawingSemanticTextState? _lastState;
        public SemanticTextAccessible(GtkRenderSurfaceHost owner, int id) : base(owner, id)
        { _owner = owner; _id = id; }
        private bool State(out DrawingSemanticTextState state)
        {
            if (_owner._semantics.TryGetValueState(_id, out var scalar))
            { state = new(scalar.Value, default, 0, scalar.IsReadOnly); return true; }
            return _owner._semantics.TryGetTextState(_id, out state);
        }
        public void RefreshText()
        {
            if (!State(out var current)) return;
            var previous = _lastState;
            _lastState = current;
            if (previous is { } old)
            {
                if (old.Text != current.Text)
                {
                    var (start, removed, inserted) = ChangedScalars(old.Text, current.Text);
                    if (removed.Length != 0)
                    {
                        var length = TextScalarOffsets.Count(removed);
                        if (!Native.AccessibleSignals.TryEmit(Handle, "text-remove", start, length, removed))
                            Native.AccessibleSignals.TryEmit(Handle, "text-changed::delete", new object[] { start, length });
                    }
                    if (inserted.Length != 0)
                    {
                        var length = TextScalarOffsets.Count(inserted);
                        if (!Native.AccessibleSignals.TryEmit(Handle, "text-insert", start, length, inserted))
                            Native.AccessibleSignals.TryEmit(Handle, "text-changed::insert", new object[] { start, length });
                    }
                    Native.AccessibleSignals.TryEmit(Handle, "visible-data-changed");
                }
                if (old.Selection != current.Selection ||
                    old.Text != current.Text && (old.Selection.Length != 0 || current.Selection.Length != 0))
                    Native.AccessibleSignals.TryEmit(Handle, "text-selection-changed", Array.Empty<object>());
                if (old.Caret != current.Caret)
                    Native.AccessibleSignals.TryEmit(Handle, "text-caret-moved", new object[] {
                        TextScalarOffsets.FromUtf16(current.Text, current.Caret) });
            }
        }
        private static bool Range(string text, int start, int end, out int utf16Start, out int utf16End)
        {
            utf16Start = utf16End = 0;
            var count = TextScalarOffsets.Count(text);
            if (start < 0 || end < start || end > count) return false;
            utf16Start = TextScalarOffsets.ToUtf16(text, start);
            utf16End = TextScalarOffsets.ToUtf16(text, end);
            return true;
        }
        public int CharacterCount => State(out var state) ? TextScalarOffsets.Count(state.Text) : 0;
        public int CaretOffset => State(out var state)
            ? TextScalarOffsets.FromUtf16(state.Text, state.Caret) : 0;
        public int NSelections => State(out var state) && state.Selection.Length > 0 ? 1 : 0;
        public string GetText(int startOffset, int endOffset)
        {
            if (!State(out var state)) return string.Empty;
            if (endOffset == -1) endOffset = TextScalarOffsets.Count(state.Text);
            return Range(state.Text, startOffset, endOffset, out var start, out var end)
                ? state.Text.Substring(start, end - start) : string.Empty;
        }
        private string UnitAt(int offset, Atk.TextGranularity granularity, out int start, out int end)
        {
            start = end = 0;
            if (!State(out var state)) return string.Empty;
            var text = state.Text;
            var count = TextScalarOffsets.Count(text);
            if (offset < 0 || offset > count) return string.Empty;
            if (offset == count) { start = end = count; return string.Empty; }
            if (granularity is Atk.TextGranularity.Line or Atk.TextGranularity.Paragraph)
            {
                var starts = granularity == Atk.TextGranularity.Line &&
                    _owner._semantics.TryGetTextGeometry(_id, out var geometry)
                    ? geometry.LineStarts : DrawingSemanticTextGeometry.GetParagraphStarts(text);
                var utf16 = TextScalarOffsets.ToUtf16(text, offset);
                var line = 0;
                while (line + 1 < starts.Count && starts[line + 1] <= utf16) line++;
                start = TextScalarOffsets.FromUtf16(text, starts[line]);
                end = TextScalarOffsets.FromUtf16(text, line + 1 < starts.Count ? starts[line + 1] : text.Length);
                return GetText(start, end);
            }
            if (granularity == Atk.TextGranularity.Sentence)
            { start = 0; end = count; return text; }
            start = offset; end = offset + 1;
            if (granularity == Atk.TextGranularity.Word)
            {
                bool IsWord(int scalar)
                {
                    var index = TextScalarOffsets.ToUtf16(text, scalar);
                    return index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_');
                }
                var word = IsWord(offset);
                while (start > 0 && IsWord(start - 1) == word) start--;
                while (end < count && IsWord(end) == word) end++;
            }
            return GetText(start, end);
        }
        public string GetStringAtOffset(int offset, Atk.TextGranularity granularity,
            out int startOffset, out int endOffset)
            => UnitAt(offset, granularity, out startOffset, out endOffset);
        private static Atk.TextGranularity Granularity(Atk.TextBoundary boundary) => boundary switch
        {
            Atk.TextBoundary.Char => Atk.TextGranularity.Char,
            Atk.TextBoundary.WordStart or Atk.TextBoundary.WordEnd => Atk.TextGranularity.Word,
            Atk.TextBoundary.SentenceStart or Atk.TextBoundary.SentenceEnd => Atk.TextGranularity.Sentence,
            _ => Atk.TextGranularity.Line
        };
        public string GetTextAtOffset(int offset, Atk.TextBoundary boundary,
            out int startOffset, out int endOffset)
            => UnitAt(offset, Granularity(boundary), out startOffset, out endOffset);
        public string GetTextBeforeOffset(int offset, Atk.TextBoundary boundary,
            out int startOffset, out int endOffset)
        {
            UnitAt(offset, Granularity(boundary), out var start, out _);
            if (start == 0) { startOffset = endOffset = 0; return string.Empty; }
            return UnitAt(start - 1, Granularity(boundary), out startOffset, out endOffset);
        }
        public string GetTextAfterOffset(int offset, Atk.TextBoundary boundary,
            out int startOffset, out int endOffset)
        {
            UnitAt(offset, Granularity(boundary), out _, out var end);
            return UnitAt(end, Granularity(boundary), out startOffset, out endOffset);
        }
        public string GetSelection(int selectionNum, out int startOffset, out int endOffset)
        {
            startOffset = endOffset = 0;
            if (selectionNum != 0 || !State(out var state) || state.Selection.Length == 0) return string.Empty;
            startOffset = TextScalarOffsets.FromUtf16(state.Text, state.Selection.Start);
            endOffset = TextScalarOffsets.FromUtf16(state.Text, state.Selection.End);
            return state.Text.Substring(state.Selection.Start, state.Selection.Length);
        }
        public bool AddSelection(int startOffset, int endOffset)
        {
            if (NSelections != 0 || !State(out var state) ||
                !Range(state.Text, startOffset, endOffset, out var start, out var end)) return false;
            return _owner._semantics.SetSelection(_id, start, end);
        }
        public bool SetSelection(int selectionNum, int startOffset, int endOffset)
        {
            if (selectionNum != 0 || !State(out var state) ||
                !Range(state.Text, startOffset, endOffset, out var start, out var end)) return false;
            return _owner._semantics.SetSelection(_id, start, end);
        }
        public bool RemoveSelection(int selectionNum)
            => selectionNum == 0 && State(out var state) && state.Selection.Length > 0 &&
                _owner._semantics.SetSelection(_id, state.Caret, state.Caret);
        public bool SetCaretOffset(int offset)
            => State(out var state) && offset >= 0 && offset <= TextScalarOffsets.Count(state.Text) &&
                _owner._semantics.SetSelection(_id, TextScalarOffsets.ToUtf16(state.Text, offset),
                    TextScalarOffsets.ToUtf16(state.Text, offset));
        private bool TryGeometry(out DrawingSemanticTextState state,
            out DrawingSemanticTextGeometry geometry)
        {
            geometry = null!;
            return State(out state) && _owner._semantics.TryGetTextGeometry(_id, out geometry);
        }
        private static Atk.TextRectangle UnavailableRectangle()
            => new() { X = -1, Y = -1, Width = -1, Height = -1 };
        private bool TryRangeRectangle(string text, DrawingSemanticTextGeometry geometry,
            int startOffset, int endOffset, Atk.CoordType coords, out Atk.TextRectangle result)
        {
            result = UnavailableRectangle();
            if (!Range(text, startOffset, endOffset, out var start, out var end) || start == end)
                return false;
            var found = false;
            var left = int.MaxValue; var top = int.MaxValue;
            var right = int.MinValue; var bottom = int.MinValue;
            foreach (var local in geometry.GetVisibleRangeBounds(start, end - start))
            {
                if (!_owner._semantics.TryMapTextBounds(_id, local, out var mapped) ||
                    !_owner.TrySemanticCoordinates(mapped, coords, out var rectangle)) continue;
                found = true;
                left = Math.Min(left, rectangle.X); top = Math.Min(top, rectangle.Y);
                right = Math.Max(right, rectangle.X + rectangle.Width);
                bottom = Math.Max(bottom, rectangle.Y + rectangle.Height);
            }
            if (!found) return false;
            result = new Atk.TextRectangle { X = left, Y = top,
                Width = right - left, Height = bottom - top };
            return true;
        }
        // Geometry exists only after a valid measured draw; never substitute the whole editor bounds.
        public void GetCharacterExtents(int offset, out int x, out int y, out int width,
            out int height, Atk.CoordType coords)
        {
            var bounds = TryGeometry(out var state, out var geometry) &&
                TryRangeRectangle(state.Text, geometry, offset, offset + 1, coords, out var measured)
                ? measured : UnavailableRectangle();
            x = bounds.X; y = bounds.Y; width = bounds.Width; height = bounds.Height;
        }
        public int GetOffsetAtPoint(int x, int y, Atk.CoordType coords)
        {
            if (!TryGeometry(out var state, out var geometry) ||
                !_owner._semantics.TryGetNode(_id, out var node) ||
                !_owner.TrySemanticCoordinates(node.Bounds, coords, out var editor) ||
                x < editor.X || y < editor.Y ||
                x >= editor.X + editor.Width || y >= editor.Y + editor.Height) return -1;
            var nearest = -1;
            var verticalDistance = double.PositiveInfinity;
            var horizontalDistance = double.PositiveInfinity;
            foreach (var offset in geometry.Boundaries)
            {
                if (!geometry.TryGetCaretBounds(offset, out var caret) ||
                    !_owner._semantics.TryMapTextBounds(_id, caret, out var mapped) ||
                    !_owner.TrySemanticCoordinates(mapped, coords, out var bounds)) continue;
                var dx = Math.Abs(bounds.X - x);
                var dy = Math.Max(0, Math.Max(bounds.Y - y, y - bounds.Y - bounds.Height));
                if (dy > verticalDistance || dy == verticalDistance && dx >= horizontalDistance) continue;
                verticalDistance = dy;
                horizontalDistance = dx;
                nearest = TextScalarOffsets.FromUtf16(state.Text, offset);
            }
            return nearest;
        }
        public Atk.TextRectangle GetRangeExtents(int startOffset, int endOffset, Atk.CoordType coords)
            => TryGeometry(out var state, out var geometry) &&
                TryRangeRectangle(state.Text, geometry, startOffset, endOffset, coords, out var bounds)
                ? bounds : UnavailableRectangle();
        public string TextContents { set { if (_owner._semantics.TryGetValueState(_id, out _)) _owner._semantics.SetValue(_id, value); else _owner._semantics.SetText(_id, value); } }
        public void InsertText(string text, ref int position)
        {
            if (text is null || !State(out var state) || position < 0 ||
                position > TextScalarOffsets.Count(state.Text)) return;
            var utf16 = TextScalarOffsets.ToUtf16(state.Text, position);
            var replacement = state.Text.Insert(utf16, text);
            if (_owner._semantics.ReplaceTextRange(_id, utf16, 0, text))
            { position += TextScalarOffsets.Count(text); _owner._semantics.SetSelection(_id,
                utf16 + text.Length, utf16 + text.Length); }
        }
        public void DeleteText(int startPos, int endPos)
        {
            if (!State(out var state) || !Range(state.Text, startPos, endPos, out var start, out var end)) return;
            if (_owner._semantics.ReplaceTextRange(_id, start, end - start, string.Empty))
                _owner._semantics.SetSelection(_id, start, start);
        }
        private bool SelectEditorRange(int startPos, int endPos, out IDrawingTextBox editor)
        {
            editor = null!;
            return State(out var state) && Range(state.Text, startPos, endPos, out var start, out var end) &&
                _owner._semantics.TryGetTextEditor(_id, out editor) && _owner._semantics.Focus(_id) &&
                _owner._semantics.SetSelection(_id, start, end);
        }
        public void CopyText(int startPos, int endPos)
        {
            if (!_owner._semantics.TryGetTextEditor(_id, out var editor)) return;
            var previous = editor.Selection;
            if (!SelectEditorRange(startPos, endPos, out editor)) return;
            try { _ = editor.CopyAsync(); }
            finally { editor.Selection = previous; }
        }
        public void CutText(int startPos, int endPos)
        { if (SelectEditorRange(startPos, endPos, out var editor)) _ = editor.CutAsync(); }
        public void PasteText(int position)
        { if (SelectEditorRange(position, position, out var editor)) _ = editor.PasteAsync(); }

    }
    private readonly DrawingSemanticBridge _semantics;
    private SemanticAccessible? _accessible;
    private readonly Dictionary<int, SemanticNodeAccessible> _semanticNodes = new();
    private readonly List<int> _visibleSemanticIds = new();
    internal static (int Start, string Removed, string Inserted) ChangedScalars(string oldText, string newText)
    {
        static int Next(string text, int index) => index +
            (char.IsHighSurrogate(text[index]) && index + 1 < text.Length &&
             char.IsLowSurrogate(text[index + 1]) ? 2 : 1);
        static int Previous(string text, int end) => end -
            (end >= 2 && char.IsHighSurrogate(text[end - 2]) &&
             char.IsLowSurrogate(text[end - 1]) ? 2 : 1);
        var prefix = 0;
        while (prefix < oldText.Length && prefix < newText.Length)
        {
            var oldNext = Next(oldText, prefix);
            var newNext = Next(newText, prefix);
            if (oldNext - prefix != newNext - prefix ||
                string.CompareOrdinal(oldText, prefix, newText, prefix, oldNext - prefix) != 0) break;
            prefix = oldNext;
        }
        var oldEnd = oldText.Length;
        var newEnd = newText.Length;
        while (oldEnd > prefix && newEnd > prefix)
        {
            var oldPrevious = Previous(oldText, oldEnd);
            var newPrevious = Previous(newText, newEnd);
            if (oldEnd - oldPrevious != newEnd - newPrevious ||
                string.CompareOrdinal(oldText, oldPrevious, newText, newPrevious,
                    oldEnd - oldPrevious) != 0) break;
            oldEnd = oldPrevious;
            newEnd = newPrevious;
        }
        return (TextScalarOffsets.Count(oldText.Substring(0, prefix)),
            oldText.Substring(prefix, oldEnd - prefix),
            newText.Substring(prefix, newEnd - prefix));
    }
    private unsafe bool TrySemanticCoordinates(Rect bounds, Atk.CoordType coords,
        out Atk.TextRectangle result)
    {
        result = default;
        var topLevel = Native.Abi.gtk_widget_get_toplevel(_area.Handle);
        if (!Native.Gtk.Allocation.Translate(_area.Handle, topLevel, 0, 0, out var widgetX, out var widgetY)) return false;
        if (coords == Atk.CoordType.Screen)
        {
            var window = Native.Abi.gtk_widget_get_window(topLevel);
            if (window == IntPtr.Zero) return false;
            int screenX = 0, screenY = 0;
            Native.Abi.gdk_window_get_origin(window, (IntPtr)(&screenX), (IntPtr)(&screenY));
            widgetX += screenX; widgetY += screenY;
        }
        var left = (int)Math.Floor(bounds.Left) + widgetX;
        var top = (int)Math.Floor(bounds.Top) + widgetY;
        var right = (int)Math.Ceiling(bounds.Right) + widgetX;
        var bottom = (int)Math.Ceiling(bounds.Bottom) + widgetY;
        result = new Atk.TextRectangle { X = left, Y = top,
            Width = Math.Max(0, right - left), Height = Math.Max(0, bottom - top) };
        return true;
    }
    private SemanticNodeAccessible GetSemanticNode(DrawingSemanticNode node)
    {
        if (!_semanticNodes.TryGetValue(node.Id, out var accessible))
            _semanticNodes.Add(node.Id, accessible = node.ValueState.HasValue && node.HasSelection ? new SemanticSelectedTextAccessible(this, node.Id) : node.ValueState.HasValue || node.Role == DrawingSemanticRole.TextBox
                ? new SemanticTextAccessible(this, node.Id) : node.RangeState.HasValue ? new SemanticRangeAccessible(this, node.Id)
                : node.HasSelection ? new SemanticSelectionAccessible(this, node.Id) : new SemanticNodeAccessible(this, node.Id));
        if (accessible is SemanticTextAccessible textAccessible) textAccessible.RefreshText();
        var known = _semanticStates.TryGetValue(node.Id, out var old);
        if (known && old.Equals(node)) return accessible;
        _semanticStates[node.Id] = node;
        if (!known || old.Name != node.Name) accessible.Name = node.Name;
        // Standard AutomationProperties: help text as the ATK description; headings and landmarks as their ATK roles.
        if (!known || !Equals(old.Automation, node.Automation)) accessible.Description = node.Automation?.HelpText ?? string.Empty;
        if (!known || old.Role != node.Role || !Equals(old.Automation, node.Automation)) accessible.Role = node.Automation is { HeadingLevel: > 0 } ? Atk.Role.Heading :
            node.Automation?.LandmarkType is not null ? Atk.Role.Landmark : node.Role switch
        {
            DrawingSemanticRole.Group => Atk.Role.Panel,
            DrawingSemanticRole.Slider => Atk.Role.Slider, DrawingSemanticRole.ScrollBar => Atk.Role.ScrollBar,
            DrawingSemanticRole.ProgressBar => Atk.Role.ProgressBar, DrawingSemanticRole.SpinButton => Atk.Role.SpinButton,
            DrawingSemanticRole.List => Atk.Role.ListBox, DrawingSemanticRole.ListItem => Atk.Role.ListItem,
            DrawingSemanticRole.ComboBox => Atk.Role.ComboBox, DrawingSemanticRole.ScrollViewer => Atk.Role.ScrollPane,
            DrawingSemanticRole.Tree => Atk.Role.Tree, DrawingSemanticRole.TreeItem => Atk.Role.TreeItem,
            DrawingSemanticRole.Tab => Atk.Role.PageTabList, DrawingSemanticRole.TabItem => Atk.Role.PageTab,
            DrawingSemanticRole.Expander => Atk.Role.Panel,
            DrawingSemanticRole.Image => Atk.Role.Image,
            DrawingSemanticRole.TextBox => Atk.Role.Entry,
            DrawingSemanticRole.CheckBox => Atk.Role.CheckBox,
            DrawingSemanticRole.RadioButton => Atk.Role.RadioButton,
            DrawingSemanticRole.ToggleButton => Atk.Role.ToggleButton,
            DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid => Atk.Role.Table,
            DrawingSemanticRole.Row => Atk.Role.TableRow,
            DrawingSemanticRole.Cell => Atk.Role.TableCell,
            DrawingSemanticRole.ColumnHeader => Atk.Role.ColumnHeader,
            _ => Atk.Role.PushButton
        };
        if (!known || old.IsEnabled != node.IsEnabled) accessible.NotifyStateChange(Atk.StateType.Enabled, node.IsEnabled);
        if (!known || old.IsFocused != node.IsFocused) accessible.NotifyStateChange(Atk.StateType.Focused, node.IsFocused);
        if (!known || old.IsChecked != node.IsChecked || old.IsCheckable != node.IsCheckable)
        {
            accessible.NotifyStateChange(Atk.StateType.Checked, node.IsCheckable && node.IsChecked == true);
            accessible.NotifyStateChange(Atk.StateType.Indeterminate, node.IsCheckable && node.IsChecked is null);
        }
        if (!known || old.IsSelected != node.IsSelected) accessible.NotifyStateChange(Atk.StateType.Selected, node.IsSelected);
        if (!known || old.ExpansionState != node.ExpansionState) {
            accessible.NotifyStateChange(Atk.StateType.Expandable, node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded);
            accessible.NotifyStateChange(Atk.StateType.Expanded, node.ExpansionState == DrawingSemanticExpansionState.Expanded);
        }
        if (known && !Nullable.Equals(old.RangeState, node.RangeState)) accessible.NotifyRangeChanged(node.RangeState);
        if (_accessible is not null && (!known || old.ParentId != node.ParentId)) accessible.Parent = node.ParentId > 0 && _semantics.TryGetNode(node.ParentId, out var parent) ? GetSemanticNode(parent) : _accessible;
        return accessible;
    }
    public void SetSemanticRoot(IDrawingContent? content)
    { CheckThread(); _semantics.SetRoot(content); }
    private void UpdateSemantics()
    {
        if (_accessible is null || _disposed) return;
        var nodes = _semantics.Snapshot();
        var live = new HashSet<int>();
        foreach (var node in nodes) { live.Add(node.Id); GetSemanticNode(node); }
        foreach (var node in nodes.Where(node => node.HasSelection)) {
            var indexes = _semantics.GetSelectedIndexes(node.Id).ToArray();
            if (_semanticSelections.TryGetValue(node.Id, out var previous) && !previous.SequenceEqual(indexes) && _semanticNodes[node.Id] is Atk.ISelection)
                Native.AccessibleSignals.TryEmit(_semanticNodes[node.Id].Handle, "selection-changed", Array.Empty<object>());
            _semanticSelections[node.Id] = indexes;
        }
        foreach (var id in _semanticSelections.Keys.Where(id => !live.Contains(id)).ToArray()) _semanticSelections.Remove(id);
        for (var i = _visibleSemanticIds.Count - 1; i >= 0; i--)
            if (!live.Contains(_visibleSemanticIds[i]) && _semanticNodes.TryGetValue(_visibleSemanticIds[i], out var removed))
                _accessible.NotifyRemoved((uint)i, removed);
        var previousIds = new HashSet<int>(_visibleSemanticIds);
        var roots = nodes.Where(node => node.ParentId == 0).ToArray();
        for (var i = 0; i < roots.Length; i++)
            if (!previousIds.Contains(roots[i].Id))
                _accessible.NotifyAdded((uint)i, _semanticNodes[roots[i].Id]);
        _visibleSemanticIds.Clear();
        _visibleSemanticIds.AddRange(roots.Select(node => node.Id));
        foreach (var id in _semanticNodes.Keys.Where(id => !live.Contains(id)).ToArray())
        { _semanticNodes[id].Dispose(); _semanticNodes.Remove(id); _semanticStates.Remove(id); }
    }
    private readonly Dictionary<int, DrawingSemanticNode> _semanticStates = new();
    private readonly Dictionary<int, int[]> _semanticSelections = new();
    private Native.Gtk.SurfaceSignals? _surfaceSignals;
    private uint _semanticIdle;
    internal void ScheduleSemanticUpdate()
    {
        if (_disposed || _semanticIdle != 0 || !_semantics.HasPendingUpdates) return;
        _semanticIdle = Native.MainLoop.Idle(() =>
        {
            _semanticIdle = 0;
            if (!_disposed) _semantics.FlushUpdates();
            return false;
        });
    }
    private Native.Gtk.SurfaceWidget? _software;
    private Native.Gdk.InputWindow? _inputWindow;
    private Native.Gdk.EventSignal? _drawSignal;
    private readonly List<Native.Gdk.WidgetSignal> _softwareSignals = new();

    private Widget CreateSoftwareArea()
    {
        _software = new Native.Gtk.SurfaceWidget(false);
        var handle = _software.Handle;
        var area = _software;
        _softwareSignals.Add(new(handle, "realize", () =>
        {
            if (Native.Abi.gtk_widget_get_has_window(handle) == 0 && _windowsSoftware)
                _inputWindow = new Native.Gdk.InputWindow(handle, (int)(Native.Gdk.EventMask.ButtonPressMask | Native.Gdk.EventMask.ButtonReleaseMask |
                    Native.Gdk.EventMask.PointerMotionMask | Native.Gdk.EventMask.ScrollMask | Native.Gdk.EventMask.SmoothScrollMask |
                    Native.Gdk.EventMask.EnterNotifyMask | Native.Gdk.EventMask.LeaveNotifyMask));
            OnCreated();
        }));
        _softwareSignals.Add(new(handle, "unrealize", () => DrawingSessionCleanup.Run(OnLost, ReleaseInputWindow), after: false));
        _softwareSignals.Add(new(handle, "map", () => { _inputWindow?.Show(); RefreshState(); }));
        _softwareSignals.Add(new(handle, "unmap", () => { _inputWindow?.Hide(); RefreshState(); }));
        _softwareSignals.Add(new(handle, _ =>
        {
            var r = Native.Gtk.Allocation.Bounds(handle);
            _inputWindow?.MoveResize(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height));
            RefreshState();
        }));
        _drawSignal = new Native.Gdk.EventSignal(handle, "draw", cr =>
        {
            using var canvas = Cairo.Context.Borrow(cr);
            Draw(canvas);
            return true;
        });
        return area;
    }

    private void ReleaseInputWindow()
    {
        var input = _inputWindow;
        _inputWindow = null;
        input?.Dispose();
    }

    private void DisconnectSoftwareArea()
    {
        if (_software == null) return;
        _software.Detach();
        _drawSignal?.Disconnect(_software.Handle);
        foreach (var signal in _softwareSignals) signal.Disconnect(_software.Handle);
        _softwareSignals.Clear();
        ReleaseInputWindow();
    }

    private readonly Widget _area;
    private readonly Overlay _outer = null!;
    private GtkNativeOverlay? _nativeOverlay;
    private readonly bool _windowsSoftware;
    private readonly Widget? _gpuInput;
    private SurfaceLayoutLifetime? _layoutOwner;
    private SurfaceLayoutLifetime LayoutOwner => _layoutOwner ??= new(this);
    private readonly DrawingRasterEffectCache _effectCache = new();
    private readonly DrawingNativeImageCache<GtkDrawingSession.CachedImage> _imageCache = new();
    public DrawingRasterEffectStatistics EffectStatistics => _effectCache.Statistics;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private Cairo.Context? _context;
    private Native.Cairo.Context? _borrowedContext;
    private GtkDrawingSession? _drawingSession;
    private GtkSurfaceInput? _input;
    private bool _available, _visible, _disposed;
    private uint _source;
    private RenderPerformanceDiagnostics.Scope? _drawWait;
    private long _generation;
    private CursorShape? _cursor;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => LastError is null && !_disposed && _available;
    public bool IsVisible => !_disposed && _visible;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    Native.Cairo.Context IGtkCairoFeature.Context => _context is { } context
        ? _borrowedContext ??= new Native.Cairo.Context(context.Handle)
        : throw new InvalidOperationException("Cairo context is valid only during Render.");

    public GtkRenderSurfaceHost() : this(null) { }

    // Borrow the GPU widget for input, IME and semantics; this host never paints or owns it.
    internal GtkRenderSurfaceHost(Widget? gpuInput)
    {
        Native.GtkThread.Initialize();
        _gpuInput = gpuInput;
        _windowsSoftware = gpuInput is null && RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, text =>
        {
            if (!_disposed && _accessible is not null && !Native.AccessibleSignals.TryEmit(_accessible.Handle, "notification", text, 1))
                Native.AccessibleSignals.TryEmit(_accessible.Handle, "announcement", text);
        });
        try
        {
            _area = gpuInput ?? CreateSoftwareArea();
            if (gpuInput is null)
            {
                _software!.Accessible = () => GetSemanticAccessible().Handle;
                // GTK's parent paint owns clearing and presentation of ordinary
                // software pixels. An isolated Win32 Gdk.Window can complete Draw
                // yet leave its contents stale. Optional native composition uses
                // its own carrier; borrowed GPU widgets retain their window policy.
                if (_windowsSoftware) Native.Abi.gtk_widget_set_has_window(_area.Handle, 0);
                Native.Abi.gtk_widget_set_halign(_area.Handle, 1); // GTK_ALIGN_START
                Native.Abi.gtk_widget_set_valign(_area.Handle, 1);
                Native.Abi.gtk_widget_set_hexpand(_area.Handle, 0);
                Native.Abi.gtk_widget_set_vexpand(_area.Handle, 0);
            }
            void Refresh() => RefreshState();
            _surfaceSignals = gpuInput == null
                ? new Native.Gtk.SurfaceSignals(_area.Handle, Refresh)
                : new Native.Gtk.SurfaceSignals(_area.Handle, Refresh, OnCreated, OnLost, Refresh);
            // The exposed widget is an Overlay around the drawing widget, so hosted native views
            // (DrawingNativeViewHost) can be layered above the surface.
            var overlay = new Native.Gtk.Overlay();
            _outer = overlay;
            Native.Abi.gtk_container_add(_outer.Handle, _area.Handle);
            PlatformView = new PlatformView<Widget>(_outer, _outer.Handle, Dispose);
            Native.Abi.gtk_widget_show(_area.Handle);
            Native.Abi.gtk_widget_show(_outer.Handle);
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

    private Rect? _damage;
    private IReadOnlyList<Rect>? _damageRegions;
    private bool SupportsDamageRegions => _gpuInput is null;

    public void SetDamage(Rect? logicalBounds)
    {
        CheckThread();
        _damage = logicalBounds;
        _damageRegions = null;
    }

    void IRenderSurfaceRegionDamageFeature.SetDamageRegions(IReadOnlyList<Rect>? regions)
    {
        CheckThread();
        _damage = null;
        _damageRegions = regions;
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
        TextLayout Shape(TextLayoutRequest value) => GtkTextLayout.Create(context, value, LayoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    private void CaptureTextMeasurement(Cairo.Context active)
    {
        if (ReferenceEquals(_textMeasurementInfo, Info)) return;
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1);
        var context = new Cairo.Context(surface);
        try { GtkCairoTextContext.CopyShapingState(active.Handle, context.Handle); }
        catch { context.Dispose(); throw; }
        _textMeasurement?.Dispose();
        _textMeasurement = context;
        _textMeasurementInfo = Info;
    }

    private void ReleaseTextMeasurement()
    {
        var measurement = _textMeasurement;
        _textMeasurement = null;
        _textMeasurementInfo = null;
        measurement?.Dispose();
    }

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) ||
            typeof(TFeature) == typeof(IRenderSurfacePreRealizeTextLayoutFeature))
        {
            CheckThread();
            if (_disposed || _disposing || !RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return null;
            // The first real drawing context still replaces this provisional measurement context.
            _textMeasurement ??= GtkCairoTextContext.CreateInitialMeasurement(GtkViewLayout.GetGtkToDeviceScale(_area));
            return this as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceRegionDamageFeature))
            return !_disposed && !_disposing && SupportsDamageRegions ? this as TFeature : null;
        if (typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature))
            return !_disposed && !_disposing && ReferenceEquals(_textMeasurementInfo, Info) ? this as TFeature : null;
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
            return (TFeature)(object)(_compositionFeature ??= new(this, "GTK3 Cairo / retained replay"));
        }
        CheckThread();
        if (_disposed) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputContentFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputMethodFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature))
            return (TFeature)(object)(_input ??= new GtkSurfaceInput(_area));
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
            return _disposed || _disposing ? null : (TFeature)(object)(_nativeOverlay ??= new GtkNativeOverlay(_outer, e => _input?.ForwardNativeScroll(e) ?? false) { SurfaceCovered = RevokeX11Surface });
        return this as TFeature;
    }
    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Rgba32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (!ReferenceEquals(Info, info)) return false;
        using var drawing = (GtkDrawingSession)BeginDraw();
        drawing.DrawRasterFrame(info, pixels, rowBytes);
        return true;
    }

    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(GtkRenderSurfaceHost));
        if (_context is null) throw new InvalidOperationException("BeginDraw is only valid inside Render.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        CaptureTextMeasurement(_context);
        return _drawingSession = new GtkDrawingSession(_context, Info, LayoutOwner,
            () => _drawingSession = null, _effectCache, _imageCache);
    }
    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(GtkRenderSurfaceHost));
        if (_context != null) throw new InvalidOperationException("GTK layout cannot change during drawing.");
        GtkViewLayout.ApplyFrame(_outer, rect);
        Native.Abi.gtk_widget_set_size_request(_area.Handle, Dpi.ToPixel(rect.Width, _area), Dpi.ToPixel(rect.Height, _area));
        ScheduleCompositionWindowMove();
    }

    public void SetCursor(CursorShape shape)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(GtkRenderSurfaceHost));
        _cursor = shape;
        ApplyCursor();
    }

    private void ApplyCursor()
    {
        var window = _inputWindow?.Handle ?? Native.Abi.gtk_widget_get_window(_area.Handle);
        if (_cursor is { } shape && window != IntPtr.Zero)
            Native.Gdk.WindowSurface.Cursor(window, Native.Abi.gtk_widget_get_display(_area.Handle), MapCursor(shape));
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
        if (_disposed || _source != 0 || !IsAvailable || !IsVisible) return;
        if (_gpuInput is null) _drawWait ??= RenderPerformanceDiagnostics.Begin("Gtk.Software.WaitForDraw", nameof(GtkRenderSurfaceHost));
        var request = _frameRequest.Begin();
        DrawingFrameScheduling.Register(() =>
        {
            _source = Native.MainLoop.AddTick(_area.Handle, () =>
            {
                if (!_frameRequest.IsCurrent(request)) return false;
                _frameRequest.Cancel();
                _source = 0;
                if (IsAvailable && IsVisible)
                {
                    using var queued = RenderPerformanceDiagnostics.Begin("Gtk.Software.FrameQueued", nameof(GtkRenderSurfaceHost));
                    QueueDamagedArea();
                }
                return false;
            });
            if (_source == 0) throw new InvalidOperationException("GTK failed to register a frame callback.");
        }, CancelFrame);
    }
    private void QueueDamagedArea()
    {
        var bounds = _damage;
        var regions = _damageRegions;
        _damage = null;
        _damageRegions = null;
        if (_gpuInput is null)
        {
            var allocation = Native.Gtk.Allocation.Bounds(_area.Handle);
            var scale = GtkViewLayout.GetLogicalToGtkScale(_area);
            if (regions is not null)
            {
                // GTK combines invalidations queued in the same callback in one
                // native Cairo region before dispatching the draw callback.
                var queued = false;
                foreach (var region in regions)
                    queued |= QueueRectangle(RenderDamageRegion.AlignToDevicePixels(region, Info), allocation, scale);
                if (queued) return;
            }
            else if (bounds is Rect region && QueueRectangle(region, allocation, scale)) return;
        }
        Native.Abi.gtk_widget_queue_draw(_area.Handle);
    }

    private bool QueueRectangle(Rect region, (int X, int Y, int Width, int Height) allocation, double scale)
    {
        // GTK takes widget units, not device pixels. Windowless widgets use
        // their allocation origin in the shared parent window.
        if (region.IsEmpty) return false;
        var x = (int)Math.Floor(Math.Max(0, Math.Min(region.Left * scale, allocation.Width)));
        var y = (int)Math.Floor(Math.Max(0, Math.Min(region.Top * scale, allocation.Height)));
        var right = (int)Math.Ceiling(Math.Max(0, Math.Min(region.Right * scale, allocation.Width)));
        var bottom = (int)Math.Ceiling(Math.Max(0, Math.Min(region.Bottom * scale, allocation.Height)));
        if (x >= right || y >= bottom) return false;
        var hasWindow = Native.Abi.gtk_widget_get_has_window(_area.Handle) != 0;
        Native.Abi.gtk_widget_queue_draw_area(_area.Handle, x + (hasWindow ? 0 : allocation.X),
            y + (hasWindow ? 0 : allocation.Y), right - x, bottom - y);
        return true;
    }
    public void CancelFrame()
    {
        CheckThread();
        _drawWait = null;
        _frameRequest.Cancel();
        if (_source == 0) return;
        var source = _source;
        _source = 0;
        Native.Abi.gtk_widget_remove_tick_callback(_area.Handle, source);
    }

    internal Atk.Object GetSemanticAccessible()
    {
        if (_accessible is null) { _accessible = new SemanticAccessible(this); UpdateSemantics(); }
        return _accessible;
    }
    private void OnCreated()
    {
        if (_disposed || _available) return;
        _available = true;
        _generation++;
        ApplyCursor();
        RefreshState(force: true);
    }

    private void OnLost()
    {
        if (_disposed || !_available) return;
        _available = _visible = false;
        _drawWait = null;
        DrawingSessionCleanup.Run(CancelFrame, CancelNativePresentation, ReleaseTextMeasurement,
            () => StateChanged?.Invoke(this, EventArgs.Empty));
    }

    private void RefreshState(bool force = false)
    {
        if (_disposed) return;
        var allocation = Native.Gtk.Allocation.Bounds(_area.Handle);
        var width = Math.Max(0, allocation.Width);
        var height = Math.Max(0, allocation.Height);
        var visible = _available && width > 0 && height > 0 && Native.Abi.gtk_widget_get_mapped(_area.Handle) != 0 && Native.Abi.gtk_widget_get_visible(_area.Handle) != 0;
        var dipToGtk = GtkViewLayout.GetLogicalToGtkScale(_area);
        var gtkToDevice = GtkViewLayout.GetGtkToDeviceScale(_area);
        var logicalWidth = width / dipToGtk;
        var logicalHeight = height / dipToGtk;
        var scale = dipToGtk * gtkToDevice;
        var changed = Info.LogicalSize.Width != logicalWidth || Info.LogicalSize.Height != logicalHeight ||
            Info.ScaleX != scale || Info.Generation != _generation;
        if (changed) Info = new RenderSurfaceInfo(new Size(logicalWidth, logicalHeight),
            checked((int)Math.Ceiling(width * gtkToDevice)),
            checked((int)Math.Ceiling(height * gtkToDevice)), scale, _generation);
        var visibilityChanged = _visible != visible;
        _visible = visible;
        if (!visible) { CancelFrame(); CancelNativePresentation(); }
        ScheduleCompositionWindowMove();
        if (changed || visibilityChanged || force) StateChanged?.Invoke(this, EventArgs.Empty);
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

    private void Draw(Cairo.Context cr)
    {
        try { DrawFrame(cr); }
        catch (Exception error)
        {
            LastError = error;
            CancelFrame();
            CancelNativePresentation();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void DrawFrame(Cairo.Context cr)
    {
        if (_disposed || _gpuInput is not null || !IsAvailable || _context != null) return;
        _drawWait?.Dispose(); _drawWait = null;
        using var timing = RenderPerformanceDiagnostics.Begin("Gtk.Software.Draw", nameof(GtkRenderSurfaceHost));
        _context = cr;
        var saved = false;
        DrawingSessionCleanup.Run(() =>
        {
            cr.Save();
            if (cr.Status != Cairo.Status.Success)
                throw new InvalidOperationException($"Cairo state save failed: {cr.Status}.");
            saved = true;
            TraceNativeTarget(cr);
            var dipToGtk = GtkViewLayout.GetLogicalToGtkScale(_area);
            cr.Scale(dipToGtk, dipToGtk);
            // GTK may expose a damaged region even when no application redraw was requested.
            RefreshState();
            var feature = _x11Composition;
            var capture = feature is { NeedsBackdrop: true };
            var clip = cr.ClipExtents(); // After Scale: logical coordinates.
            Rect? visibleBounds = null;
            if (_windowsSoftware)
            {
                var visible = GetCompositionWindowGeometry(); // Shared widget/ancestor geometry; no native Linux calls.
                visibleBounds = new Rect(visible.ClipX / Info.ScaleX, visible.ClipY / Info.ScaleY,
                    visible.ClipWidth / Info.ScaleX, visible.ClipHeight / Info.ScaleY);
            }
            var bounds = new Rect(clip.X, clip.Y, clip.Width, clip.Height);
            var regions = SupportsDamageRegions ? ReadClipRectangles(cr) : null;
            Exposed?.Invoke(this, capture ? new RenderSurfaceExposeEventArgs() : regions is null
                ? new RenderSurfaceExposeEventArgs(bounds, visibleBounds)
                : new RenderSurfaceExposeEventArgs(bounds, visibleBounds, regions));
            CancelFrame(); // The controller requeues application damage outside this native clip.
            using var image = capture ? new Cairo.ImageSurface(Cairo.Format.Argb32, Info.PixelWidth, Info.PixelHeight) : null;
            using var offscreen = image == null ? null : new Cairo.Context(image);
            offscreen?.Scale(Info.ScaleX, Info.ScaleY);
            _context = offscreen ?? cr;
            if (IsVisible) Frame?.Invoke(this, Native.Abi.gtk_widget_get_frame_clock(_area.Handle) is var clock && clock != IntPtr.Zero
                ? new RenderSurfaceFrameEventArgs(TimeSpan.FromTicks(Native.Abi.gdk_frame_clock_get_frame_time(clock) * 10), "gdk-frame-clock") : RenderSurfaceFrameEventArgs.MonotonicNow());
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
                    feature!.CommitBackdrop(image.Data);
            }
        },
        () => _drawingSession?.Dispose(),
        () => { if (saved) cr.Restore(); },
        () => { _drawingSession = null; _borrowedContext?.Invalidate(); _borrowedContext = null; _context = null; },
        ScheduleSemanticUpdate);
        QueueNativePresentation();
    }

    // The GTK draw context is already clipped to the damage region. Clearing
    // to transparent is intentionally confined to our own Gdk.Window;
    // doing this on a windowless area would erase its parent's background.
    internal static void ClearFrame(Cairo.Context cr)
    {
        cr.Save();
        try
        {
            cr.Operator = Cairo.Operator.Clear;
            cr.Paint();
        }
        finally { cr.Restore(); }
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Render host must be accessed on its GTK UI thread.");
    }

    private readonly DrawingFrameRequest _frameRequest = new();
    private bool _disposing;

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        if (_context != null) throw new InvalidOperationException("GTK host cannot be disposed during drawing.");
        _disposing = true;
        DrawingSessionCleanup.Run(
            _semantics.Dispose,
            ReleaseIndependentComposition,
            () => { if (_semanticIdle != 0) Native.MainLoop.Remove(_semanticIdle); _semanticIdle = 0; },
            () =>
            {
                foreach (var peer in _semanticNodes.Values) peer.Dispose();
                _semanticNodes.Clear();
                _accessible?.Dispose();
            },
            OnLost,
            () => _input?.Dispose(),
            () => _nativeOverlay?.Dispose(),
            _effectCache.Clear,
            _imageCache.Dispose,
            ReleaseTextMeasurement,
            () => { if (_layoutOwner is not null) _layoutOwner.IsDisposed = true; _disposed = true; },
            CancelFrame,
            CancelNativePresentation,
            () => _surfaceSignals?.Dispose(),
            DisconnectSoftwareArea,
            // A borrowed GPU widget belongs to its GPU host: detach it before destroying the wrapper.
            () => { if (_gpuInput is not null && _outer != null && Native.Abi.gtk_widget_get_parent(_area.Handle) == _outer.Handle) Native.Abi.gtk_container_remove(_outer.Handle, _area.Handle); },
            () => { if (_gpuInput is null && _area != null && _area.Handle != IntPtr.Zero) Native.Abi.gtk_widget_destroy(_area.Handle); },
            () => _software?.Dispose(),
            () => { if (_outer != null && _outer.Handle != IntPtr.Zero) Native.Abi.gtk_widget_destroy(_outer.Handle); },
            () => _outer?.Dispose(),
            () => { StateChanged = null; Frame = null; Exposed = null; NativeSubmissionFlushed = null; });
    }
}
