namespace MicroSugar.Mxui.Data;

/// <summary>
/// Effective-value priority for non-inherited property contributors. Larger values win.
/// The ordering is stable API consumed by styles, templates and animations.
/// </summary>
public enum BindableValuePriority
{
    /// <summary>Framework-localized defaults, below every theme/style/template and local value.</summary>
    Localization = 25,
    Theme = 50,
    ThemeTrigger = 75,
    Style = 100,
    Template = 200,
    StyleTrigger = 300,
    Local = 400,
    Animation = 500,
}

