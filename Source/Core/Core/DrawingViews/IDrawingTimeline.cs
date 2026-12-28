using System.Collections;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public enum TimelineMode { Start, End, Alternate }
/// <summary>Logical side of the rail: Start puts content after it, End puts content before it.</summary>
public enum TimelinePlacement { Start, End }
public enum TimelineVariant { Outlined, Filled }
public enum TimelineColor { Primary, Success, Error, Disabled }

/// <summary>Immutable presentation snapshot. Project ordinary ViewModels with a static ItemSelector.</summary>
public sealed record DrawingTimelineInfo(object? Content, string? Title = null, TimelineColor Color = TimelineColor.Primary,
    object? Icon = null, bool IsLoading = false, TimelinePlacement? Placement = null, Brush? IndicatorBrush = null);
public sealed record DrawingTimelineState(object? Item, DrawingTimelineInfo Info, int SourceIndex, int DisplayIndex,
    TimelinePlacement Placement, bool IsLast, bool HasOppositeLane);

public interface IDrawingTimeline : IDrawingTemplatedControl
{
    IEnumerable? ItemsSource { get; set; }
    Func<object?, DrawingTimelineInfo>? ItemSelector { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    IDrawingDataTemplate? TitleTemplate { get; set; }
    IDrawingDataTemplate? IconTemplate { get; set; }
    Orientation Orientation { get; set; }
    TimelineMode Mode { get; set; }
    TimelineVariant Variant { get; set; }
    bool IsReversed { get; set; }
    /// <summary>Start lane width in logical pixels for split vertical timelines; zero shares available space equally.</summary>
    double TitleWidth { get; set; }
    void RefreshItems();
}
public interface IDrawingTimelinePresenter : IDrawingElement
{
    IDisposable Attach(IDrawingTimelinePresentationContext context);
    void Synchronize();
}
/// <summary>Template-scoped access. Data is borrowed; retired contexts cannot access their former owner.</summary>
public interface IDrawingTimelinePresentationContext
{
    bool IsActive { get; }
    IDrawingTimeline Owner { get; }
    int Count { get; }
    DrawingTimelineState GetState(int displayIndex);
}
