using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HotReload;

internal static class HotReloadTree
{
    internal static List<(string Key, IDrawingElement Element)> Read(IDrawingElement root, int maximum)
    {
        var result = new List<(string, IDrawingElement)>();
        var visited = new HashSet<IDrawingElement>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(string, IDrawingElement)>(); stack.Push(("0", root));
        while (stack.TryPop(out var item))
        {
            var (path, element) = item;
            if (element.IsDisposed || !visited.Add(element)) continue;
            if (visited.Count > maximum) throw new InvalidOperationException("Hot Reload tree limit exceeded; split registration into smaller roots.");
            var name = HotReloadKey.Get(element) ?? (element as IStyleable)?.StyleId;
            var key = (name is null ? "path:" + path : "name:" + name) + "|" + element.GetType().FullName;
            result.Add((key, element));
            // Keep visual-before-logical key ordering without allocating a child
            // list for every node in each capture/validation/restore traversal.
            var visual = (element as IDrawingContainer)?.Children;
            var visualCount = visual?.Count ?? 0;
            var logical = element.LogicalChildren;
            for (var index = logical.Count - 1; index >= 0; index--)
                stack.Push((path + "/" + (visualCount + index), logical[index]));
            for (var index = visualCount - 1; index >= 0; index--)
                stack.Push((path + "/" + index, visual![index]));
        }
        return result;
    }

    internal static Dictionary<string, IDrawingElement> Unique(List<(string Key, IDrawingElement Element)> nodes)
    {
        var result = new Dictionary<string, IDrawingElement>(StringComparer.Ordinal);
        HashSet<string>? duplicates = null;
        foreach (var (key, element) in nodes)
        {
            if (duplicates?.Contains(key) == true) continue;
            if (!result.TryAdd(key, element))
            { result.Remove(key); (duplicates ??= new(StringComparer.Ordinal)).Add(key); }
        }
        return result;
    }

    internal static void DisposeNodes(IEnumerable<IDrawingElement> nodes, bool rootFirst = false)
    {
        List<Exception>? errors = null;
        foreach (var node in rootFirst ? nodes : nodes.Reverse())
            if (!node.IsDisposed)
                try { node.Dispose(); } catch (Exception error) { (errors ??= []).Add(error); }
        if (errors is not null) throw new AggregateException("Hot Reload tree cleanup failed.", errors);
    }
}

internal sealed class HotReloadState
{
    internal sealed record Initial(string Text, RichTextDocument? Document);
    private sealed record Editor(IDrawingElement Original, DrawingSemanticTextState Selection,
        string? EditedText, RichTextDocument? Document, TextRunStyle? TypingStyle);
    private sealed record Scroll(double X, double Y);
    private readonly Dictionary<string, Editor> _editors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Scroll> _scrolls = new(StringComparer.Ordinal);
    private IDrawingElement? _focused;
    private readonly string? _focusKey;

    internal static void Remember(IEnumerable<(string Key, IDrawingElement Element)> nodes,
        ConditionalWeakTable<IDrawingElement, Initial> initial, HotReloadOptions options)
    {
        foreach (var (_, element) in nodes)
            if (element is DrawingTextBox { IsPassword: false } editor && editor.Text.Length <= options.MaximumPreservedTextLength &&
                !initial.TryGetValue(editor, out _))
                initial.Add(editor, new(editor.Text, editor.RichText));
    }

