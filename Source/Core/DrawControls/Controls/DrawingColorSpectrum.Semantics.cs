using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// A two-axis color surface is not a scalar slider. Expose its color/coordinates
// as a read-only description; its existing pointer and keyboard model edits axes.
public partial class DrawingColorSpectrum : IDrawingSemanticValueElement
{
    public static readonly BindableProperty<DrawingColorSpectrum, string?> AutomationNameProperty =
        BindableProperty<DrawingColorSpectrum, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Group;
    public string? SemanticName => AutomationName ?? DrawingControlText.Get(this, "Color.Spectrum");
    public bool IsSemanticEnabled => IsInputEnabled;
    public DrawingSemanticValueState SemanticValueState
    {
        get
        {
            var (first, second) = Axes(Components);
            return new(FormattableString.Invariant($"{SelectedColor.ToHtml()}; {first} {Get(first):0.##}; {second} {Get(second):0.##}"), true);
        }
    }
    public bool SetSemanticValue(string value) => false;
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
}
