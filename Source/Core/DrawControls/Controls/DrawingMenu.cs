using System.Collections;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless scene-local menu bar. Explicit nodes are borrowed, not native menu items.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingMenuPresenter), DrawingTemplatePartRequirement.Required)]
public partial class DrawingMenu : DrawingTemplatedControl, IDrawingMenu, IDrawingInputSessionSource, IDrawingSequentialFocusScope
{
    public DrawingMenuItemCollection Items { get; }
    IDrawingElementCollection IDrawingMenu.Items => Items;
    private DrawingPresenterAttachment? _presentation;
    private readonly DrawingMenuItemsSource _sourceBinding;
    public static readonly BindableProperty<DrawingMenu, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingMenu, IEnumerable?>.Create(nameof(ItemsSource), null,
            validateValue: static (menu, source) => menu._sourceBinding?.CanAccept(source) ?? true,
            propertyChanged: static (menu, _, _) => menu._sourceBinding?.SourceChanged());
    public static readonly BindableProperty<DrawingMenu, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingMenu, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
            propertyChanged: static (menu, _, _) => menu._sourceBinding?.Refresh());
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public void RefreshItems() => _sourceBinding.Refresh();
    internal IDrawingElement? PreviousFocus { get; private set; }
    internal bool HasKeyboardSession { get; private set; }
    public IDrawingInputSession InputSession { get; }
    public DrawingMenu()
    { Items = new(this); _sourceBinding = new(this, Items, () => ItemsSource, () => ItemTemplate); InputSession = new MenuInputSession(this); }
    internal void BeginSession()
    {
        var scene = VisualRoot as IDrawingScene;
        if (PreviousFocus is null && scene?.FocusedElement is { } focus && !DrawingMenuNavigation.BelongsTo(focus, this)) PreviousFocus = focus;
    }
    public void Close() => Close(true);
    public void LeaveSequentialFocusScope() => Close(false);
    internal void Close(bool restoreFocus, bool onlySuppressHoveredHeaders = false, DrawingMenuItem? nativeTrigger = null,
        bool restoreNativeActivation = false)
    {
        var active = DrawingMenuNavigation.Candidates(Items).FirstOrDefault(item => item.OwnsMenuFocus);
        var ownsFocus = active is not null || nativeTrigger is not null;
        var scene = VisualRoot as DrawingScene;
        var focusVersion = scene?.TemplateFocusVersion;
        HasKeyboardSession = false;
        IsOverflowOpen = false;
        // Re-entering a menu after Tab can start without an external PreviousFocus.
        // Return to its active header instead of leaving focus on a retiring popup.
        var focus = nativeTrigger ?? PreviousFocus ?? active; PreviousFocus = null;
        foreach (var item in Items.OfType<DrawingMenuItem>())
            if (item.IsSubMenuOpen) item.SuppressHoverOpenUntilExit(onlySuppressHoveredHeaders);
        DrawingMenuNavigation.CloseItems(Items);
        var current = (VisualRoot as IDrawingScene)?.FocusedElement;
        var canRestore = nativeTrigger is not null
            ? scene?.TemplateFocusVersion == focusVersion
            : current is null || DrawingMenuNavigation.BelongsTo(current, this);
        // Retaining the current header is not a new focus/reveal request.
        // In particular, menu cleanup must not undo manual scrolling.
        if (!restoreFocus || !ownsFocus || focus is not { IsDisposed: false } ||
            !ReferenceEquals(DrawingTree.GetVisualRoot(focus), VisualRoot)) return;
        if (!ReferenceEquals(current, focus))
        {
            if (canRestore) focus.Focus();
        }
        else if (restoreNativeActivation && scene is { IsFocused: false } && scene.TemplateFocusVersion == focusVersion)
            scene.Focus(); // Keyboard activation retired the native host; retain the existing element without scrolling.
    }
    private sealed class MenuInputSession(DrawingMenu owner) : IDrawingInputSession
    {
        public KeyGesture ActivationGesture => new(Key.F10);
        public void EnterFocus(IDrawingElement target)
        { if (DrawingMenuNavigation.BelongsTo(target, owner)) owner.BeginSession(); }
        public bool TryActivate(KeyEventArgs args)
        {
            if (owner.IsDisposed || !owner.IsVisible || !owner.IsInputEnabled || owner.VisualRoot is not IDrawingScene scene ||
                !ActivationGesture.Matches(args)) return false;
            if (!args.IsRepeat)
            {
                if (DrawingMenuNavigation.BelongsTo(scene.FocusedElement, owner)) owner.Close();
                else
                {
                    owner.BeginSession();
                    owner.HasKeyboardSession = true;
                    if (scene is DrawingElement root) DrawingAccessKeyHandler.SetShowAccessKey(root, true);
                    DrawingMenuNavigation.FocusEdge(owner.Items, false);
                }
            }
            return true;
        }
        public void Cancel() => owner.Close(false, onlySuppressHoveredHeaders: true);
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<IDrawingMenuPresenter>("PART_ItemsPresenter") is { } presenter)
        {
            var context = new DrawingMenuPresentationContext(Items, Orientation.Horizontal, this);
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
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { if (e.OldRoot is not null) Close(false); base.OnVisualRootChanged(e); }
    protected override void OnEffectiveInputStateChanged() { if (!IsInputEnabled) Close(false); base.OnEffectiveInputStateChanged(); }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => Close(false)); cleanup.Dispose(_presentation); _presentation = null; cleanup.Run(_sourceBinding.Dispose);
        cleanup.Run(Items.Clear); cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny();
    }
}
