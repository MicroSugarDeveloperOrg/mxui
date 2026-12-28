using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Separate primary command and secondary flyout button, both supplied by a replaceable template.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_SecondaryButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_Container", typeof(DrawingBorder), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
public class DrawingSplitButton : DrawingButton, IDrawingSplitButton, IDrawingSemanticExpandCollapseElement
{
    public DrawingSemanticExpansionState SemanticExpansionState => DropDownFlyout?.IsOpen == true ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded)
    {
        if (!CanOpenDropDown) return false;
        if (expanded) return DropDownFlyout?.IsOpen == true || OpenDropDown();
        CloseDropDown(); return DropDownFlyout?.IsOpen != true;
    }
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingSplitButton);
    public static readonly BindableProperty<DrawingSplitButton, IDrawingFlyout?> DropDownFlyoutProperty =
        BindableProperty<DrawingSplitButton, IDrawingFlyout?>.Create(nameof(DropDownFlyout), null,
            validateValue: static (button, flyout) => CanAcceptSlot(button, flyout, button.DropDownFlyout),
            propertyChanged: static (button, old, flyout) => button.ChangeDropDown(old, flyout));
    public IDrawingFlyout? DropDownFlyout { get => GetValue(DropDownFlyoutProperty); set => SetValue(DropDownFlyoutProperty, value); }
    public static readonly BindableProperty<DrawingSplitButton, bool> IsDropDownEnabledProperty =
        BindableProperty<DrawingSplitButton, bool>.Create(nameof(IsDropDownEnabled), true,
            options: BindablePropertyOptions.AffectsRender,
            propertyChanged: static (button, _, enabled) => { if (!enabled) button.CloseDropDown(); });
    public bool IsDropDownEnabled { get => GetValue(IsDropDownEnabledProperty); set => SetValue(IsDropDownEnabledProperty, value); }
    internal override bool IsInputEnabledForChildren => IsButtonContainerEnabled;
    public bool CanOpenDropDown => IsButtonContainerEnabled && !IsLoading && IsDropDownEnabled && DropDownFlyout is { IsDisposed: false };
    internal DrawingButton? SecondaryButton => _secondary;
    private DrawingButton? _secondary;
    private void ChangeDropDown(IDrawingFlyout? old, IDrawingFlyout? flyout)
    {
        if (old is not null) { if (!old.IsDisposed) old.Hide(); old.Disposed -= DropDownDisposed; LogicalOnlyChildren.Remove(old); }
        if (flyout is not null) { LogicalOnlyChildren.Add(flyout); flyout.Disposed += DropDownDisposed; }
    }
    private void DropDownDisposed(object? sender, EventArgs e)
    { if (ReferenceEquals(sender, DropDownFlyout)) DropDownFlyout = null; }
    public static readonly RoutedCommand OpenDropDownCommand = new("OpenDropDown", typeof(DrawingSplitButton));
    static DrawingSplitButton()
    {
        InputDefaults.Register(typeof(DrawingSplitButton), static () => new InputBinding[]
        {
            new KeyBinding { Gesture = new KeyGesture(Key.F4), Command = OpenDropDownCommand, AllowRepeat = true },
            new KeyBinding { Gesture = new KeyGesture(Key.Down, GestureModifiers.Alt), Command = OpenDropDownCommand, AllowRepeat = true }
        });
        CommandManager.RegisterClassCommandBinding(typeof(DrawingSplitButton),
            new CommandBinding(OpenDropDownCommand, static (_, e) =>
            {
                var owner = (DrawingSplitButton)e.Source;
                e.Handled = e.Key?.IsTextInputReserved != true && owner.CanOpenDropDown &&
                    (DrawingInputOwnership.BelongsTo(e.Target as IDrawingElement, owner) || owner._secondary is not null &&
                        DrawingInputOwnership.BelongsTo(e.Target as IDrawingElement, owner._secondary)) &&
                    (e.Key?.IsRepeat == true || owner.OpenDropDown());
            }));
    }
    public bool OpenDropDown()
    {
        if (!CanOpenDropDown || DropDownFlyout is not { } flyout) return false;
        var anchor = IsInputEnabled ? this : _secondary;
        return anchor is not null && flyout.ShowAt(anchor);
    }
    public void CloseDropDown() { if (DropDownFlyout is { IsDisposed: false } flyout) flyout.Hide(); }
    private void SecondaryClicked(object? sender, ClickEventArgs args) => OpenDropDown();
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _secondary = e.NameScope.Find<DrawingButton>("PART_SecondaryButton");
        if (_secondary is not null) _secondary.Click += SecondaryClicked;
    }
    private void DetachParts()
    {
        CloseDropDown();
        if (_secondary is not null) _secondary.Click -= SecondaryClicked;
        _secondary = null;
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { DetachParts(); base.OnTemplateRemoving(e); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { if (e.OldRoot is not null) CloseDropDown(); base.OnVisualRootChanged(e); }
    protected override void OnEffectiveInputStateChanged()
    { if (!IsButtonContainerEnabled || IsLoading) CloseDropDown(); base.OnEffectiveInputStateChanged(); }
    protected override void OnDispose() { DetachParts(); DropDownFlyout = null; base.OnDispose(); }
}
