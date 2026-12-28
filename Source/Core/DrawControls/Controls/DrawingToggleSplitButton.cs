using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML ToggleSplitButton: a split button whose primary part toggles IsChecked (:checked).</summary>
[DrawingPseudoClasses("checked")]
public class DrawingToggleSplitButton : DrawingSplitButton, IDrawingSemanticToggleElement
{
    public static readonly BindableProperty<DrawingToggleSplitButton, bool> IsCheckedProperty =
        BindableProperty<DrawingToggleSplitButton, bool>.Create(nameof(IsChecked), false, defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (b, _, _) => b.CheckedChanged());
    public bool IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }
    public event EventHandler? IsCheckedChanged;
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.ToggleButton;
    public bool? SemanticIsChecked => IsChecked;
    private void CheckedChanged() { InvalidateVisual(); IsCheckedChanged?.Invoke(this, EventArgs.Empty); }
    public override void OnClick(ClickEventArgs? e = null) { if (CanActivate) IsChecked = !IsChecked; base.OnClick(e); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsChecked) yield return "checked"; }
}
