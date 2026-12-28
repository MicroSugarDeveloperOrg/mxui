using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Asynchronous scene-local message box; never starts a nested native message loop.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_OkButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_CancelButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_YesButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_NoButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public class DrawingOverlayMessageBox : DrawingOverlayPopup, IDrawingOverlayMessageBox
{
    public static readonly BindableProperty<DrawingOverlayMessageBox, string> OkTextProperty = BindableProperty<DrawingOverlayMessageBox, string>.Create(nameof(OkText), "确定", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingOverlayMessageBox, string> CancelTextProperty = BindableProperty<DrawingOverlayMessageBox, string>.Create(nameof(CancelText), "取消", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingOverlayMessageBox, string> YesTextProperty = BindableProperty<DrawingOverlayMessageBox, string>.Create(nameof(YesText), "是", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingOverlayMessageBox, string> NoTextProperty = BindableProperty<DrawingOverlayMessageBox, string>.Create(nameof(NoText), "否", options: BindablePropertyOptions.AffectsMeasure);
    public string OkText { get => GetValue(OkTextProperty); set => SetValue(OkTextProperty, value); }
    public string CancelText { get => GetValue(CancelTextProperty); set => SetValue(CancelTextProperty, value); }
    public string YesText { get => GetValue(YesTextProperty); set => SetValue(YesTextProperty, value); }
    public string NoText { get => GetValue(NoTextProperty); set => SetValue(NoTextProperty, value); }
    public static readonly BindableProperty<DrawingOverlayMessageBox, MessageBoxButtons> ButtonsProperty =
        BindableProperty<DrawingOverlayMessageBox, MessageBoxButtons>.Create(nameof(Buttons), MessageBoxButtons.Ok,
            validateValue: static (_, value) => Enum.IsDefined(typeof(MessageBoxButtons), value),
            propertyChanged: static (box, _, _) => box.UpdateButtons());
    private static readonly BindablePropertyKey<DrawingOverlayMessageBox, bool> OkVisibleKey = BindableProperty<DrawingOverlayMessageBox, bool>.CreateReadOnly(nameof(IsOkVisible), true);
    private static readonly BindablePropertyKey<DrawingOverlayMessageBox, bool> CancelVisibleKey = BindableProperty<DrawingOverlayMessageBox, bool>.CreateReadOnly(nameof(IsCancelVisible), false);
    private static readonly BindablePropertyKey<DrawingOverlayMessageBox, bool> YesVisibleKey = BindableProperty<DrawingOverlayMessageBox, bool>.CreateReadOnly(nameof(IsYesVisible), false);
    private static readonly BindablePropertyKey<DrawingOverlayMessageBox, bool> NoVisibleKey = BindableProperty<DrawingOverlayMessageBox, bool>.CreateReadOnly(nameof(IsNoVisible), false);
    private static readonly BindablePropertyKey<DrawingOverlayMessageBox, MessageBoxResult> ResultKey = BindableProperty<DrawingOverlayMessageBox, MessageBoxResult>.CreateReadOnly(nameof(Result), MessageBoxResult.None);
    public static readonly BindableProperty<DrawingOverlayMessageBox, bool> IsOkVisibleProperty = OkVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingOverlayMessageBox, bool> IsCancelVisibleProperty = CancelVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingOverlayMessageBox, bool> IsYesVisibleProperty = YesVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingOverlayMessageBox, bool> IsNoVisibleProperty = NoVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingOverlayMessageBox, MessageBoxResult> ResultProperty = ResultKey.BindableProperty;
    public MessageBoxButtons Buttons { get => GetValue(ButtonsProperty); set => SetValue(ButtonsProperty, value); }
    public bool IsOkVisible => GetValue(IsOkVisibleProperty);
    public bool IsCancelVisible => GetValue(IsCancelVisibleProperty);
    public bool IsYesVisible => GetValue(IsYesVisibleProperty);
    public bool IsNoVisible => GetValue(IsNoVisibleProperty);
    public MessageBoxResult Result => GetValue(ResultProperty);
    public static readonly BindableProperty<DrawingOverlayMessageBox, bool> IsCenteredProperty = BindableProperty<DrawingOverlayMessageBox, bool>.Create(nameof(IsCentered), true, options: BindablePropertyOptions.AffectsArrange);
    public bool IsCentered { get => GetValue(IsCenteredProperty); set => SetValue(IsCenteredProperty, value); }
    private Command<object?>? _completeCommand;
    public System.Windows.Input.ICommand CompleteCommand => _completeCommand ??= new Command<object?>(parameter => { if (parameter is MessageBoxResult result && !IsDisposed && IsOpen && !IsClosing && IsAllowed(result)) Complete(result); }, parameter => parameter is MessageBoxResult result && !IsDisposed && IsOpen && !IsClosing && IsAllowed(result));
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == IsOpenProperty || property == ButtonsProperty) _completeCommand?.RaiseCanExecuteChanged(); }
    private TaskCompletionSource<MessageBoxResult>? _completion;
    private DrawingButton? _ok, _cancel, _yes, _no;
    public DrawingOverlayMessageBox()
    {
        RegisterControlText(OkTextProperty,"Common.Ok"); RegisterControlText(CancelTextProperty,"Common.Cancel");
        RegisterControlText(YesTextProperty,"Common.Yes"); RegisterControlText(NoTextProperty,"Common.No");
        IsLightDismissEnabled = false;
        Closed += (_, _) => Finish();
    }
    private void UpdateButtons()
    {
        SetValue(OkVisibleKey, Buttons is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel);
        SetValue(CancelVisibleKey, Buttons is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel);
        SetValue(YesVisibleKey, Buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel);
        SetValue(NoVisibleKey, IsYesVisible);
    }
    public Task<MessageBoxResult> ShowAsync(IDrawingElement target)
    {
        if (_completion is not null || IsOpen) throw new InvalidOperationException("The message box is already open.");
        SetValue(ResultKey, MessageBoxResult.None);
        var completion = new TaskCompletionSource<MessageBoxResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _completion = completion;
        try { if (!Show(target)) Finish(); }
        catch { _completion = null; throw; }
        return completion.Task;
    }
    public void Complete(MessageBoxResult result)
    {
        if (!IsOpen) return;
        if (result != MessageBoxResult.None && !IsAllowed(result)) throw new ArgumentOutOfRangeException(nameof(result));
        SetValue(ResultKey, result); Close(); Finish();
    }
    private bool IsAllowed(MessageBoxResult result) => result switch
    {
        MessageBoxResult.Ok => IsOkVisible, MessageBoxResult.Cancel => IsCancelVisible,
        MessageBoxResult.Yes => IsYesVisible, MessageBoxResult.No => IsNoVisible, _ => false
    };
    private void Finish() { var completion = _completion; _completion = null; completion?.TrySetResult(Result); }
    protected override void FocusInitial()
    {
        if (IsOkVisible && _ok?.Focus() == true) return;
        if (IsYesVisible && _yes?.Focus() == true) return;
        base.FocusInitial();
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _ok = e.NameScope.Find<DrawingButton>("PART_OkButton"); _cancel = e.NameScope.Find<DrawingButton>("PART_CancelButton");
        _yes = e.NameScope.Find<DrawingButton>("PART_YesButton"); _no = e.NameScope.Find<DrawingButton>("PART_NoButton");
        if (_ok is not null) _ok.Click += Ok; if (_cancel is not null) _cancel.Click += Cancel;
        if (_yes is not null) _yes.Click += Yes; if (_no is not null) _no.Click += No;
    }
    private void Ok(object? sender, ClickEventArgs args) => Complete(MessageBoxResult.Ok);
    private void Cancel(object? sender, ClickEventArgs args) => Complete(MessageBoxResult.Cancel);
    private void Yes(object? sender, ClickEventArgs args) => Complete(MessageBoxResult.Yes);
    private void No(object? sender, ClickEventArgs args) => Complete(MessageBoxResult.No);
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (_ok is not null) _ok.Click -= Ok; if (_cancel is not null) _cancel.Click -= Cancel;
        if (_yes is not null) _yes.Click -= Yes; if (_no is not null) _no.Click -= No;
        _ok = _cancel = _yes = _no = null; base.OnTemplateRemoving(e);
    }
    public override Rect PlaceInViewport(Size viewport, double stackOffset)
    {
        var width = Math.Min(Width > 0 ? Width : 520, Math.Max(0, viewport.Width - 32));
        var desired = MeasureForPlacement(width, double.PositiveInfinity);
        var height = Math.Min(desired.Height, Math.Max(0, viewport.Height - 32));
        return new Rect((viewport.Width - width) / 2, IsCentered ? (viewport.Height - height) / 2 : Math.Min(100, Math.Max(16, viewport.Height - height - 16)), width, height);
    }
    protected override void OnDispose() { try { base.OnDispose(); } finally { Finish(); } }
}
