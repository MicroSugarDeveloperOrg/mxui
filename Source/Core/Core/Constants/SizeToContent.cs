namespace MicroSugar.Mxui;

/// <summary>Which window dimensions follow the content's desired size (standard SizeToContent).</summary>
public enum SizeToContent
{
    /// <summary>Width and Height are set by the application or the user.</summary>
    Manual,
    /// <summary>The window width follows the content.</summary>
    Width,
    /// <summary>The window height follows the content.</summary>
    Height,
    /// <summary>Both dimensions follow the content.</summary>
    WidthAndHeight
}
