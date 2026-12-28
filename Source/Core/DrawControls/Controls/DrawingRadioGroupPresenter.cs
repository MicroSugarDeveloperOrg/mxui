using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reusable, nonvirtual radio layout. Third-party templates may use this or any IDrawingListBoxPresenter.</summary>
public class DrawingRadioGroupPresenter : DrawingPanel, IDrawingListBoxPresenter
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingRadioGroupPresenter);
    public static readonly BindableProperty<DrawingRadioGroupPresenter, double> SpacingProperty =
        BindableProperty<DrawingRadioGroupPresenter, double>.Create(nameof(Spacing), 0d,
            validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public IReadOnlyList<DrawingRadioGroupItem> Containers { get; }
    private readonly List<DrawingRadioGroupItem> _containers = new();
    private IDrawingListBoxPresentationContext? _context;
    protected IDrawingRadioGroup? Owner => _context?.Scope as IDrawingRadioGroup;
    private INotifyPropertyChanged? _notifications;
    private IDrawingDataTemplate? _template;
    private bool _synchronizing, _pending;
    public double ViewportHeight => LayoutRect.Height;
    public DrawingRadioGroupPresenter() { Containers = _containers.AsReadOnly(); }
    public IDisposable Attach(IDrawingListBoxPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingRadioGroupPresenter));
        Detach(); _context = context; _notifications = context.Scope as INotifyPropertyChanged;
        if (_notifications is not null) _notifications.PropertyChanged += OwnerChanged;
        try { Synchronize(); return new Attachment(this, context); }
        catch { Detach(); throw; }
    }
    private sealed class Attachment(DrawingRadioGroupPresenter owner, IDrawingListBoxPresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) owner.Detach(); } }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(IDrawingRadioGroup.Orientation) or nameof(IDrawingRadioGroup.IsBlock)
            or nameof(IDrawingRadioGroup.Size) or nameof(IDrawingRadioGroup.OptionType) or nameof(IDrawingRadioGroup.ButtonStyle) or nameof(FlowDirection) or nameof(CornerRadius))
        { SynchronizeContainers(); InvalidateMeasure(); }
    }
    public void Synchronize()
    {
        if (IsDisposed || _context?.IsActive != true) return;
        if (_synchronizing) { _pending = true; return; }
        _synchronizing = true;
        try
        {
            var passes = 0;
            do
            {
                _pending = false;
                var context = _context; if (context?.IsActive != true) break;
                var items = context.Items.Cast<object?>().ToArray();
                var template = context.ItemTemplate ?? DrawingListBox.DefaultItemTemplate;
                var same = ReferenceEquals(template, _template) && items.Length == _containers.Count;
                if (same) for (var i = 0; i < items.Length; i++) if (!ReferenceEquals(items[i], _containers[i].Item)) { same = false; break; }
                if (!same)
                {
                    ClearContainers(); _template = template;
                    for (var i = 0; i < items.Length && ReferenceEquals(_context, context) && context.IsActive && !IsDisposed; i++)
                    {
                        var container = new DrawingRadioGroupItem { ItemIndex = i };
                        try
                        {
                            DrawingTree.SetTemplateOwner(container, context.Scope as DrawingTemplatedControl);
                            container.SetContext(context); container.Activate(items[i], template);
                            if (IsDisposed || !ReferenceEquals(_context, context) || !context.IsActive)
                            { DrawingTree.SetTemplateOwner(container, null); container.Dispose(); break; }
                            _containers.Add(container); Children.Add(container);
                        }
                        catch { _containers.Remove(container); Children.Remove(container); DrawingTree.SetTemplateOwner(container, null); container.Dispose(); throw; }
                    }
                }
                SynchronizeContainers(); InvalidateMeasure();
                if (++passes > 16 && _pending) throw new InvalidOperationException("Radio options did not settle.");
            } while (_pending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }
    public virtual void SynchronizeContainers()
    {
        if (_context?.IsActive != true) return;
        foreach (var container in _containers.ToArray())
        {
            if (IsDisposed || _context?.IsActive != true || container.IsDisposed) break;
            var selected = _context.IsSelected(container.ItemIndex);
            if (container.IsSelected != selected) container.SynchronizeSelection(selected);
            var enabled = (_context.Scope as DrawingListBox)?.IsItemEnabled(container.ItemIndex) ?? true;
            if (container.IsEnabled != enabled) container.IsEnabled = enabled;
            var size = Owner?.Size ?? DrawingRadioSize.Medium;
            if (container.Size != size) container.Size = size;
            var type = Owner?.OptionType ?? DrawingRadioOptionType.Default;
            if (container.OptionType != type) container.OptionType = type;
            var style = Owner?.ButtonStyle ?? DrawingRadioButtonStyle.Outline;
            if (container.ButtonStyle != style) container.ButtonStyle = style;
        }
    }
    public void RefreshItems() { _template = null; Synchronize(); }
    public void ScrollIntoView(int index) { }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => index >= 0 && index < _containers.Count ? _containers[index] : null;
    protected override Size MeasureOverride(Size constraint)
    {
        var horizontal = Owner?.Orientation != Orientation.Vertical; double main = 0, cross = 0;
        foreach (var container in _containers)
        {
            container.Measure(horizontal ? double.PositiveInfinity : constraint.Width, horizontal ? constraint.Height : double.PositiveInfinity);
            main += horizontal ? container.DesiredSize.Width : container.DesiredSize.Height;
            cross = Math.Max(cross, horizontal ? container.DesiredSize.Height : container.DesiredSize.Width);
        }
        main = Math.Max(0, main + Math.Max(0, _containers.Count - 1) * Spacing);
        var width = horizontal ? Owner?.IsBlock == true && !double.IsInfinity(constraint.Width) ? constraint.Width : main : cross;
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, horizontal ? cross : main));
    }
    protected override void ArrangeOverride(Size size)
    {
        var horizontal = Owner?.Orientation != Orientation.Vertical; var offset = 0d;
        foreach (var container in _containers)
        {
            var extent = horizontal ? Owner?.IsBlock == true && _containers.Count > 0 ?
                Math.Max(0, (size.Width - (_containers.Count - 1) * Spacing) / _containers.Count) : container.DesiredSize.Width : container.DesiredSize.Height;
            container.Arrange(horizontal ? new Rect(offset, 0, extent, size.Height) : new Rect(0, offset, size.Width, extent));
            offset += extent + Spacing;
        }
    }
    private void ClearContainers()
    {
        var retired = _containers.ToArray(); _containers.Clear();
        var cleanup = new DrawingNotificationBatch();
        foreach (var container in retired) { cleanup.Run(() => Children.Remove(container)); cleanup.Run(() => DrawingTree.SetTemplateOwner(container, null)); cleanup.Dispose(container); }
        cleanup.ThrowIfAny();
    }
    private void Detach()
    {
        if (_notifications is not null) _notifications.PropertyChanged -= OwnerChanged;
        _notifications = null; _context = null; _template = null; ClearContainers();
    }
    protected override void OnDispose() { Detach(); base.OnDispose(); }
}

