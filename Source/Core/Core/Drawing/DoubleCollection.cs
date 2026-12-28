using System.Collections.ObjectModel;
using System.Globalization;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui;

/// <summary>A list of numbers written in XAML as "0, 25, 50" (comma or space separated, invariant culture). "Auto" and
/// "NaN" are NaN, for lists whose entries can be automatic.</summary>
[XamlValue("double-list")]
public sealed class DoubleCollection : Collection<double>
{
    public DoubleCollection() { }
    public DoubleCollection(IEnumerable<double> values) : base(values.ToList()) { }
    public static DoubleCollection Parse(string value)
    {
        var result = new DoubleCollection();
        foreach (var part in value.Split(new[] { ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            result.Add(string.Equals(part, "Auto", StringComparison.OrdinalIgnoreCase) ? double.NaN : double.Parse(part, NumberStyles.Float, CultureInfo.InvariantCulture));
        return result;
    }
    public override string ToString() => string.Join(",", this.Select(v => v.ToString(CultureInfo.InvariantCulture)));
}
