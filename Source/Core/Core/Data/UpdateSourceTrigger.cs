namespace MicroSugar.Mxui.Data;

/// <summary>When a source-writing binding writes the target value back (standard UpdateSourceTrigger).</summary>
public enum UpdateSourceTrigger
{
    /// <summary>The binding's default: as the target value changes.</summary>
    Default,
    /// <summary>As the target value changes.</summary>
    PropertyChanged,
    /// <summary>When the target element loses focus (edits stay pending until then).</summary>
    LostFocus,
    /// <summary>Only when <see cref="BindableObject.UpdateSource(BindableProperty)"/> is called.</summary>
    Explicit
}
