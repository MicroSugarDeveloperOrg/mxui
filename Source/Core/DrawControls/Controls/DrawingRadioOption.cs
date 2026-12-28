using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional option data. Plain models are supported through typed selectors and ItemTemplate.</summary>
public class DrawingRadioOption : BindableObject
{
    public static readonly BindableProperty<DrawingRadioOption, object?> ValueProperty = BindableProperty<DrawingRadioOption, object?>.Create(nameof(Value), null);
    public static readonly BindableProperty<DrawingRadioOption, object?> LabelProperty = BindableProperty<DrawingRadioOption, object?>.Create(nameof(Label), null);
    public static readonly BindableProperty<DrawingRadioOption, bool> IsEnabledProperty = BindableProperty<DrawingRadioOption, bool>.Create(nameof(IsEnabled), true);
    public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public object? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }
    public override string ToString() => Label?.ToString() ?? Value?.ToString() ?? string.Empty;
}
