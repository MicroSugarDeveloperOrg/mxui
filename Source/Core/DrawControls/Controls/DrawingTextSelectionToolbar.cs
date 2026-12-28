using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A selection command defaults to retaining the text's focus. Styles can
/// still override the metadata default; it is not a constructor local value.</summary>
public class DrawingTextSelectionButton : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingTextSelectionButton);
    static DrawingTextSelectionButton() => FocusableProperty.OverrideMetadata<DrawingTextSelectionButton, bool>(false);
    public DrawingTextSelectionButton() => ClearValue(FocusableProperty);
    public override Type StyleKey => typeof(DrawingButton);
}

/// <summary>Themeable selection actions. Borrows the source's validated menu; never starts IME.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_CopyButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_SelectAllButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_CutButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_PasteButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public class DrawingTextSelectionToolbar : DrawingPopup, IDrawingPopupAnchorBounds
{
    public static readonly BindableProperty<DrawingTextSelectionToolbar, string> CopyTextProperty =
        BindableProperty<DrawingTextSelectionToolbar, string>.Create(nameof(CopyText), "Copy");
    public static readonly BindableProperty<DrawingTextSelectionToolbar, string> SelectAllTextProperty =
        BindableProperty<DrawingTextSelectionToolbar, string>.Create(nameof(SelectAllText), "Select All");
    public static readonly BindableProperty<DrawingTextSelectionToolbar, string> CutTextProperty =
        BindableProperty<DrawingTextSelectionToolbar, string>.Create(nameof(CutText), "Cut");
    public static readonly BindableProperty<DrawingTextSelectionToolbar, string> PasteTextProperty =
        BindableProperty<DrawingTextSelectionToolbar, string>.Create(nameof(PasteText), "Paste");
    private static readonly BindablePropertyKey<DrawingTextSelectionToolbar, bool> CanCutKey =
        BindableProperty<DrawingTextSelectionToolbar, bool>.CreateReadOnly(nameof(CanCut), false);
    private static readonly BindablePropertyKey<DrawingTextSelectionToolbar, bool> CanPasteKey =
        BindableProperty<DrawingTextSelectionToolbar, bool>.CreateReadOnly(nameof(CanPaste), false);
    public static readonly BindableProperty<DrawingTextSelectionToolbar, bool> CanCutProperty = CanCutKey.BindableProperty;
    public static readonly BindableProperty<DrawingTextSelectionToolbar, bool> CanPasteProperty = CanPasteKey.BindableProperty;
    public bool CanCut => GetValue(CanCutProperty);
    public bool CanPaste => GetValue(CanPasteProperty);
    public string CutText { get => GetValue(CutTextProperty); set => SetValue(CutTextProperty, value); }
    public string PasteText { get => GetValue(PasteTextProperty); set => SetValue(PasteTextProperty, value); }
    public string CopyText { get => GetValue(CopyTextProperty); set => SetValue(CopyTextProperty, value); }
    public string SelectAllText { get => GetValue(SelectAllTextProperty); set => SetValue(SelectAllTextProperty, value); }
    private DrawingButton? _copy, _selectAll, _cut, _paste;
    private TextEditMenu? _menu;
    private Action? _refresh;
    private readonly object _actionState = new();
    private Rect[] _selectionBounds = Array.Empty<Rect>();
    private Rect _selectionViewport;
    public void UpdateSelectionBounds(IReadOnlyList<Rect> bounds, Rect viewport)
    {
        if (_selectionViewport.Equals(viewport) && _selectionBounds.SequenceEqual(bounds)) return;
        _selectionBounds = bounds.ToArray(); _selectionViewport = viewport;
        if (IsOpen) { InvalidateArrange(); InvalidateVisual(); }
    }
    public Rect? PlacementAnchorBounds => PlacementTarget is { } target
        ? DrawingTextSelectionGeometry.VisibleSelectionAnchor(target, _selectionBounds, _selectionViewport) : Rect.Zero;
    public DrawingTextSelectionToolbar() { RegisterControlText(CopyTextProperty,"Text.Copy"); RegisterControlText(CutTextProperty,"Text.Cut"); RegisterControlText(PasteTextProperty,"Text.Paste"); RegisterControlText(SelectAllTextProperty,"Text.SelectAll"); MatchTargetWidth = false; Placement = PopupPlacement.Top; }
    public void Show(IDrawingElement target, TextEditMenu menu, Action refresh)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (menu is null) throw new ArgumentNullException(nameof(menu));
        if (refresh is null) throw new ArgumentNullException(nameof(refresh));
        PlacementTarget = target; _menu = menu; _refresh = refresh;
        IsOpen = true; RefreshActions();
    }
    public override bool ContainsInputTarget(IDrawingElement? hit)
    {
        if (base.ContainsInputTarget(hit)) return true;
        for (var node = hit; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, PlacementTarget)) return true;
        return false;
    }
    private void RefreshActions()
    {
        SetValue(CanCutKey, _menu?.Actions.Contains(TextEditMenuAction.Cut) == true);
        SetValue(CanPasteKey, _menu?.Actions.Contains(TextEditMenuAction.Paste) == true);
        if (_cut is not null) _cut.SetValueFromProvider(IsEnabledProperty, CanCut, BindableValuePriority.Template, _actionState);
        if (_paste is not null) _paste.SetValueFromProvider(IsEnabledProperty, CanPaste, BindableValuePriority.Template, _actionState);
        if (_copy is not null) _copy.SetValueFromProvider(IsEnabledProperty, _menu?.Actions.Contains(TextEditMenuAction.Copy) == true, BindableValuePriority.Template, _actionState);
        if (_selectAll is not null) _selectAll.SetValueFromProvider(IsEnabledProperty, _menu?.Actions.Contains(TextEditMenuAction.SelectAll) == true, BindableValuePriority.Template, _actionState);
    }
    private void Copy(object? sender, ClickEventArgs args)
        => ExecuteAndClose(TextEditMenuAction.Copy);
    private void Cut(object? sender, ClickEventArgs args) => ExecuteAndClose(TextEditMenuAction.Cut);
    private void Paste(object? sender, ClickEventArgs args) => ExecuteAndClose(TextEditMenuAction.Paste);
    private void ExecuteAndClose(TextEditMenuAction action)
    {
        var menu = _menu;
        if (menu is null || !IsOpen) return;
        _ = menu.ExecuteAsync(action);
        Close(false);
    }
    private async void SelectAll(object? sender, ClickEventArgs args)
    {
        var menu = _menu;
        if (menu is null || !IsOpen) return;
        if (await menu.ExecuteAsync(TextEditMenuAction.SelectAll) && !IsDisposed && ReferenceEquals(menu, _menu)) _refresh?.Invoke();
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _copy = e.NameScope.Find<DrawingButton>("PART_CopyButton");
        _selectAll = e.NameScope.Find<DrawingButton>("PART_SelectAllButton");
        _cut = e.NameScope.Find<DrawingButton>("PART_CutButton");
        _paste = e.NameScope.Find<DrawingButton>("PART_PasteButton");
        if (_copy is not null) _copy.Click += Copy;
        if (_selectAll is not null) _selectAll.Click += SelectAll;
        if (_cut is not null) _cut.Click += Cut;
        if (_paste is not null) _paste.Click += Paste;
        RefreshActions();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (_copy is not null) { _copy.Click -= Copy; _copy.ClearValueFromProvider(IsEnabledProperty, _actionState); }
        if (_selectAll is not null) { _selectAll.Click -= SelectAll; _selectAll.ClearValueFromProvider(IsEnabledProperty, _actionState); }
        if (_cut is not null) { _cut.Click -= Cut; _cut.ClearValueFromProvider(IsEnabledProperty, _actionState); }
        if (_paste is not null) { _paste.Click -= Paste; _paste.ClearValueFromProvider(IsEnabledProperty, _actionState); }
        _copy = _selectAll = _cut = _paste = null;
        base.OnTemplateRemoving(e);
    }
    protected override void OnDispose() { _menu = null; _refresh = null; base.OnDispose(); }
}
