namespace MicroSugar.Mxui.Input;

/// <summary>
/// Text editing routed commands shared by native and drawn text editors (WPF <c>EditingCommands</c>). Each is one
/// action (for example, move left by a word), so default gestures can follow the platform: <see cref="KeyboardConventions"/>
/// maps word movement to Ctrl on Windows and Linux and to Option on Apple platforms, where Command+arrow moves to the
/// line or document edge.
/// </summary>
public static class EditingCommands
{
    private static RoutedCommand Create(string name) => new(name, typeof(EditingCommands));
    public static readonly RoutedCommand Backspace = Create(nameof(Backspace));
    public static readonly RoutedCommand Delete = Create(nameof(Delete));
    public static readonly RoutedCommand DeletePreviousWord = Create(nameof(DeletePreviousWord));
    public static readonly RoutedCommand DeleteNextWord = Create(nameof(DeleteNextWord));
    public static readonly RoutedCommand EnterParagraphBreak = Create(nameof(EnterParagraphBreak));
    public static readonly RoutedCommand EnterLineBreak = Create(nameof(EnterLineBreak));
    public static readonly RoutedCommand TabForward = Create(nameof(TabForward));
    public static readonly RoutedCommand TabBackward = Create(nameof(TabBackward));

    public static readonly RoutedCommand MoveLeftByCharacter = Create(nameof(MoveLeftByCharacter));
    public static readonly RoutedCommand MoveRightByCharacter = Create(nameof(MoveRightByCharacter));
    public static readonly RoutedCommand MoveLeftByWord = Create(nameof(MoveLeftByWord));
    public static readonly RoutedCommand MoveRightByWord = Create(nameof(MoveRightByWord));
    public static readonly RoutedCommand MoveUpByLine = Create(nameof(MoveUpByLine));
    public static readonly RoutedCommand MoveDownByLine = Create(nameof(MoveDownByLine));
    public static readonly RoutedCommand MoveUpByPage = Create(nameof(MoveUpByPage));
    public static readonly RoutedCommand MoveDownByPage = Create(nameof(MoveDownByPage));
    public static readonly RoutedCommand MoveToLineStart = Create(nameof(MoveToLineStart));
    public static readonly RoutedCommand MoveToLineEnd = Create(nameof(MoveToLineEnd));
    public static readonly RoutedCommand MoveToDocumentStart = Create(nameof(MoveToDocumentStart));
    public static readonly RoutedCommand MoveToDocumentEnd = Create(nameof(MoveToDocumentEnd));

    public static readonly RoutedCommand SelectLeftByCharacter = Create(nameof(SelectLeftByCharacter));
    public static readonly RoutedCommand SelectRightByCharacter = Create(nameof(SelectRightByCharacter));
    public static readonly RoutedCommand SelectLeftByWord = Create(nameof(SelectLeftByWord));
    public static readonly RoutedCommand SelectRightByWord = Create(nameof(SelectRightByWord));
    public static readonly RoutedCommand SelectUpByLine = Create(nameof(SelectUpByLine));
    public static readonly RoutedCommand SelectDownByLine = Create(nameof(SelectDownByLine));
    public static readonly RoutedCommand SelectUpByPage = Create(nameof(SelectUpByPage));
    public static readonly RoutedCommand SelectDownByPage = Create(nameof(SelectDownByPage));
    public static readonly RoutedCommand SelectToLineStart = Create(nameof(SelectToLineStart));
    public static readonly RoutedCommand SelectToLineEnd = Create(nameof(SelectToLineEnd));
    public static readonly RoutedCommand SelectToDocumentStart = Create(nameof(SelectToDocumentStart));
    public static readonly RoutedCommand SelectToDocumentEnd = Create(nameof(SelectToDocumentEnd));
}
