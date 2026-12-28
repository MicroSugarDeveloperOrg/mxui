using System.Globalization;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Text;
using MicroSugar.Mxui.DrawControls;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost
{
    private sealed partial class DrawingUiaElement
    {
        private string CurrentText => _root.OnUi(() => Semantics.TryGetTextState(_id, out var state) ? state.Text : string.Empty);
        public ITextRangeProvider DocumentRange => new DrawingUiaTextRange(this, 0, CurrentText.Length);
        public SupportedTextSelection SupportedTextSelection => SupportedTextSelection.Single;

        public ITextRangeProvider[] GetSelection()
        {
            var state = _root.OnUi(() => Semantics.TryGetTextState(_id, out var current)
                ? (DrawingSemanticTextState?)current : null);
            if (state is null) return Array.Empty<ITextRangeProvider>();
            var start = state.Value.Selection.Length == 0 ? state.Value.Caret : state.Value.Selection.Start;
            var end = state.Value.Selection.Length == 0 ? state.Value.Caret : state.Value.Selection.End;
            return [new DrawingUiaTextRange(this, start, end)];
        }

        public ITextRangeProvider[] GetVisibleRanges()
        {
            var geometry = _root.OnUi(() => Semantics.TryGetTextGeometry(_id, out var current) ? current : null);
            if (geometry is null ||
                !geometry.TryGetVisibleTextRange(out var start, out var end))
                return Array.Empty<ITextRangeProvider>();
            return [new DrawingUiaTextRange(this, start, end)];
        }

        public ITextRangeProvider RangeFromChild(IRawElementProviderSimple child)
            => throw new ArgumentException("A DrawingTextBox has no embedded text children.", nameof(child));

        public ITextRangeProvider RangeFromPoint(WpfPoint screenLocation)
        {
            var geometry = _root.OnUi(() => Semantics.TryGetTextGeometry(_id, out var current) ? current : null);
            if (geometry is null)
            {
                var caret = _root.OnUi(() => Semantics.TryGetTextState(_id, out var state) ? state.Caret : 0);
                return new DrawingUiaTextRange(this, caret, caret);
            }
            var nearest = 0;
            var distance = double.PositiveInfinity;
            foreach (var offset in geometry.Boundaries)
            {
                if (!geometry.TryGetCaretBounds(offset, out var caretBounds) ||
                    !TryToScreen(caretBounds, out var bounds)) continue;
                var dx = bounds.X - screenLocation.X;
                var dy = bounds.Y + bounds.Height / 2 - screenLocation.Y;
                var current = dx * dx + dy * dy;
                if (current >= distance) continue;
                nearest = offset;
                distance = current;
            }
            if (double.IsPositiveInfinity(distance))
                nearest = _root.OnUi(() => Semantics.TryGetTextState(_id, out var fallback) ? fallback.Caret : 0);
            return new DrawingUiaTextRange(this, nearest, nearest);
        }

        private bool TryToScreen(MicroSugar.Mxui.Rect local, out WpfRect screen)
        {
            screen = WpfRect.Empty;
            var mapped = _root.OnUi(() => Semantics.TryMapTextBounds(_id, local, out var current)
                ? (MicroSugar.Mxui.Rect?)current : null);
            if (mapped is null) return false;
            screen = _root.ScreenBounds(mapped.Value);
            return !screen.IsEmpty;
        }

        private sealed class DrawingUiaTextRange : ITextRangeProvider
        {
            private readonly DrawingUiaElement _element;
            private int _start, _end;
            internal DrawingUiaTextRange(DrawingUiaElement element, int start, int end)
            { _element = element; _start = start; _end = end; }
            private string Text => _element.CurrentText;
            private void Normalize(string text)
            {
                _start = Snap(text, Math.Clamp(_start, 0, text.Length), false);
                _end = Snap(text, Math.Clamp(_end, _start, text.Length), true);
            }
            private static int Snap(string text, int offset, bool forward)
            {
                if (offset == 0 || offset == text.Length) return offset;
                var starts = StringInfo.ParseCombiningCharacters(text);
                var index = Array.BinarySearch(starts, offset);
                return index >= 0 ? offset : forward && ~index < starts.Length
                    ? starts[~index] : starts[Math.Max(0, ~index - 1)];
            }
            private int[] Boundaries(string text, TextUnit unit)
            {
                var starts = StringInfo.ParseCombiningCharacters(text);
                if (unit == TextUnit.Character) return starts.Append(text.Length).Distinct().ToArray();
                if (unit == TextUnit.Line)
                {
                    var snapshot = _element._root.OnUi(() => _element.Semantics.TryGetTextGeometry(_element._id, out var geometry) ? geometry : null);
                    if (snapshot?.Text == text) return snapshot.LineStarts.Append(text.Length).Distinct().OrderBy(value => value).ToArray();
                }
                if (unit is TextUnit.Line or TextUnit.Paragraph)
                {
                    var result = new List<int> { 0 };
                    foreach (var position in starts)
                        if (text[position] is '\r' or '\n')
                        {
                            var next = position + (text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n' ? 2 : 1);
                            result.Add(next);
                        }
                    return result.Append(text.Length).Distinct().OrderBy(value => value).ToArray();
                }
                if (unit == TextUnit.Word && starts.Length != 0)
                {
                    var result = new List<int> { 0 };
                    var wasWord = char.IsLetterOrDigit(text[starts[0]]) || text[starts[0]] == '_';
                    for (var i = 1; i < starts.Length; i++)
                    {
                        var isWord = char.IsLetterOrDigit(text[starts[i]]) || text[starts[i]] == '_';
                        if (isWord != wasWord) result.Add(starts[i]);
                        wasWord = isWord;
                    }
                    result.Add(text.Length);
                    return result.ToArray();
                }
                return text.Length == 0 ? [0] : [0, text.Length];
            }
            private static int BoundaryIndex(int[] boundaries, int position)
            {
                var index = Array.BinarySearch(boundaries, position);
                return index >= 0 ? index : Math.Max(0, ~index - 1);
            }
            private DrawingUiaTextRange Other(ITextRangeProvider range)
                => range is DrawingUiaTextRange other && ReferenceEquals(other._element, _element)
                    ? other : throw new ArgumentException("The text range belongs to another editor.", nameof(range));

            public ITextRangeProvider Clone() => new DrawingUiaTextRange(_element, _start, _end);
            public bool Compare(ITextRangeProvider range)
            {
                var other = Other(range);
                var text = Text; Normalize(text); other.Normalize(text);
                return _start == other._start && _end == other._end;
            }
            public int CompareEndpoints(TextPatternRangeEndpoint endpoint, ITextRangeProvider targetRange,
                TextPatternRangeEndpoint targetEndpoint)
            {
                var other = Other(targetRange);
                var text = Text; Normalize(text); other.Normalize(text);
                return (endpoint == TextPatternRangeEndpoint.Start ? _start : _end).CompareTo(
                    targetEndpoint == TextPatternRangeEndpoint.Start ? other._start : other._end);
            }
            public void ExpandToEnclosingUnit(TextUnit unit)
            {
                var text = Text; Normalize(text);
                var boundaries = Boundaries(text, unit);
                if (boundaries.Length == 1) { _start = _end = 0; return; }
                var index = Math.Min(BoundaryIndex(boundaries, _start), boundaries.Length - 2);
                _start = boundaries[index]; _end = boundaries[index + 1];
            }
            public ITextRangeProvider FindAttribute(int attribute, object value, bool backward)
                => attribute == TextPatternIdentifiers.IsReadOnlyAttribute.Id && value is bool readOnly &&
                    readOnly == _element.IsReadOnly ? Clone() : null!;
            public ITextRangeProvider FindText(string text, bool backward, bool ignoreCase)
            {
                if (string.IsNullOrEmpty(text)) return null!;
                var document = Text; Normalize(document);
                var candidate = document.Substring(_start, _end - _start);
                var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                var index = backward ? candidate.LastIndexOf(text, comparison) : candidate.IndexOf(text, comparison);
                return index < 0 ? null! : new DrawingUiaTextRange(_element, _start + index,
                    _start + index + text.Length);
            }
            public object GetAttributeValue(int attribute) => attribute == TextPatternIdentifiers.IsReadOnlyAttribute.Id
                ? _element.IsReadOnly : AutomationElementIdentifiers.NotSupported;
            public double[] GetBoundingRectangles()
            {
                var text = Text; Normalize(text);
                var rectangles = new List<WpfRect>();
                var geometry = _element._root.OnUi(() => _element.Semantics.TryGetTextGeometry(_element._id, out var current)
                    ? current : null);
                if (geometry is not null)
                    foreach (var local in geometry.GetVisibleRangeBounds(_start, _end - _start))
                        if (_element.TryToScreen(local, out var rect)) rectangles.Add(rect);
                var values = new List<double>();
                WpfRect? run = null;
                foreach (var rect in rectangles.OrderBy(rect => rect.Y).ThenBy(rect => rect.X))
                {
                    if (run is { } previous && Math.Abs(previous.Y - rect.Y) < 0.5 &&
                        Math.Abs(previous.Height - rect.Height) < 0.5 &&
                        rect.X <= previous.Right + 0.5)
                    { run = new WpfRect(previous.X, previous.Y,
                        Math.Max(previous.Right, rect.Right) - previous.X, previous.Height); continue; }
                    if (run is { } complete)
                    { values.Add(complete.X); values.Add(complete.Y);
                        values.Add(complete.Width); values.Add(complete.Height); }
                    run = rect;
                }
                if (run is { } last)
                { values.Add(last.X); values.Add(last.Y); values.Add(last.Width); values.Add(last.Height); }
                return values.ToArray();
            }
            public IRawElementProviderSimple[] GetChildren() => Array.Empty<IRawElementProviderSimple>();
            public IRawElementProviderSimple GetEnclosingElement() => _element;
            public string GetText(int maxLength)
            {
                if (maxLength < -1) throw new ArgumentOutOfRangeException(nameof(maxLength));
                var text = Text; Normalize(text);
                var length = _end - _start;
                return text.Substring(_start, maxLength < 0 ? length : Math.Min(length, maxLength));
            }
            public int Move(TextUnit unit, int count)
            {
                var text = Text; Normalize(text);
                if (count == 0) return 0;
                var boundaries = Boundaries(text, unit);
                var startIndex = BoundaryIndex(boundaries, _start);
                var endIndex = BoundaryIndex(boundaries, _end);
                var moved = Math.Clamp(count, -startIndex, boundaries.Length - 1 - endIndex);
                _start = boundaries[startIndex + moved]; _end = boundaries[endIndex + moved];
                return moved;
            }
            public void MoveEndpointByRange(TextPatternRangeEndpoint endpoint, ITextRangeProvider targetRange,
                TextPatternRangeEndpoint targetEndpoint)
            {
                var other = Other(targetRange);
                var text = Text; Normalize(text); other.Normalize(text);
                var position = targetEndpoint == TextPatternRangeEndpoint.Start ? other._start : other._end;
                if (endpoint == TextPatternRangeEndpoint.Start)
                { _start = position; if (_end < _start) _end = _start; }
                else { _end = position; if (_start > _end) _start = _end; }
            }
            public int MoveEndpointByUnit(TextPatternRangeEndpoint endpoint, TextUnit unit, int count)
            {
                var text = Text; Normalize(text);
                var boundaries = Boundaries(text, unit);
                var position = endpoint == TextPatternRangeEndpoint.Start ? _start : _end;
                var index = BoundaryIndex(boundaries, position);
                var next = Math.Clamp(index + count, 0, boundaries.Length - 1);
                if (endpoint == TextPatternRangeEndpoint.Start)
                { _start = boundaries[next]; if (_end < _start) _end = _start; }
                else { _end = boundaries[next]; if (_start > _end) _start = _end; }
                return next - index;
            }
            public void Select()
            {
                var text = Text; Normalize(text);
                if (!_element._root.OnUi(() => _element.Semantics.SetSelection(_element._id, _start, _end)))
                    throw new InvalidOperationException("Text selection is unavailable.");
            }
            public void AddToSelection()
                => throw new InvalidOperationException("DrawingTextBox supports only one selection.");
            public void RemoveFromSelection()
                => throw new InvalidOperationException("DrawingTextBox supports only one selection.");
            public void ScrollIntoView(bool alignToTop)
            {
                var text = Text; Normalize(text);
                if (!_element._root.OnUi(() => _element.Semantics.ScrollTextRangeIntoView(_element._id, _start, _end)))
                    throw new InvalidOperationException("Text range is unavailable.");
            }
        }
    }
}
