using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed header/content with a replaceable disclosure template.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Header", typeof(IDrawingElement), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ExpandIcon", typeof(IDrawingElement), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("down", "expanded", "left", "right", "up")]
public partial class DrawingExpander : DrawingContentControl, IDrawingExpander, IDrawingSemanticToggleElement, IDrawingSemanticExpandCollapseElement
{
    public static readonly BindableProperty<DrawingExpander, string?> AutomationNameProperty =
        BindableProperty<DrawingExpander, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Expander;
    public string? SemanticName => AutomationName ?? Header as string;
    public bool IsSemanticEnabled => IsInputEnabled && Trigger != DisclosureTrigger.Disabled && (Trigger != DisclosureTrigger.Icon || ShowExpandIcon) && (ToggleCommand?.CanExecute(ToggleCommandParameter) ?? true);
    public bool? SemanticIsChecked => IsExpanded;
    public DrawingSemanticExpansionState SemanticExpansionState => IsExpanded ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded)
    {
        if (IsExpanded == expanded) return !IsDisposed;
        return Toggle() && IsExpanded == expanded;
    }
    public bool InvokeSemantic()
    {
        return Toggle();
    }
    public static readonly BindableProperty<DrawingExpander, object?> HeaderProperty =
        BindableProperty<DrawingExpander, object?>.Create(nameof(Header), null,
            validateValue: static (c, value) => CanAcceptSlot(c, value, c.Header),
            propertyChanged: static (c, old, value) => c.ChangeHeader(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingExpander, IDrawingDataTemplate?> HeaderTemplateProperty =
        BindableProperty<DrawingExpander, IDrawingDataTemplate?>.Create(nameof(HeaderTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingExpander, bool> IsExpandedProperty =
        BindableProperty<DrawingExpander, bool>.Create(nameof(IsExpanded), false,
            coerceValue: static (c, expanded) => expanded != c.IsExpanded && c.CancelExpansionChange(expanded) ? !expanded : expanded,
            propertyChanged: static (c, _, expanded) => c.ExpansionChanged(expanded),
            defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingExpander, ExpandDirection> ExpandDirectionProperty =
        BindableProperty<DrawingExpander, ExpandDirection>.Create(nameof(ExpandDirection), ExpandDirection.Down,
            validateValue: static (_, value) => value is ExpandDirection.Down or ExpandDirection.Up or ExpandDirection.Left or ExpandDirection.Right,
            options: BindablePropertyOptions.AffectsMeasure);
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public IDrawingDataTemplate? HeaderTemplate { get => GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }
    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public ExpandDirection ExpandDirection { get => GetValue(ExpandDirectionProperty); set => SetValue(ExpandDirectionProperty, value); }
    public static readonly BindableProperty<DrawingExpander, DisclosureTrigger> TriggerProperty = BindableProperty<DrawingExpander, DisclosureTrigger>.Create(nameof(Trigger), DisclosureTrigger.Header, validateValue: static (_, v) => v >= DisclosureTrigger.Header && v <= DisclosureTrigger.Disabled);
    public static readonly BindableProperty<DrawingExpander, bool> ShowExpandIconProperty = BindableProperty<DrawingExpander, bool>.Create(nameof(ShowExpandIcon), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingExpander, DisclosureIconPlacement> IconPlacementProperty = BindableProperty<DrawingExpander, DisclosureIconPlacement>.Create(nameof(IconPlacement), DisclosureIconPlacement.Start, validateValue: static (_, v) => v is DisclosureIconPlacement.Start or DisclosureIconPlacement.End, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingExpander, ICommand?> ToggleCommandProperty = BindableProperty<DrawingExpander, ICommand?>.Create(nameof(ToggleCommand), null);
    public static readonly BindableProperty<DrawingExpander, object?> ToggleCommandParameterProperty = BindableProperty<DrawingExpander, object?>.Create(nameof(ToggleCommandParameter), null);
    public DisclosureTrigger Trigger { get => GetValue(TriggerProperty); set => SetValue(TriggerProperty, value); }
    public bool ShowExpandIcon { get => GetValue(ShowExpandIconProperty); set => SetValue(ShowExpandIconProperty, value); }
    public DisclosureIconPlacement IconPlacement { get => GetValue(IconPlacementProperty); set => SetValue(IconPlacementProperty, value); }
    public ICommand? ToggleCommand { get => GetValue(ToggleCommandProperty); set => SetValue(ToggleCommandProperty, value); }
    public object? ToggleCommandParameter { get => GetValue(ToggleCommandParameterProperty); set => SetValue(ToggleCommandParameterProperty, value); }
    public event EventHandler? Expanded;
    public event EventHandler? Collapsed;
    private IDrawingElement? _headerPart;
    private IDrawingElement? _iconPart;
    private readonly IDisposable _press;
    private void ExpansionChanged(bool expanded)
    {
        // Return focus before template bindings hide the body. Do not reclaim
        // focus from an external command/button, or from application callbacks.
        if (!expanded && VisualRoot is IDrawingScene { FocusedElement: { } focused } &&
            TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter") is { } body &&
            DrawingInputOwnership.IsWithin(focused, body)) Focus();
        if (expanded) AnimateExpansion(); else StopExpansionTransition();
        (expanded ? Expanded : Collapsed)?.Invoke(this, EventArgs.Empty);
    }
    public DrawingExpander()
    {
        Focusable = true;
        _press = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (args.Handled || !IsInputEnabled || args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left) return;
            // Passive containers do not claim empty padding in scene hit testing.
            // A hit falling back to this owner can still be inside its header;
            // use the named part's real transformed/clipped geometry, not the
            // full Expander bounds or a hard-coded header rectangle.
            if (ReferenceEquals(args.OriginalSource, this))
            {
                var part = Trigger == DisclosureTrigger.Icon ? _iconPart : _headerPart;
                if (part is not null && CanHitTemplatePart(part) &&
                    DrawingTree.GetVisualRoot(this) is { } root && args.GetPosition(root) is Point point &&
                    DrawingVisualGeometry.ContainsPoint(root, part, point))
                { Focus(); args.Handled = Toggle(); }
                return;
            }
            for (var element = args.OriginalSource; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
            {
                if (element is IDrawingPointerInputOwner || element.Focusable) return;
                if (ReferenceEquals(element, Trigger == DisclosureTrigger.Icon ? _iconPart : _headerPart)) { Focus(); args.Handled = Toggle(); return; }
            }
        });
    }
    private bool CanHitTemplatePart(IDrawingElement part)
    {
        // Geometry alone does not include the scene's ancestor input gates.
        for (IDrawingElement? element = part; element is not null; element = element.VisualParent)
        {
            if (element.IsDisposed || !element.IsVisible || !element.IsHitTestVisible || !element.IsInputEnabled) return false;
            if (ReferenceEquals(element, this)) return true;
        }
        return false;
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _headerPart = e.NameScope.Find<IDrawingElement>("PART_Header"); _iconPart = e.NameScope.Find<IDrawingElement>("PART_ExpandIcon"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _headerPart = _iconPart = null; base.OnTemplateRemoving(e); }
    /// <summary>Expands or collapses the focused expander. Default gestures: Space and Enter.</summary>
    public static readonly RoutedCommand ToggleExpandedCommand = new("ToggleExpanded", typeof(DrawingExpander));
    static DrawingExpander()
    {
        CommandManager.RegisterClassCommandBinding(typeof(DrawingExpander), new CommandBinding(ToggleExpandedCommand,
            static (_, e) => ((DrawingExpander)e.Source).Toggle(),
            // Only the focused expander itself: Space in a focused child is not a request to toggle.
            static (_, e) => e.CanExecute = ReferenceEquals(e.Source, e.Target) && ((DrawingExpander)e.Source).IsInputEnabled));
        InputDefaults.Register(typeof(DrawingExpander), static () => new InputBinding[]
        {
            new KeyBinding { Gesture = new KeyGesture(Key.Space), Command = ToggleExpandedCommand },
            new KeyBinding { Gesture = new KeyGesture(Key.Return), Command = ToggleExpandedCommand },
        });
    }
    private bool Toggle()
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || Trigger == DisclosureTrigger.Disabled || Trigger == DisclosureTrigger.Icon && !ShowExpandIcon || ToggleCommand?.CanExecute(ToggleCommandParameter) == false) return false;
        var old = IsExpanded; ToggleCommand?.Execute(ToggleCommandParameter);
        if (IsDisposed) return false;
        if (IsExpanded == old) IsExpanded = !old;
        return IsExpanded != old;
    }
    private void ChangeHeader(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= HeaderDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += HeaderDisposed; }
    }
    private void HeaderDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Header, sender)) Header = null; }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsExpanded) yield return "expanded";
        // Expander :up / :down / :left / :right
        yield return ExpandDirection switch { ExpandDirection.Up => "up", ExpandDirection.Left => "left", ExpandDirection.Right => "right", _ => "down" };
    }
    protected override bool IsPseudoClassSource(BindableProperty property) => property == ExpandDirectionProperty || base.IsPseudoClassSource(property);
    protected override void OnDispose()
    { StopExpansionTransition(); _press.Dispose(); if (Header is IDrawingElement header) header.Disposed -= HeaderDisposed; base.OnDispose(); }
}
