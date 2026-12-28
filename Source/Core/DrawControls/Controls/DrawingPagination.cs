using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless, bounded page navigation. At most nine numbered/jump buttons,
/// independent of total item count; no data enumeration, requests or private timer.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Pages", typeof(IDrawingPaginationPresenter), DrawingTemplatePartRequirement.Required, CompatibleType = typeof(DrawingStack))]
[DrawingTemplatePart("PART_Previous", typeof(IDrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Next", typeof(IDrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Go", typeof(IDrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Summary", typeof(IDrawingTextBlock), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_PageSize", typeof(IDrawingListBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Jump", typeof(IDrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("show-total", "simple")]
public partial class DrawingPagination : DrawingTemplatedControl, IDrawingPagination, IDrawingSemanticElement
{
    public static readonly BindableProperty<DrawingPagination, int> TotalItemsProperty = BindableProperty<DrawingPagination, int>.Create(nameof(TotalItems), 0,
        validateValue: static (_, value) => value >= 0, propertyChanged: static (pager, _, _) => pager.Synchronize());
    public static readonly BindableProperty<DrawingPagination, int> PageSizeProperty = BindableProperty<DrawingPagination, int>.Create(nameof(PageSize), 10,
        validateValue: static (_, value) => value > 0, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (pager, _, _) => { pager._pageSizeSnapshot = null; pager.Synchronize(); });
    public static readonly BindableProperty<DrawingPagination, int> CurrentPageProperty = BindableProperty<DrawingPagination, int>.Create(nameof(CurrentPage), 1,
        coerceValue: static (pager, value) => Math.Max(1, Math.Min(pager.CalculatePageCount(), value)), defaultBindingMode: BindingMode.TwoWay,
        propertyChanged: static (pager, _, _) => pager.Synchronize());
    private static readonly BindablePropertyKey<DrawingPagination, int> PageCountKey = BindableProperty<DrawingPagination, int>.CreateReadOnly(nameof(PageCount), 1);
    public static readonly BindableProperty<DrawingPagination, int> PageCountProperty = PageCountKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingPagination, bool> CanGoPreviousKey = BindableProperty<DrawingPagination, bool>.CreateReadOnly(nameof(CanGoPrevious), false);
    private static readonly BindablePropertyKey<DrawingPagination, bool> CanGoNextKey = BindableProperty<DrawingPagination, bool>.CreateReadOnly(nameof(CanGoNext), false);
    public static readonly BindableProperty<DrawingPagination, bool> CanGoPreviousProperty = CanGoPreviousKey.BindableProperty;
    public static readonly BindableProperty<DrawingPagination, bool> CanGoNextProperty = CanGoNextKey.BindableProperty;
    public bool CanGoPrevious => GetValue(CanGoPreviousProperty);
    public bool CanGoNext => GetValue(CanGoNextProperty);
    public static readonly BindableProperty<DrawingPagination, bool> IsSimpleProperty = Flag(nameof(IsSimple), false);
    public static readonly BindableProperty<DrawingPagination, bool> ShowSizeChangerProperty = Flag(nameof(ShowSizeChanger), false);
    public static readonly BindableProperty<DrawingPagination, bool> ShowQuickJumperProperty = Flag(nameof(ShowQuickJumper), false);
    public static readonly BindableProperty<DrawingPagination, bool> ShowTotalProperty = Flag(nameof(ShowTotal), false);
    public static readonly BindableProperty<DrawingPagination, bool> ShowLessItemsProperty = Flag(nameof(ShowLessItems), false);
    public bool ShowLessItems { get => GetValue(ShowLessItemsProperty); set => SetValue(ShowLessItemsProperty, value); }
    private static BindableProperty<DrawingPagination, bool> Flag(string name, bool value) => BindableProperty<DrawingPagination, bool>.Create(name, value, propertyChanged: static (pager, _, _) => pager.Synchronize());
    public static readonly BindableProperty<DrawingPagination, string?> AutomationNameProperty =
        BindableProperty<DrawingPagination, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Group;
    public string? SemanticName => AutomationName ?? DrawingControlText.Get(this, "Pagination.Navigation");
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public int TotalItems { get => GetValue(TotalItemsProperty); set => SetValue(TotalItemsProperty, value); }
    public int PageSize { get => GetValue(PageSizeProperty); set => SetValue(PageSizeProperty, value); }
    public int CurrentPage { get => GetValue(CurrentPageProperty); set => SetValue(CurrentPageProperty, value); }
    public int PageCount => GetValue(PageCountProperty);
    public bool IsSimple { get => GetValue(IsSimpleProperty); set => SetValue(IsSimpleProperty, value); }
    public bool ShowSizeChanger { get => GetValue(ShowSizeChangerProperty); set => SetValue(ShowSizeChangerProperty, value); }
    public bool ShowQuickJumper { get => GetValue(ShowQuickJumperProperty); set => SetValue(ShowQuickJumperProperty, value); }
    public bool ShowTotal { get => GetValue(ShowTotalProperty); set => SetValue(ShowTotalProperty, value); }
    public ObservableCollection<int> PageSizeOptions { get; } = new() { 10, 20, 50, 100 };
    public event EventHandler<PaginationChangedEventArgs>? PageChanged;
    private IDrawingPaginationPresenter? _pages;
    private PaginationContext? _context;
    private DrawingPresenterAttachment? _presentation;
    private DrawingPaginationAuxiliaryPresentation? _auxiliary;
    private bool _synchronizing;
    private bool _synchronizeAgain;
    private int _templateVersion;
    private int[]? _pageSizeSnapshot;
    private int _lastPage = 1;
    private int _lastSize = 10;
    public DrawingPagination()
    {
        RegisterControlTextRefresh(Synchronize);
        Focusable = true; PageSizeOptions.CollectionChanged += SizesChanged;
    }
    internal bool OwnsPageButton(DrawingPaginationPageButton button) =>
        _pages is DrawingPaginationPresenter presenter && presenter.OwnsButton(button);

    private bool IsPageNavigationSource(IDrawingElement? source) =>
        ReferenceEquals(source, this) || source is DrawingPaginationPageButton page && OwnsPageButton(page) ||
        _auxiliary?.OwnsNavigationButton(source) == true;

    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingPagination));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingPagination));
    public static readonly RoutedCommand PreviousPageCommand = new("PreviousPage", typeof(DrawingPagination));
    public static readonly RoutedCommand NextPageCommand = new("NextPage", typeof(DrawingPagination));
    public static readonly RoutedCommand FirstPageCommand = new("FirstPage", typeof(DrawingPagination));
    public static readonly RoutedCommand LastPageCommand = new("LastPage", typeof(DrawingPagination));
    static DrawingPagination() => ControlKeyMap.Register<DrawingPagination>(
        static (owner, key, source, action) => { if (owner.IsPageNavigationSource(source)) owner.HandleKey(key, action); },
        GestureModifiers.None,
        (Key.Left, MoveLeftCommand),
        (Key.Right, MoveRightCommand),
        (Key.PageUp, PreviousPageCommand),
        (Key.PageDown, NextPageCommand),
        (Key.Home, FirstPageCommand),
        (Key.End, LastPageCommand));

    private void HandleKey(KeyEventArgs args, Key action)
    {
        if (IsDisposed || args.Handled || args.IsComposing || !IsInputEnabled) return;
        var target = DrawingFlowLayout.LogicalKey(this, action) switch { Key.Left or Key.PageUp => Math.Max(1, CurrentPage - 1), Key.Right or Key.PageDown => CurrentPage == PageCount ? CurrentPage : CurrentPage + 1, Key.Home => 1, Key.End => PageCount, _ => 0 };
        if (target > 0) { NavigateTo(target); args.Handled = true; }
    }
    private int CalculatePageCount() => TotalItems == 0 ? 1 : 1 + (TotalItems - 1) / PageSize;
    public bool NavigateTo(int page)
    { if (IsDisposed || !IsInputEnabled || page < 1 || page > PageCount) return false; CurrentPage = page; return !IsDisposed; }
    private void Synchronize()
    {
        if (IsDisposed) return;
        if (_synchronizing) { _synchronizeAgain = true; return; }
        _synchronizing = true;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = DrawingStyles.BeginUpdate();
            SetValue(PageCountKey, CalculatePageCount()); if (IsDisposed) return;
            ReCoerceValue(CurrentPageProperty); if (IsDisposed) return;
            UpdateParts();
        }
        finally { _synchronizing = false; }
        if (_synchronizeAgain && !IsDisposed) { _synchronizeAgain = false; Synchronize(); }
        if (!IsDisposed && (_lastPage != CurrentPage || _lastSize != PageSize))
        { var args = new PaginationChangedEventArgs(_lastPage, CurrentPage, _lastSize, PageSize); _lastPage = CurrentPage; _lastSize = PageSize; PageChanged?.Invoke(this, args); }
    }
    private void UpdateParts()
    {
        var version = _templateVersion;
        var scene = VisualRoot as IDrawingScene;
        var focused = scene?.FocusedElement;
        var pageFocused = focused is DrawingPaginationPageButton page && OwnsPageButton(page);
        var stepFocused = _auxiliary?.OwnsNavigationButton(focused) == true;
        bool Live() => !IsDisposed && version == _templateVersion;
        SetValue(CanGoPreviousKey, CurrentPage > 1); if (!Live()) return;
        SetValue(CanGoNextKey, CurrentPage < PageCount); if (!Live()) return;
        _context?.InvalidatePlan();
        _auxiliary?.Synchronize(); if (!Live()) return;
        _pages?.Synchronize();
        if (!Live()) return;
        RefreshPaginationCommands();
        if (Live() && scene is not null && (scene.FocusedElement is null || ReferenceEquals(scene.FocusedElement, focused)) &&
            (pageFocused || stepFocused && focused is { IsInputEnabled: false }) &&
            (_pages is not DrawingPaginationPresenter presenter || !presenter.FocusCurrentPage()))
            Focus();
    }
    private void SizesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) { _pageSizeSnapshot = null; Synchronize(); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs args)
    {
        base.OnApplyTemplate(args);
        _templateVersion++;
        var part = args.NameScope.Find("PART_Pages");
        var presenter = part as IDrawingPaginationPresenter;
        if (presenter is null && part is DrawingStack stack)
        { presenter = new DrawingLegacyPaginationPresenter(stack); OwnTemplateElement(presenter); }
        if (presenter is not null && part is not null)
        {
            var context = new PaginationContext(this); _context = context; _pages = presenter;
            var attachment = DrawingPresenterAttachment.Attach(this, part, () =>
            {
                if (ReferenceEquals(_context, context)) { _context = null; _pages = null; _presentation = null; }
                context.Dispose(); var auxiliary = _auxiliary; _auxiliary = null; auxiliary?.Dispose();
            }, () => presenter.Attach(context));
            if (context.IsActive)
            {
                _presentation = attachment;
                var auxiliary = new DrawingPaginationAuxiliaryPresentation(context, args.NameScope);
                _auxiliary = auxiliary; RegisterTemplateCleanup(auxiliary);
                try { auxiliary.Activate(); }
                catch (Exception error)
                { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(attachment.Dispose); cleanup.ThrowIfAny(); }
            }
            else attachment.Dispose();
        }
        Synchronize();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs args)
    {
        _templateVersion++;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(_presentation); _presentation = null;
        _pages = null;
        cleanup.Run(() => base.OnTemplateRemoving(args)); cleanup.ThrowIfAny();
    }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsSimple) yield return "simple"; if (ShowTotal) yield return "show-total"; }
    protected override void OnDispose() { PageSizeOptions.CollectionChanged -= SizesChanged; base.OnDispose(); }
}
