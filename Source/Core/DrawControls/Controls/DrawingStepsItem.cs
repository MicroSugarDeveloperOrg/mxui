using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Generated, lookless step presentation. Its source object and icon remain borrowed data.</summary>
[DrawingPseudoClasses("current", "pointerover")]
public class DrawingStepsItem : DrawingContentControl, IDrawingPointerInputOwner, IDrawingSemanticSelectionItemElement
{
    private static readonly BindablePropertyKey<DrawingStepsItem, object?> ItemKey = BindableProperty<DrawingStepsItem, object?>.CreateReadOnly(nameof(Item), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, object?> ItemProperty = ItemKey.BindableProperty;
    public object? Item => GetValue(ItemProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, int> ItemIndexKey = BindableProperty<DrawingStepsItem, int>.CreateReadOnly(nameof(ItemIndex), -1, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, int> ItemIndexProperty = ItemIndexKey.BindableProperty;
    public int ItemIndex => GetValue(ItemIndexProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, string> NumberTextKey = BindableProperty<DrawingStepsItem, string>.CreateReadOnly(nameof(NumberText), "", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, string> NumberTextProperty = NumberTextKey.BindableProperty;
    public string NumberText => GetValue(NumberTextProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, string?> TitleKey = BindableProperty<DrawingStepsItem, string?>.CreateReadOnly(nameof(Title), null, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.MeasureInTemplate);
    public static readonly BindableProperty<DrawingStepsItem, string?> TitleProperty = TitleKey.BindableProperty;
    public string? Title => GetValue(TitleProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, string?> DescriptionKey = BindableProperty<DrawingStepsItem, string?>.CreateReadOnly(nameof(Description), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, string?> DescriptionProperty = DescriptionKey.BindableProperty;
    public string? Description => GetValue(DescriptionProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, string?> SubTitleKey = BindableProperty<DrawingStepsItem, string?>.CreateReadOnly(nameof(SubTitle), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, string?> SubTitleProperty = SubTitleKey.BindableProperty;
    public string? SubTitle => GetValue(SubTitleProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, object?> IconKey = BindableProperty<DrawingStepsItem, object?>.CreateReadOnly(nameof(Icon), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, object?> IconProperty = IconKey.BindableProperty;
    public object? Icon => GetValue(IconProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, StepStatus> StatusKey = BindableProperty<DrawingStepsItem, StepStatus>.CreateReadOnly(nameof(Status), StepStatus.Wait, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, StepStatus> StatusProperty = StatusKey.BindableProperty;
    public StepStatus Status => GetValue(StatusProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, StepStatus> ConnectorStatusKey = BindableProperty<DrawingStepsItem, StepStatus>.CreateReadOnly(nameof(ConnectorStatus), StepStatus.Wait, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, StepStatus> ConnectorStatusProperty = ConnectorStatusKey.BindableProperty;
    public StepStatus ConnectorStatus => GetValue(ConnectorStatusProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> IsCurrentKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(IsCurrent), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, bool> IsCurrentProperty = IsCurrentKey.BindableProperty;
    public bool IsCurrent => GetValue(IsCurrentProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> IsLastKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(IsLast), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, bool> IsLastProperty = IsLastKey.BindableProperty;
    public bool IsLast => GetValue(IsLastProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> CanNavigateKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(CanNavigate), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, bool> CanNavigateProperty = CanNavigateKey.BindableProperty;
    public bool CanNavigate => GetValue(CanNavigateProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> IsStepEnabledKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(IsStepEnabled), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, bool> IsStepEnabledProperty = IsStepEnabledKey.BindableProperty;
    public bool IsStepEnabled => GetValue(IsStepEnabledProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> HasCustomContentKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(HasCustomContent), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, bool> HasCustomContentProperty = HasCustomContentKey.BindableProperty;
    public bool HasCustomContent => GetValue(HasCustomContentProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> HasIconKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(HasIcon), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, bool> HasIconProperty = HasIconKey.BindableProperty;
    public bool HasIcon => GetValue(HasIconProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> HasDescriptionKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(HasDescription), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, bool> HasDescriptionProperty = HasDescriptionKey.BindableProperty;
    public bool HasDescription => GetValue(HasDescriptionProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> HasSubTitleKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(HasSubTitle), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, bool> HasSubTitleProperty = HasSubTitleKey.BindableProperty;
    public bool HasSubTitle => GetValue(HasSubTitleProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, StepsSize> SizeKey = BindableProperty<DrawingStepsItem, StepsSize>.CreateReadOnly(nameof(Size), StepsSize.Medium, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, StepsSize> SizeProperty = SizeKey.BindableProperty;
    public StepsSize Size => GetValue(SizeProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, StepsType> TypeKey = BindableProperty<DrawingStepsItem, StepsType>.CreateReadOnly(nameof(Type), StepsType.Default, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, StepsType> TypeProperty = TypeKey.BindableProperty;
    public StepsType Type => GetValue(TypeProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, StepsVariant> VariantKey = BindableProperty<DrawingStepsItem, StepsVariant>.CreateReadOnly(nameof(Variant), StepsVariant.Filled, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, StepsVariant> VariantProperty = VariantKey.BindableProperty;
    public StepsVariant Variant => GetValue(VariantProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, StepsTitlePlacement> TitlePlacementKey = BindableProperty<DrawingStepsItem, StepsTitlePlacement>.CreateReadOnly(nameof(TitlePlacement), StepsTitlePlacement.Horizontal, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, StepsTitlePlacement> TitlePlacementProperty = TitlePlacementKey.BindableProperty;
    public StepsTitlePlacement TitlePlacement => GetValue(TitlePlacementProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, Orientation> OrientationKey = BindableProperty<DrawingStepsItem, Orientation>.CreateReadOnly(nameof(Orientation), Orientation.Horizontal, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, Orientation> OrientationProperty = OrientationKey.BindableProperty;
    public Orientation Orientation => GetValue(OrientationProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, double> ProgressKey = BindableProperty<DrawingStepsItem, double>.CreateReadOnly(nameof(Progress), 0d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, double> ProgressProperty = ProgressKey.BindableProperty;
    public double Progress => GetValue(ProgressProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, bool> HasProgressKey = BindableProperty<DrawingStepsItem, bool>.CreateReadOnly(nameof(HasProgress), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingStepsItem, bool> HasProgressProperty = HasProgressKey.BindableProperty;
    public bool HasProgress => GetValue(HasProgressProperty);
    private static readonly BindablePropertyKey<DrawingStepsItem, IDrawingDataTemplate?> IconTemplateKey = BindableProperty<DrawingStepsItem, IDrawingDataTemplate?>.CreateReadOnly(nameof(IconTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsItem, IDrawingDataTemplate?> IconTemplateProperty = IconTemplateKey.BindableProperty;
    public IDrawingDataTemplate? IconTemplate => GetValue(IconTemplateProperty);
    internal IDrawingStepsPresentationContext? OwnerContext { get; private set; }
    private IDrawingDataTemplate? _itemTemplate;
    private bool _hovered;
    internal override object? PresentationContent => _itemTemplate is null ? Title : Item;
    internal override IDrawingDataTemplate? PresentationTemplate => _itemTemplate;
    internal override bool IsPresentationBorrowedData => true;
    public bool OwnsPointerInput => CanNavigate;
    public override bool IsInputEnabled => base.IsInputEnabled && IsStepEnabled;
    internal void Update(IDrawingStepsPresentationContext context, DrawingStepState state, Orientation orientation)
    {
        OwnerContext = context; var owner = context.Owner;
        var template = owner.ItemTemplate;
        var refresh = !ReferenceEquals(template, _itemTemplate) || !ReferenceEquals(Item, state.Item) || Title != state.Info.Title;
        _itemTemplate = template;
        SetIfChanged(ItemKey, state.Item); SetIfChanged(ItemIndexKey, state.Index); DataContext = state.Item;
        SetIfChanged(NumberTextKey, ((long)state.Index + 1).ToString(CultureInfo.InvariantCulture));
        SetIfChanged(TitleKey, state.Info.Title); SetIfChanged(DescriptionKey, state.Info.Description); SetIfChanged(SubTitleKey, state.Info.SubTitle);
        SetIfChanged(IconKey, state.Info.Icon); SetIfChanged(IconTemplateKey, owner.IconTemplate);
        SetIfChanged(StatusKey, state.Status); SetIfChanged(ConnectorStatusKey, state.ConnectorStatus); SetIfChanged(IsCurrentKey, state.IsCurrent);
        SetIfChanged(CanNavigateKey, state.CanNavigate); SetIfChanged(IsLastKey, state.IsLast);
        if (IsStepEnabled != state.Info.IsEnabled)
        {
            SetValue(IsStepEnabledKey, state.Info.IsEnabled);
            NotifyDescendantInputStateChanged();
        }
        SetIfChanged(SizeKey, owner.Size); SetIfChanged(TypeKey, owner.Type); SetIfChanged(VariantKey, owner.Variant);
        SetIfChanged(HasCustomContentKey, template is not null); SetIfChanged(HasIconKey, state.Info.Icon is not null);
        SetIfChanged(HasDescriptionKey, !string.IsNullOrEmpty(state.Info.Description)); SetIfChanged(HasSubTitleKey, !string.IsNullOrEmpty(state.Info.SubTitle));
        SetOrientation(orientation);
        SetIfChanged(ProgressKey, owner.Percent ?? 0);
        SetIfChanged(HasProgressKey, owner.Percent is not null && state.IsCurrent && state.Status == StepStatus.Process && owner.Type == StepsType.Default);
        if (refresh) RefreshPresentation();
    }
    private void SetIfChanged<T>(BindablePropertyKey<DrawingStepsItem, T> key, T value)
    { if (!EqualityComparer<T>.Default.Equals(GetValue(key.BindableProperty), value)) SetValue(key, value); }
    internal void SetOrientation(Orientation orientation)
    {
        SetIfChanged(OrientationKey, orientation);
        SetIfChanged(TitlePlacementKey, OwnerContext?.Owner.Type == StepsType.Dot && orientation == Orientation.Horizontal
            ? StepsTitlePlacement.Vertical : OwnerContext?.Owner.TitlePlacement ?? StepsTitlePlacement.Horizontal);
    }
    public override void OnPointerEntered(PointerEventArgs? e = null) { base.OnPointerEntered(e); _hovered = true; NotifyStyleChanged(); }
    public override void OnPointerExited(PointerEventArgs? e = null) { base.OnPointerExited(e); _hovered = false; NotifyStyleChanged(); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsCurrent) yield return "current"; if (_hovered && CanNavigate) yield return "pointerover"; }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ListItem;
    public string? SemanticName => $"{NumberText}. {Title}; {Status}; {SubTitle} {Description}";
    public bool IsSemanticEnabled => IsInputEnabled && IsStepEnabled && (OwnerContext?.Owner.IsNavigationEnabled != true || CanNavigate);
    public bool InvokeSemantic() => OwnerContext?.RequestNavigation(ItemIndex) == true;
    public IDrawingSemanticSelectionElement? SemanticSelectionOwner => OwnerContext?.Owner as IDrawingSemanticSelectionElement;
    public int SemanticItemIndex => ItemIndex;
    public bool SemanticIsSelected => IsCurrent;
    public bool SelectSemantic(bool selected, bool addToSelection = false) => selected && !addToSelection && InvokeSemantic();
    protected override void OnDispose() { OwnerContext = null; _itemTemplate = null; SetIfChanged(ItemKey, null); DataContext = null; base.OnDispose(); }
}
