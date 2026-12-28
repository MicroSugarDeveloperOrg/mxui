namespace MicroSugar.Mxui.DrawControls;

public readonly record struct DrawingSemanticScrollState(double HorizontalPercent, double VerticalPercent,
    double HorizontalViewSize, double VerticalViewSize, bool HorizontallyScrollable, bool VerticallyScrollable);
public enum DrawingSemanticScrollAmount { None, SmallDecrement, SmallIncrement, LargeDecrement, LargeIncrement }
public interface IDrawingSemanticScrollElement : IDrawingSemanticElement
{
    DrawingSemanticScrollState SemanticScrollState { get; }
    /// <summary>-1 preserves an axis; other values must be finite percentages in [0,100].</summary>
    bool SetSemanticScrollPercent(double horizontal, double vertical);
    bool ScrollSemantic(DrawingSemanticScrollAmount horizontal, DrawingSemanticScrollAmount vertical);
}