    internal HotReloadState(DrawingScene scene, Dictionary<string, IDrawingElement> nodes,
        ConditionalWeakTable<IDrawingElement, Initial> initial, HotReloadOptions options)
    {
        // Editing in an IDE normally deactivates the application first. Preserve
        // its weak focus memory before the old page is retired, without activating
        // the native window or resurrecting an explicitly cleared active focus.
        _focused = scene.FocusedElement ?? (!scene.IsFocused ? DrawingFocus.GetFocusedElement(scene) : null);
        foreach (var (key, element) in nodes)
        {
            if (ReferenceEquals(element, _focused)) _focusKey = key;
            if (element is IDrawingSemanticTextElement text)
            {
                var state = text.SemanticTextState;
                // Never keep passwords or composition previews in a snapshot.
                if (!state.IsPassword && state.Text.Length <= options.MaximumPreservedTextLength)
                {
                    string? edited = null;
                    RichTextDocument? document = null;
                    TextRunStyle? typing = null;
                    if (element is DrawingTextBox box && !state.IsReadOnly && initial.TryGetValue(box, out var baseline) &&
                        (baseline.Text != box.Text || !ReferenceEquals(baseline.Document, box.RichText)))
                    { edited = box.Text; document = box.RichText; typing = box.TypingStyle; }
                    _editors.Add(key, new(element, state, edited, document, typing));
                }
            }
            if (element is DrawingScrollViewer viewer) _scrolls.Add(key, new(viewer.HorizontalOffset, viewer.VerticalOffset));
            else if (element is IDrawingScrollViewer vertical) _scrolls.Add(key, new(0, vertical.VerticalOffset));
        }
    }

    internal void Restore(DrawingScene scene, Dictionary<string, IDrawingElement> nodes)
    {
        foreach (var (key, saved) in _editors)
        {
            if (!nodes.TryGetValue(key, out var element) || element is not IDrawingSemanticTextElement text) continue;
            if (!ReferenceEquals(saved.Original, element) && saved.EditedText is { } value &&
                element is DrawingTextBox { IsPassword: false, IsReadOnly: false } box &&
                box.GetBindingInfo(DrawingTextBox.TextProperty) is null && box.GetBindingInfo(DrawingTextBox.RichTextProperty) is null)
            {
                if (saved.Document is { } document) box.RichText = document;
                else { box.RichText = null; box.Text = value; }
                box.TypingStyle = saved.TypingStyle;
            }
            if (ReferenceEquals(saved.Original, element)) continue; // Keep affinity and undo grouping on surviving editors.
            var current = text.SemanticTextState;
            if (current.IsPassword) continue;
            var old = saved.Selection;
            var anchor = old.Caret == old.Selection.Start ? old.Selection.End : old.Selection.Start;
            text.SetSemanticSelection(Math.Clamp(anchor, 0, current.Text.Length), Math.Clamp(old.Caret, 0, current.Text.Length));
        }
        if (_focusKey is not null && nodes.TryGetValue(_focusKey, out var focused) &&
            (scene.FocusedElement is null || ReferenceEquals(scene.FocusedElement, _focused)))
            scene.RestoreLogicalFocus(focused);
    }

    // A wheel/focus action between the transaction and the next frame wins over the saved viewport.
    internal Action DeferredScrollRestore(Dictionary<string, IDrawingElement> nodes)
    {
        var expected = new Dictionary<string, Scroll>(StringComparer.Ordinal);
        foreach (var key in _scrolls.Keys)
            if (nodes.TryGetValue(key, out var node))
            {
                if (node is DrawingScrollViewer viewer) expected[key] = new(viewer.HorizontalOffset, viewer.VerticalOffset);
                else if (node is IDrawingScrollViewer vertical) expected[key] = new(0, vertical.VerticalOffset);
            }
        return () =>
        {
            foreach (var (key, position) in expected)
                if (nodes.TryGetValue(key, out var node) && !node.IsDisposed)
                {
                    var saved = _scrolls[key];
                    if (node is DrawingScrollViewer viewer && viewer.HorizontalOffset == position.X && viewer.VerticalOffset == position.Y)
                        viewer.ScrollTo(saved.X, saved.Y);
                    else if (node is IDrawingScrollViewer vertical && node is not DrawingScrollViewer && vertical.VerticalOffset == position.Y)
                        vertical.ScrollTo(saved.Y);
                }
        };
    }

    internal void ReleaseEditorReferences() { _editors.Clear(); _focused = null; }
    internal void RestoreScroll(Dictionary<string, IDrawingElement> nodes)
    {
        foreach (var (key, position) in _scrolls)
            if (nodes.TryGetValue(key, out var element) && !element.IsDisposed)
            {
                if (element is DrawingScrollViewer viewer) viewer.ScrollTo(position.X, position.Y);
                else if (element is IDrawingScrollViewer vertical) vertical.ScrollTo(position.Y);
            }
    }
}
