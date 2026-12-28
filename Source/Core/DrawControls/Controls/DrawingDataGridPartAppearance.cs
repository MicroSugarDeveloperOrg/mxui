using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Applies reversible grid/column defaults below application themes, styles, templates and local values.
/// Style classes are diffed so recycling a cell into the same column changes nothing.</summary>
internal struct DrawingDataGridPartAppearance
{
    private static readonly object ThemeProvider = new();
    private bool _themeApplied;
    private string[]? _classes;

    internal void ApplyTheme(DrawingControl part, IDrawingControlTheme? theme)
    {
        if (theme is DrawingControlTheme control)
        {
            part.SetValueFromProvider(DrawingControl.ThemeProperty, control, BindableValuePriority.Localization, ThemeProvider);
            _themeApplied = true;
        }
        else if (_themeApplied) { part.ClearValueFromProvider(DrawingControl.ThemeProperty, ThemeProvider); _themeApplied = false; }
    }

    internal void ApplyClasses(DrawingControl part, IReadOnlyList<string> classes)
    {
        var previous = _classes ?? Array.Empty<string>();
        if (previous.Length == classes.Count && previous.SequenceEqual(classes, StringComparer.Ordinal)) return;
        foreach (var name in previous) if (!classes.Contains(name)) part.StyleClasses.Remove(name);
        foreach (var name in classes) if (!previous.Contains(name, StringComparer.Ordinal)) part.StyleClasses.Add(name);
        _classes = classes.Count == 0 ? null : classes.ToArray();
    }
}
