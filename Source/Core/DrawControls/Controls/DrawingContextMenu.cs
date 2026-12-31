using System.Collections;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless popup whose Items are explicit menu nodes. Coordinates passed to Open are target-local.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingMenuPresenter), DrawingTemplatePartRequirement.Required)]
public partial class DrawingContextMenu : DrawingPopup, IDrawingContextMenu
{
    internal IDrawingDataTemplate? SourceTemplate { get; set; }
    private static readonly object AttachedTargetProvider = new();

    protected override bool DeferTemplateApplication => !IsOpen && VisualParent is null && LogicalParent is not null;
    public DrawingMenuItemCollection Items { get; }
    IDrawingElementCollection IDrawingContextMenu.Items => Items;
    private DrawingPresenterAttachment? _presentation;
    private readonly DrawingMenuItemsSource _sourceBinding;
    public static readonly BindableProperty<DrawingContextMenu, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingContextMenu, IEnumerable?>.Create(nameof(ItemsSource), null,
            validateValue: static (menu, source) => menu._sourceBinding?.CanAccept(source) ?? true,
            propertyChanged: static (menu, _, _) => menu._sourceBinding?.SourceChanged());
    public static readonly BindableProperty<DrawingContextMenu, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingContextMenu, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
            propertyChanged: static (menu, _, _) => menu._sourceBinding?.Refresh());
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public void RefreshItems() => _sourceBinding.Refresh();
    internal Point? TargetPoint { get; private set; }
    public override Point? PlacementAnchor => TargetPoint;
    public DrawingContextMenu()
    {
        Items = new(this); _sourceBinding = new(this, Items, () => ItemsSource, () => ItemTemplate);
        MatchTargetWidth = false; MaxPopupHeight = 480;
        Opened += (_, _) => { if (FocusOnOpen) DrawingMenuNavigation.FocusEdge(Items, false); };
        Closing += (_, _) => DrawingMenuNavigation.CloseItems(Items);
        Closed += (_, _) => DrawingMenuNavigation.CloseItems(Items);
    }
    protected virtual bool FocusOnOpen => true;
    public override bool TakesFocusOnOpen => FocusOnOpen;
    public override void OnLogicalParentChanged(DrawingParentChangedEventArgs e)
    {
        if (!IsDisposed && e.NewParent is IDrawingContextMenuHost host && ReferenceEquals(host.ContextMenu, this))
            SetValueFromProvider(PlacementTargetProperty, e.NewParent, BindableValuePriority.Theme, AttachedTargetProvider);
        else if (!IsDisposed)
            ClearValueFromProvider(PlacementTargetProperty, AttachedTargetProvider);
        base.OnLogicalParentChanged(e);
    }

    /// <summary>Opens the menu for a target element.</summary>
    /// <param name="target">The element that owns the menu while it is open, also for its theme and data.</param>
    /// <param name="position">A point in the target, or null for the usual place beside it.</param>
    /// <returns>False when nothing was opened: the target is not in a loaded scene, is disposed, hidden or not enabled.
    /// Without a window, as in a test, use Mxui.Headless or call <c>scene.OnLoaded()</c> first.</returns>
    public virtual bool Open(IDrawingElement target, Point? position = null)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingContextMenu));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (target.IsDisposed || !target.IsVisible || !target.IsInputEnabled || DrawingTree.GetVisualRoot(target) is not IDrawingPopupHost scene || scene.IsDisposed) return false;
        if (position is { } point && (!DrawingRangeBase.Finite(point.X) || !DrawingRangeBase.Finite(point.Y))) throw new ArgumentOutOfRangeException(nameof(position));
        Close(false);
        // Opening at the attached target leaves its default contribution in place.
        // It can then follow the menu to another owner without leaving a local value.
        if (!ReferenceEquals(PlacementTarget, target)) PlacementTarget = target;
        Placement = position is null ? DefaultOpenPlacement : PopupPlacement.Relative;
        TargetPoint = position; HorizontalOffset = VerticalOffset = 0;
        IsOpen = true; return MountedHost is not null;
    }
    protected virtual PopupPlacement DefaultOpenPlacement => PopupPlacement.Bottom;
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<IDrawingMenuPresenter>("PART_ItemsPresenter") is { } presenter)
        {
            var context = new DrawingMenuPresentationContext(Items, Orientation.Vertical);
            _presentation = DrawingPresenterAttachment.Attach(this, presenter, context.Dispose, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var presentation = _presentation; _presentation = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => Close(false));
        cleanup.Dispose(presentation);
        cleanup.Run(() => base.OnTemplateRemoving(e));
        cleanup.ThrowIfAny();
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Dispose(_presentation); _presentation = null; cleanup.Run(_sourceBinding.Dispose); cleanup.Run(Items.Clear);
        cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny();
    }
}
