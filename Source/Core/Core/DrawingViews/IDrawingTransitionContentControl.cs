namespace MicroSugar.Mxui.DrawControls;

/// <summary>Page presentation policy. None also provides a reduced-motion mode.</summary>
/// <remarks>Flip / FlipVertical (standard Rotate3DTransition): the old page folds to its centre line and the new page unfolds
/// around the vertical (Flip) or horizontal (FlipVertical) axis; composition visuals have no perspective, so the turn is
/// drawn as a scale on that axis.</remarks>
public enum DrawingPageTransition { None, Fade, Entrance, Slide, Drill, Flip, FlipVertical }

/// <summary>Incoming slide edge. With an outgoing layer, back navigation reverses the paired push.</summary>
public enum DrawingSlideNavigationTransitionEffect { FromRight, FromLeft, FromBottom }

/// <summary>Content projection with cancellable, presentation-only page transitions.</summary>
public interface IDrawingTransitionContentControl : IDrawingContentControl
{
    DrawingPageTransition PageTransition { get; set; }
    DrawingSlideNavigationTransitionEffect SlideEffect { get; set; }
    /// <summary>Total page transition duration; both pages settle within this interval.</summary>
    System.TimeSpan TransitionDuration { get; set; }
    bool IsTransitionReversed { get; set; }
    bool IsTransitioning { get; }
    bool IsTransitionPaused { get; }
    event System.EventHandler? TransitionCompleted;
    void PauseTransition();
    void ResumeTransition();
    void CompleteTransition();
}

/// <summary>Optional outgoing visual slot. Content is borrowed; the host owns its retirement lease.</summary>
public interface IDrawingTransitionLayer : IDrawingElement
{
    IDrawingElement? PresentedContent { get; }
    void Present(IDrawingElement content, Rect bounds, object? dataContext);
    void Clear();
}
