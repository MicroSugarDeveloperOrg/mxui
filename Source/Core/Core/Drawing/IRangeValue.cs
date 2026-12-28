namespace MicroSugar.Mxui;

/// <summary>Finite numeric range shared by native and drawing value controls.</summary>
public interface IRangeValue
{
    double Minimum { get; set; }
    double Maximum { get; set; }
    double Value { get; set; }
    event EventHandler? ValueChanged;
}
