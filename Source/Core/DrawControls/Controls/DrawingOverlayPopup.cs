using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless scene overlay with viewport placement, dismissal and modal keyboard focus.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_CloseButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingOverlayPopup : DrawingPopup, IDrawingViewportPopupPresentation, IDrawingPresentationClip
{
    private Rect? _viewportClip;
    internal void SetViewportClip(Rect? viewport)
    {
        if (_viewportClip == viewport) return;
        _viewportClip = viewport;
        if (!IsDisposed) InvalidatePresentation();
    }
    Rect? IDrawingPresentationClip.PresentationClip
    {
        get
        {
            var composition = CompositionVisual is { IsDisposed: false } visual ? visual.Clip : null;
            if (_viewportClip is not { } viewport) return composition;
            var local = viewport.Offset(-LayoutRect.X, -LayoutRect.Y);
            var transform = DrawingPresentation.GetTransform(this);
            if (!transform.IsIdentity) local = DrawingEffectBounds.Transform(transform.Inverse(), local);
            return composition is { } clip ? WindowEnvironmentSnapshot.Intersect(local, clip) : local;
        }
    }
    public override DrawingPopupPresentationMode PresentationMode
    { get => GetValueSource(PresentationModeProperty) is ValueSource.Default or ValueSource.Inherited ? DrawingPopupPresentationMode.Scene : base.PresentationMode; set => base.PresentationMode = value; }
    public static readonly BindableProperty<DrawingOverlayPopup, object?> TitleProperty =
        BindableProperty<DrawingOverlayPopup, object?>.Create(nameof(Title), null,
            validateValue: static (popup, value) => CanAcceptSlot(popup, value, popup.Title),
            propertyChanged: static (popup, old, value) => popup.ChangeTitle(old, value),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingOverlayPopup, IDrawingDataTemplate?> TitleTemplateProperty =
        BindableProperty<DrawingOverlayPopup, IDrawingDataTemplate?>.Create(nameof(TitleTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingOverlayPopup, bool> IsModalProperty =
        BindableProperty<DrawingOverlayPopup, bool>.Create(nameof(IsModal), true, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingOverlayPopup, bool> IsCloseButtonVisibleProperty =
        BindableProperty<DrawingOverlayPopup, bool>.Create(nameof(IsCloseButtonVisible), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingOverlayPopup, Brush?> MaskBrushProperty =
        BindableProperty<DrawingOverlayPopup, Brush?>.Create(nameof(MaskBrush), null,
            propertyChanged: static (popup, _, _) => popup.MountedHost?.InvalidateVisual(),
            options: BindablePropertyOptions.AffectsRender);
    public object? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public IDrawingDataTemplate? TitleTemplate { get => GetValue(TitleTemplateProperty); set => SetValue(TitleTemplateProperty, value); }
    public bool IsModal { get => GetValue(IsModalProperty); set => SetValue(IsModalProperty, value); }
    public bool IsCloseButtonVisible { get => GetValue(IsCloseButtonVisibleProperty); set => SetValue(IsCloseButtonVisibleProperty, value); }
    public Brush? MaskBrush { get => GetValue(MaskBrushProperty); set => SetValue(MaskBrushProperty, value); }
    public virtual string? StackGroup => null;
    public virtual double StackGap => 16;
    private Command? _closeCommand;
    public System.Windows.Input.ICommand CloseCommand => _closeCommand ??= new Command(() => { if (!IsDisposed && IsOpen) Close(); }, () => !IsDisposed && IsOpen && !IsClosing);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == IsOpenProperty) _closeCommand?.RaiseCanExecuteChanged(); }
    private DrawingButton? _closeButton;
    private void ChangeTitle(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= TitleDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += TitleDisposed; }
    }
    private void TitleDisposed(object? sender, EventArgs args) { if (ReferenceEquals(Title, sender)) Title = null; }
    public DrawingOverlayPopup()
    {
        MatchTargetWidth = false; MaxPopupHeight = double.MaxValue;
        Opened += (_, _) => { if (IsModal) FocusInitial(); };
        Closed += (_, _) => ResetMove();
    }
    public bool Show(IDrawingElement target)
    {
        if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (target.IsDisposed || !target.IsInputEnabled || DrawingTree.GetVisualRoot(target) is not IDrawingPopupHost) return false;
        for (var ancestor = target; ancestor is not null; ancestor = ancestor.VisualParent)
            if (!ancestor.IsVisible) return false;
        try { PlacementTarget = target; IsOpen = true; }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(() => Close(false)); cleanup.ThrowIfAny(); throw;
        }
        if (MountedHost is not null) return true;
        Close(false); return false;
    }
    public virtual Rect PlaceInViewport(Size viewport, double stackOffset)
    {
        var desired = MeasureForPlacement(viewport.Width, viewport.Height, fitOverlayContent: true);
        var width = Math.Min(viewport.Width, desired.Width); var height = Math.Min(viewport.Height, desired.Height);
        return new Rect((viewport.Width - width) / 2, (viewport.Height - height) / 2, width, height);
    }
    protected virtual void FocusInitial() => FocusableParts().FirstOrDefault()?.Focus();
    protected IEnumerable<IDrawingElement> FocusableParts()
    {
        static IEnumerable<IDrawingElement> Walk(IDrawingElement node)
        {
            if (node.IsDisposed || !node.IsVisible || !node.IsInputEnabled) yield break;
            if (node.Focusable && (node is not IDrawingTabStop stop || stop.IsTabStop)) yield return node;
            if (node is IDrawingContainer container)
                foreach (var child in container.Children)
                    foreach (var part in Walk(child)) yield return part;
        }
        return Walk(this);
    }
    public override bool DismissFromKey(KeyEventArgs args)
    {
        if (args.Handled || args.IsComposing) return false;
        if (args.Key == Key.Escape && args.Modifiers == ModifierKeys.None && CancelMove()) return true;
        if (TryDismissBinding(args)) { args.Handled = true; return true; }
        if (IsModal && args.Key == Key.Tab && (args.Modifiers & ~ModifierKeys.Shift) == 0)
        {
            if (args.IsRepeat) { args.Handled = true; return true; }
            var focused = (VisualRoot as IDrawingScene)?.FocusedElement;
            var scope = (VisualRoot as DrawingScene)?.PopupTabScope ?? DrawingScene.SequentialFocusScope(focused);
            scope?.LeaveSequentialFocusScope();
            var parts = FocusableParts().ToArray();
            var current = Array.FindIndex(parts, part => ReferenceEquals(part, focused));
            if (parts.Length > 0)
            {
                var step = (args.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
                if (scope is not null)
                {
                    var boundary = step < 0 ? Array.FindIndex(parts, part => ReferenceEquals(DrawingScene.SequentialFocusScope(part), scope))
                        : Array.FindLastIndex(parts, part => ReferenceEquals(DrawingScene.SequentialFocusScope(part), scope));
                    if (boundary >= 0) current = boundary;
                }
                var next = current < 0 ? step < 0 ? parts.Length - 1 : 0 : (current + step + parts.Length) % parts.Length;
                if (VisualRoot is DrawingScene scene) scene.FocusSequentialElement(parts[next], step < 0);
                else parts[next].Focus();
            }
            args.Handled = true; return true;
        }
        return false; // A non-modal notification must not disappear on ordinary Tab navigation.
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _closeButton = e.NameScope.Find<DrawingButton>("PART_CloseButton");
        if (_closeButton is not null) _closeButton.Click += CloseClicked;
    }
    private void CloseClicked(object? sender, ClickEventArgs args) => Close();
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (_closeButton is not null) _closeButton.Click -= CloseClicked;
        _closeButton = null; base.OnTemplateRemoving(e);
    }
    protected override void OnDispose()
    {
        if (Title is IDrawingElement title) title.Disposed -= TitleDisposed;
        ResetMove();
        DetachMoveHandlers();
        base.OnDispose();
    }
}
