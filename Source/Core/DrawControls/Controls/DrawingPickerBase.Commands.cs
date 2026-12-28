using MicroSugar.Mxui.Input;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public abstract partial class DrawingPickerBase
{
    private IDisposable? _pickerPress;
    private Command? _clearPickerCommand, _openPickerCommand, _closePickerCommand;
    public ICommand ClearCommand => _clearPickerCommand ??= new Command(() => Clear(), () => CanClear);
    public ICommand OpenCommand => _openPickerCommand ??= new Command(() => IsDropDownOpen = true, () => IsInputEnabled && !IsReadOnly && !IsDropDownOpen);
    public ICommand CloseCommand => _closePickerCommand ??= new Command(() => IsDropDownOpen = false, () => !IsDisposed && IsDropDownOpen);
    public bool CanClear => !IsDisposed && IsInputEnabled && !IsReadOnly && Text.Length > 0 && FocusEditorPart?.EditingState?.Composition is null;
    public bool Clear()
    {
        if (!CanClear) return false;
        using var update = DrawingUpdates.Begin(this);
        if (!TryCommitValue("")) return false;
        RefreshText(); IsDropDownOpen = false; FocusEditorPart?.Focus(); return true;
    }
    private void RefreshPickerCommands() { RefreshAffordances(); _clearPickerCommand?.RaiseCanExecuteChanged(); _openPickerCommand?.RaiseCanExecuteChanged(); _closePickerCommand?.RaiseCanExecuteChanged(); RefreshAdditionalPickerCommands(); }
    protected virtual void RefreshAdditionalPickerCommands() { }
    /// <summary>Borrowed functional popup. Theme libraries can scope panel styling without replacing input behavior.</summary>
    public DrawingPopup DropDownPopup => Popup;
    public static readonly BindableProperty<DrawingPickerBase, SelectPopupPlacement> DropDownPlacementProperty = BindableProperty<DrawingPickerBase, SelectPopupPlacement>.Create(nameof(DropDownPlacement), SelectPopupPlacement.BottomStart, validateValue: static (_, v) => v >= SelectPopupPlacement.BottomStart && v <= SelectPopupPlacement.TopEnd, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingPickerBase, double> DropDownGapProperty = BindableProperty<DrawingPickerBase, double>.Create(nameof(DropDownGap), 4d, validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsArrange);
    public SelectPopupPlacement DropDownPlacement { get => GetValue(DropDownPlacementProperty); set => SetValue(DropDownPlacementProperty, value); }
    public double DropDownGap { get => GetValue(DropDownGapProperty); set => SetValue(DropDownGapProperty, value); }
    private sealed class PickerPopup(DrawingPickerBase owner) : DrawingPopup, IDrawingAnchoredPopupPlacement
    {
        public override Type StyleKey => typeof(DrawingPopup);
        public Rect PlaceAtAnchor(Rect anchor, Size viewport, Size desired, bool rtl)
        {
            var placement = owner.DropDownPlacement switch { SelectPopupPlacement.TopStart => ToolTipPlacement.TopLeft, SelectPopupPlacement.TopEnd => ToolTipPlacement.TopRight, SelectPopupPlacement.BottomEnd => ToolTipPlacement.BottomRight, _ => ToolTipPlacement.BottomLeft };
            return DrawingPopupAnchorLayout.Place(anchor, viewport, desired, rtl, placement, owner.DropDownGap, false, HorizontalOffset, VerticalOffset, out _, out _);
        }
    }
}
