namespace MicroSugar.Mxui.Input;

/// <summary>Which platform keyboard conventions default gestures follow.</summary>
public enum KeyboardConvention
{
    /// <summary>Windows, Linux and Android: Ctrl for shortcuts and word movement, Home/End for line edges.</summary>
    Standard,
    /// <summary>macOS and iOS: Command for shortcuts and line/document edges (Command+arrow), Option for word movement.</summary>
    Apple
}

/// <summary>
/// The keyboard convention control defaults are built for. It starts from the operating system; a host whose
/// keyboard belongs to another system (a browser on a Mac) sets it before controls create their bindings. Changing it
/// affects bindings created afterwards and <see cref="InputBindingCollection.ResetToDefaults"/>.
/// </summary>
public static class KeyboardConventions
{
    public static KeyboardConvention Current { get; set; } = IsApple() ? KeyboardConvention.Apple : KeyboardConvention.Standard;

    private static bool IsApple()
    {
        foreach (var name in new[] { "OSX", "MACOS", "IOS", "MACCATALYST", "TVOS" })
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Create(name))) return true;
        return false;
    }

    /// <summary>The modifier that moves the caret by word: Ctrl (Standard) or Option/Alt (Apple).</summary>
    public static GestureModifiers WordModifier => Current == KeyboardConvention.Apple ? GestureModifiers.Alt : GestureModifiers.Ctrl;
}
