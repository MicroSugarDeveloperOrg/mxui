using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum CarouselDotPlacement { Top, Bottom, Start, End }

/// <summary>Single current slide with optional timed navigation; appearance is supplied by a template.</summary>
public interface IDrawingCarousel : IDrawingListBox
{
    bool IsInfinite { get; set; }
    bool AutoPlay { get; set; }
    TimeSpan AutoPlayInterval { get; set; }
    bool PauseOnHover { get; set; }
    bool PauseOnFocus { get; set; }
    bool ShowDots { get; set; }
    bool ShowArrows { get; set; }
    bool AdaptiveHeight { get; set; }
    Orientation Orientation { get; set; }
    CarouselDotPlacement DotPlacement { get; set; }
    double AutoPlayProgress { get; }
    ICommand? NavigateCommand { get; set; }
    ICommand NextCommand { get; }
    ICommand PreviousCommand { get; }
    ICommand GoToCommand { get; }
}

/// <summary>Optional motion consumes layout notifications; a template without motion remains fully functional.</summary>
public interface IDrawingCarouselPresenter : IDrawingListBoxPresenter
{
    IDrawingElement? CurrentSlide { get; }
    int SelectionDelta { get; }
    event EventHandler? PresentationChanged;
}
