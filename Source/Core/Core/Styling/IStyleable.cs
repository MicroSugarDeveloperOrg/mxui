namespace MicroSugar.Mxui.DrawControls;

/// <summary>Style target metadata for drawing controls only. Does not apply styles or write local property values.
/// Names are ordinal/case-sensitive. States are supplied by the control, not writable by selectors.</summary>
public interface IStyleable
{
    string? StyleId { get; set; }
    Type StyleKey { get; }
    ICollection<string> StyleClasses { get; }
    IReadOnlyCollection<string> StyleStates { get; }
    IStyleable? StyleParent { get; }
    /// <summary>Selector inputs changed (identity, classes, states or ancestry). UI-thread only.</summary>
    event EventHandler? StyleChanged;
}
