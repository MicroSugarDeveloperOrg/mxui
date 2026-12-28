namespace MicroSugar.Mxui.DrawControls;

// Standard NumericUpDown PART_Spinner: a DrawingButtonSpinner in the template (around the text box) whose buttons step
// the value. The number box keeps handling Up / Down and the wheel itself; the spinner's directions follow
// CanIncrease / CanDecrease.
[DrawingTemplatePart("PART_Spinner", typeof(DrawingButtonSpinner), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingNumericUpDown
{
    private DrawingButtonSpinner? _spinner;

    private void AttachSpinner(DrawingButtonSpinner? spinner)
    {
        if (ReferenceEquals(spinner, _spinner)) return;
        DetachSpinner();
        _spinner = spinner;
        if (spinner is null) return;
        spinner.HandlesKeysAndWheel = false;
        spinner.Spin += SpinnerSpin;
        SynchronizeSpinner();
    }
    private void DetachSpinner()
    {
        if (_spinner is not { } spinner) return;
        _spinner = null;
        spinner.Spin -= SpinnerSpin;
        spinner.HandlesKeysAndWheel = true;
    }
    private void SpinnerSpin(object? sender, SpinEventArgs e) => Spin(e.Direction == SpinDirection.Increase ? 1 : -1);
    private void SynchronizeSpinner()
    {
        if (_spinner is not { IsDisposed: false } spinner) return;
        spinner.ValidSpinDirection = (CanIncrease ? ValidSpinDirections.Increase : 0) | (CanDecrease ? ValidSpinDirections.Decrease : 0);
        spinner.ButtonSpinnerLocation = ButtonSpinnerLocation;
    }
}
