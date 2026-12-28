using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingMultiSelectSlot { None, Editor, Placeholder, Overflow }

/// <summary>Generic token realization, wrap and responsive overflow. No dependency on a particular theme.</summary>
public class DrawingMultiSelectPresenter : DrawingPanel, IDrawingMultiSelectPresenter
{
    public static readonly BindableProperty<DrawingElement, DrawingMultiSelectSlot> SlotProperty = BindableProperty<DrawingElement, DrawingMultiSelectSlot>.CreateAttached("MultiSelectSlot", DrawingMultiSelectSlot.None);
    public static DrawingMultiSelectSlot GetSlot(DrawingElement element) => element.GetValue(SlotProperty);
    public static void SetSlot(DrawingElement element, DrawingMultiSelectSlot value) => element.SetValue(SlotProperty, value);
    public static readonly BindableProperty<DrawingMultiSelectPresenter, double> SpacingProperty = BindableProperty<DrawingMultiSelectPresenter, double>.Create(nameof(Spacing), 4d,
        validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    private static readonly BindablePropertyKey<DrawingMultiSelectPresenter, string> OverflowTextKey = BindableProperty<DrawingMultiSelectPresenter, string>.CreateReadOnly(nameof(OverflowText), "");
    public static readonly BindableProperty<DrawingMultiSelectPresenter, string> OverflowTextProperty = OverflowTextKey.BindableProperty;
    public string OverflowText => GetValue(OverflowTextProperty);
    public int HiddenCount { get; private set; }
    public IReadOnlyList<DrawingMultiSelectEntry> HiddenEntries { get; private set; } = Array.Empty<DrawingMultiSelectEntry>();
    public IReadOnlyList<DrawingTag> Tags { get; }
    protected IDrawingMultiSelectPresentationContext? Context { get; private set; }
    private readonly List<DrawingTag> _tags = new();
    private readonly List<(DrawingElement Element, Rect Bounds)> _slots = new();
    private readonly object _visibility = new();
    private IDrawingDataTemplate? _template;
    private object?[] _keys = Array.Empty<object?>();
    private bool _synchronizing, _pending;
    private double _overflowReserveWidth;
    private IReadOnlyList<DrawingMultiSelectEntry>? _overflowSelection;
    public DrawingMultiSelectPresenter() { Tags = _tags.AsReadOnly(); }
    public IDisposable Attach(IDrawingMultiSelectPresentationContext context)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingMultiSelectPresenter));
        Detach(); Context = context ?? throw new ArgumentNullException(nameof(context));
        try { Synchronize(); return new Attachment(this, context); }
        catch { Detach(); throw; }
    }
    private sealed class Attachment(DrawingMultiSelectPresenter owner, IDrawingMultiSelectPresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner.Context, context)) owner.Detach(); } }
    public void Synchronize()
    {
        if (IsDisposed || Context?.IsActive != true) return;
        if (_synchronizing) { _pending = true; return; }
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        _synchronizing = true;
        try
        {
            do
            {
                _pending = false; var context = Context; if (context?.IsActive != true) break;
                var selection = context.Selection;
                if (!ReferenceEquals(_template, context.ItemTemplate) || _keys.Length != selection.Count || _keys.Where((key, i) => !Equals(key, selection[i].Value)).Any())
                {
                    if (!ReferenceEquals(_template, context.ItemTemplate)) ClearTags();
                    _template = context.ItemTemplate;
                    var next = new List<DrawingTag>();
                    for (var i = 0; i < selection.Count; i++)
                    {
                        var value = selection[i].Value;
                        var existing = Array.FindIndex(_keys, key => Equals(key, value));
                        if (existing >= 0 && !_tags[existing].IsClosed) { next.Add(_tags[existing]); continue; }
                        var tag = new DrawingTag { Focusable = false, CloseCommand = new Command(() => context.Remove(value), () => context.IsActive && context.CanRemove(value)) };
                        DrawingTree.SetTemplateOwner(tag, context.Scope as DrawingTemplatedControl);
                        next.Add(tag); Children.Add(tag);
                    }
                    foreach (var old in _tags.Where(tag => !next.Contains(tag)).ToArray()) { Children.Remove(old); DrawingTree.SetTemplateOwner(old, null); old.Dispose(); }
                    _tags.Clear(); _tags.AddRange(next); _keys = selection.Select(item => item.Value).ToArray();
                    _overflowReserveWidth = 0;
                }
                for (var i = 0; i < _tags.Count && i < selection.Count; i++)
                {
                    var tag = _tags[i]; var entry = selection[i];
                    var text = context.MaxTagTextLength > 0 && entry.Text.Length > context.MaxTagTextLength ? entry.Text.Substring(0, context.MaxTagTextLength) + "…" : entry.Text;
                    var content = _template is null ? text : entry.Item;
                    if (!Equals(tag.Content, content)) tag.Content = content;
                    if (!ReferenceEquals(tag.ContentTemplate, _template)) tag.ContentTemplate = _template;
                    var closable = context.CanRemove(entry.Value);
                    if (tag.IsClosable != closable) tag.IsClosable = closable;
                    if (tag.IsEnabled != entry.IsEnabled) tag.IsEnabled = entry.IsEnabled;
                    PrepareTag(tag);
                }
                InvalidateMeasure();
            } while (_pending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }
    protected virtual void PrepareTag(DrawingTag tag) { }
    protected DrawingElement? Slot(DrawingMultiSelectSlot role) => Children.OfType<DrawingElement>().FirstOrDefault(child => GetSlot(child) == role);
    protected override Size MeasureOverride(Size constraint)
    {
        var context = Context; if (context?.IsActive != true) return Size.Zero;
        var editor = Slot(DrawingMultiSelectSlot.Editor); var overflow = Slot(DrawingMultiSelectSlot.Overflow); var placeholder = Slot(DrawingMultiSelectSlot.Placeholder);
        foreach (var tag in _tags) tag.Measure(double.PositiveInfinity, constraint.Height);
        if (editor is { IsVisible: true }) editor.Measure(constraint.Width, constraint.Height);
        var count = Math.Min(_tags.Count, context.MaxTagCount);
        if (context.IsResponsiveTagCount && !double.IsInfinity(constraint.Width))
        {
            // Probe with the last published label. Publishing each trial (+0, +1,
            // +2...) invalidates text/layout again on every pass and starves input.
            // A grow-only reserve also converges across a digit-width boundary.
            overflow?.Measure(double.PositiveInfinity, constraint.Height);
            _overflowReserveWidth = Math.Max(_overflowReserveWidth, overflow?.DesiredSize.Width ?? 0);
            var available = Math.Max(0, constraint.Width - (editor is { IsVisible: true } ? Math.Max(40, editor.DesiredSize.Width) + Spacing : 0));
            var used = _tags.Take(count).Sum(tag => tag.DesiredSize.Width + Spacing);
            while (true)
            {
                var extra = count < _tags.Count && overflow is not null ? _overflowReserveWidth + Spacing : 0;
                if (used + extra <= available || count == 0) break;
                count--; used -= _tags[count].DesiredSize.Width + Spacing;
            }
        }
        SetOverflow(count);
        for (var i = 0; i < _tags.Count; i++) _tags[i].SetValueFromProvider(IsVisibleProperty, i < count, BindableValuePriority.Template, _visibility);
        if (overflow is not null) { overflow.SetValueFromProvider(IsVisibleProperty, HiddenCount > 0, BindableValuePriority.Template, _visibility); if (HiddenCount > 0) overflow.Measure(constraint.Width, constraint.Height); }
        var elements = _tags.Take(count).Cast<DrawingElement>().ToList();
        if (HiddenCount > 0 && overflow is not null) elements.Add(overflow);
        if (editor is { IsVisible: true }) elements.Add(editor);
        _slots.Clear(); double x = 0, y = 0, height = 0, width = 0;
        foreach (var element in elements)
        {
            var desired = element.DesiredSize; var extent = Math.Min(constraint.Width, desired.Width);
            if (x > 0 && x + extent > constraint.Width) { y += height + Spacing; x = 0; height = 0; }
            var slotWidth = ReferenceEquals(element, editor) && !double.IsInfinity(constraint.Width) ? Math.Max(extent, constraint.Width - x) : extent;
            _slots.Add((element, new Rect(x, y, Math.Max(0, slotWidth), desired.Height)));
            x += extent + Spacing; height = Math.Max(height, desired.Height); width = Math.Max(width, x - Spacing);
        }
        if (placeholder is { IsVisible: true }) { placeholder.Measure(constraint.Width, constraint.Height); width = Math.Max(width, placeholder.DesiredSize.Width); height = Math.Max(height, placeholder.DesiredSize.Height); }
        return new Size(Math.Min(constraint.Width, width), y + height);
    }
    private void SetOverflow(int count)
    {
        var selection = Context?.Selection;
        var hidden = _tags.Count - count;
        if (HiddenCount != hidden || !ReferenceEquals(_overflowSelection, selection))
        {
            HiddenCount = hidden; _overflowSelection = selection;
            HiddenEntries = hidden > 0 ? selection?.Skip(count).ToArray() ?? Array.Empty<DrawingMultiSelectEntry>() : Array.Empty<DrawingMultiSelectEntry>();
        }
        var text = HiddenCount > 0 ? "+" + HiddenCount : string.Empty;
        if (OverflowText != text) SetValue(OverflowTextKey, text);
    }
    protected override void ArrangeOverride(Size size)
    {
        foreach (var tag in _tags) if (!tag.IsVisible) tag.Arrange(new Rect(0, 0, 0, 0));
        foreach (var (element, bounds) in _slots) element.Arrange(bounds);
        if (Slot(DrawingMultiSelectSlot.Placeholder) is { IsVisible: true } placeholder) placeholder.Arrange(new Rect(0, 0, size.Width, size.Height));
    }
    private void ClearTags()
    {
        var old = _tags.ToArray(); _tags.Clear(); _keys = Array.Empty<object?>();
        foreach (var tag in old) { Children.Remove(tag); DrawingTree.SetTemplateOwner(tag, null); tag.Dispose(); }
    }
    private void Detach()
    {
        Context = null; _template = null; ClearTags(); _slots.Clear(); HiddenEntries = Array.Empty<DrawingMultiSelectEntry>(); HiddenCount = 0; _overflowSelection = null; _overflowReserveWidth = 0;
        foreach (var child in Children.OfType<DrawingElement>()) child.ClearValueFromProvider(IsVisibleProperty, _visibility);
    }
    protected override void OnDispose() { Detach(); base.OnDispose(); }
}
