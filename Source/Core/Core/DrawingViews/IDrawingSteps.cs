using System.Collections;
using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum StepStatus { Wait, Process, Finish, Error }
public enum StepsSize { Medium, Small }
public enum StepsType { Default, Dot, Navigation }
public enum StepsVariant { Filled, Outlined }
public enum StepsTitlePlacement { Horizontal, Vertical }

/// <summary>Immutable presentation data. A static selector can project any ordinary ViewModel into this value.</summary>
public sealed record DrawingStepInfo(string? Title, string? Description = null, string? SubTitle = null,
    object? Icon = null, StepStatus? Status = null, bool IsEnabled = true, ICommand? Command = null, object? CommandParameter = null);

public sealed record DrawingStepNavigationRequest(int Index, object? Item, int PreviousIndex, object? PreviousItem);
public sealed record DrawingStepState(object? Item, DrawingStepInfo Info, int Index, StepStatus Status,
    bool IsCurrent, bool CanNavigate, bool IsLast, StepStatus ConnectorStatus);

public interface IDrawingSteps : IDrawingTemplatedControl
{
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    IDrawingDataTemplate? IconTemplate { get; set; }
    Func<object?, DrawingStepInfo>? ItemSelector { get; set; }
    int CurrentIndex { get; set; }
    object? CurrentItem { get; set; }
    StepStatus Status { get; set; }
    double? Percent { get; set; }
    Orientation Orientation { get; set; }
    StepsSize Size { get; set; }
    StepsType Type { get; set; }
    StepsVariant Variant { get; set; }
    StepsTitlePlacement TitlePlacement { get; set; }
    bool IsResponsive { get; set; }
    bool IsNavigationEnabled { get; set; }
    ICommand? NavigateCommand { get; set; }
    /// <summary>Null sends DrawingStepNavigationRequest to the command.</summary>
    object? NavigateCommandParameter { get; set; }
    bool RequestNavigation(int index);
    void RefreshItems();
}

public interface IDrawingStepsPresenter : IDrawingElement
{
    Orientation EffectiveOrientation { get; }
    IDisposable Attach(IDrawingStepsPresentationContext context);
    void Synchronize();
    IDrawingSemanticSelectionItemElement? GetSemanticItem(int index);
}

/// <summary>Template-scoped access to borrowed data and functional navigation; retired contexts are inactive.</summary>
public interface IDrawingStepsPresentationContext
{
    bool IsActive { get; }
    IDrawingSteps Owner { get; }
    int Count { get; }
    DrawingStepState GetState(int index);
    bool RequestNavigation(int index);
}
