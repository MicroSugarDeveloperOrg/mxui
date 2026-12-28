using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional typed data. Arbitrary data is also supported through ItemTemplate.</summary>
public class DrawingSegmentedOption : BindableObject
{
    public static readonly BindableProperty<DrawingSegmentedOption, object?> ValueProperty = BindableProperty<DrawingSegmentedOption, object?>.Create(nameof(Value), null);
    public static readonly BindableProperty<DrawingSegmentedOption, object?> LabelProperty = BindableProperty<DrawingSegmentedOption, object?>.Create(nameof(Label), null);
    public static readonly BindableProperty<DrawingSegmentedOption, bool> IsEnabledProperty = BindableProperty<DrawingSegmentedOption, bool>.Create(nameof(IsEnabled), true);
    public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public object? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }
    public override string ToString() => Label?.ToString() ?? Value?.ToString() ?? string.Empty;
}
