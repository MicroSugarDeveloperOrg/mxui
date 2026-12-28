namespace MicroSugar.Mxui.PortalTheme;

/// <summary>XDG appearance/color-scheme is uint32: 0 no preference, 1 dark, 2 light.
/// Accept historical string implementations, never convert arbitrary objects to text.</summary>
internal static class PortalColorScheme
{
    internal static string? Decode(object? value) => value switch {
        uint number => number switch { 0 => "default", 1 => "prefer-dark", 2 => "prefer-light", _ => null },
        string text when text is "default" or "prefer-dark" or "prefer-light" => text,
        _ => null
    };
}
