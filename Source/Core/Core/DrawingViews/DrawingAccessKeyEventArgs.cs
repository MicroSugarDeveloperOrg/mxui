namespace MicroSugar.Mxui.DrawControls;

/// <summary>Resolves a mnemonic's target by bubbling from its text through the visual tree.</summary>
public sealed class DrawingAccessKeyPressedEventArgs : DrawingRoutedEventArgs
{
    public DrawingAccessKeyPressedEventArgs(string key) => Key = key ?? throw new ArgumentNullException(nameof(key));
    public string Key { get; }
    public IDrawingElement? Target { get; set; }
    /// <summary>Focus the resolved target without invoking its primary action (for Label.Target).</summary>
    public bool FocusOnly { get; set; }
}

/// <summary>A unique mnemonic activates its target; duplicate mnemonics cycle focus.</summary>
public sealed class DrawingAccessKeyEventArgs : DrawingRoutedEventArgs
{
    public DrawingAccessKeyEventArgs(string key, bool isMultiple = false)
    { Key = key ?? throw new ArgumentNullException(nameof(key)); IsMultiple = isMultiple; }
    public string Key { get; }
    public bool IsMultiple { get; }
}
