using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless checkable button sharing the ordinary button's activation and command behavior.</summary>
[DrawingPseudoClasses("checked", "indeterminate", "unchecked")]
public class DrawingToggleButton : DrawingButton, IDrawingToggleButton, IDrawingSemanticToggleElement
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingToggleButton);
    public static readonly BindableProperty<DrawingToggleButton, bool?> IsCheckedProperty =
        BindableProperty<DrawingToggleButton, bool?>.Create(nameof(IsChecked), false,
            propertyChanged: static (button, oldValue, newValue) => button.OnIsCheckedChanged(oldValue, newValue),
            defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingToggleButton, bool> IsThreeStateProperty =
        BindableProperty<DrawingToggleButton, bool>.Create(nameof(IsThreeState), false);
    public bool? IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }
    public bool IsThreeState { get => GetValue(IsThreeStateProperty); set => SetValue(IsThreeStateProperty, value); }
    public event EventHandler? IsCheckedChanged;
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.ToggleButton;
    public bool? SemanticIsChecked => IsChecked;
    protected virtual void OnIsCheckedChanged(bool? oldValue, bool? newValue)
    {
        InvalidateVisual();
        IsCheckedChanged?.Invoke(this, EventArgs.Empty);
    }
    protected virtual void Toggle() => IsChecked = IsChecked switch
    {
        false => true,
        true => IsThreeState ? null : false,
        null => false
    };
    public override void OnClick(ClickEventArgs? e = null)
    {
        if (!CanActivate) return;
        Toggle();
        base.OnClick(e);
    }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsChecked == true) yield return "checked";
        else if (IsChecked is null) yield return "indeterminate";
        else yield return "unchecked";
    }
}
