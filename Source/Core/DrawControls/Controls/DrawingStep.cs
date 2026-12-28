using System.Windows.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional observable step data. Applications can instead use ordinary models and ItemSelector.</summary>
public class DrawingStep : BindableObject
{
    public static readonly BindableProperty<DrawingStep, string?> TitleProperty = BindableProperty<DrawingStep, string?>.Create(nameof(Title), null);
    public static readonly BindableProperty<DrawingStep, string?> DescriptionProperty = BindableProperty<DrawingStep, string?>.Create(nameof(Description), null);
    public static readonly BindableProperty<DrawingStep, string?> SubTitleProperty = BindableProperty<DrawingStep, string?>.Create(nameof(SubTitle), null);
    public static readonly BindableProperty<DrawingStep, object?> IconProperty = BindableProperty<DrawingStep, object?>.Create(nameof(Icon), null);
    public static readonly BindableProperty<DrawingStep, StepStatus?> StatusProperty = BindableProperty<DrawingStep, StepStatus?>.Create(nameof(Status), null,
        validateValue: static (_, value) => value is null || value >= StepStatus.Wait && value <= StepStatus.Error);
    public static readonly BindableProperty<DrawingStep, bool> IsEnabledProperty = BindableProperty<DrawingStep, bool>.Create(nameof(IsEnabled), true);
    public static readonly BindableProperty<DrawingStep, ICommand?> CommandProperty = BindableProperty<DrawingStep, ICommand?>.Create(nameof(Command), null);
    public static readonly BindableProperty<DrawingStep, object?> CommandParameterProperty = BindableProperty<DrawingStep, object?>.Create(nameof(CommandParameter), null);
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public string? SubTitle { get => GetValue(SubTitleProperty); set => SetValue(SubTitleProperty, value); }
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public StepStatus? Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }
    internal DrawingStepInfo Describe() => new(Title, Description, SubTitle, Icon, Status, IsEnabled, Command, CommandParameter);
    public override string ToString() => Title ?? string.Empty;
}