/// <summary>A generated radio choice; its model remains borrowed by the control.</summary>
[DrawingPseudoClasses("pointerover")]
public class DrawingRadioGroupItem : DrawingListBoxItem, IDrawingPointerInputOwner, IDrawingSemanticRadioElement
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingRadioGroupItem);
    public bool OwnsPointerInput => true;
    public static readonly BindableProperty<DrawingRadioGroupItem, DrawingRadioOptionType> OptionTypeProperty = BindableProperty<DrawingRadioGroupItem, DrawingRadioOptionType>.Create(nameof(OptionType), DrawingRadioOptionType.Default, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRadioGroupItem, DrawingRadioButtonStyle> ButtonStyleProperty = BindableProperty<DrawingRadioGroupItem, DrawingRadioButtonStyle>.Create(nameof(ButtonStyle), DrawingRadioButtonStyle.Outline, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingRadioGroupItem, DrawingRadioSize> SizeProperty = BindableProperty<DrawingRadioGroupItem, DrawingRadioSize>.Create(nameof(Size), DrawingRadioSize.Medium, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingRadioOptionType OptionType { get => GetValue(OptionTypeProperty); internal set => SetValue(OptionTypeProperty, value); }
    public DrawingRadioButtonStyle ButtonStyle { get => GetValue(ButtonStyleProperty); internal set => SetValue(ButtonStyleProperty, value); }
    public DrawingRadioSize Size { get => GetValue(SizeProperty); internal set => SetValue(SizeProperty, value); }
    private bool _hovered;
    public override void OnPointerEntered(PointerEventArgs? e = null) { base.OnPointerEntered(e); _hovered = true; NotifyStyleChanged(); }
    public override void OnPointerExited(PointerEventArgs? e = null) { base.OnPointerExited(e); _hovered = false; NotifyStyleChanged(); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (_hovered && IsInputEnabled) yield return "pointerover"; }
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.RadioButton;
    public bool? SemanticIsChecked => SemanticIsSelected;
    public IDrawingElement SemanticGroupScope => SemanticSelectionOwner is IDrawingElement owner ? owner : this;
    public string? SemanticGroupName => null;
    public override string? SemanticName => AutomationName ?? Item?.ToString();
}
