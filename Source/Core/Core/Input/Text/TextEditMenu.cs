namespace MicroSugar.Mxui.Input;

/// <summary>Common text-edit actions; native and drawing editors may share this vocabulary.</summary>
public enum TextEditMenuAction { SelectAll, Copy, Cut, Paste, Undo, Redo }

/// <summary>A short-lived menu request. Its producer revalidates focus and document state
/// when a platform menu item is selected.</summary>
public sealed class TextEditMenu
{
    private readonly Func<TextEditMenuAction, Task<bool>> _execute;
    public TextEditMenu(IReadOnlyList<TextEditMenuAction> actions,
        Func<TextEditMenuAction, Task<bool>> execute)
    { Actions = actions ?? throw new ArgumentNullException(nameof(actions));
      _execute = execute ?? throw new ArgumentNullException(nameof(execute)); }

    public IReadOnlyList<TextEditMenuAction> Actions { get; }
    public Task<bool> ExecuteAsync(TextEditMenuAction action)
        => Actions.Contains(action) ? _execute(action) : Task.FromResult(false);
}

/// <summary>Optional text-edit menu source in local logical coordinates.</summary>
public interface ITextEditMenuSource
{
    bool TryGetTextEditMenu(Point point, out TextEditMenu? menu);
}

/// <summary>Optional menu ownership for display controls whose selection can be disabled.
/// False lets a containing editor handle the request; an active source's refusal still stops traversal.</summary>
public interface ITextEditMenuBoundary
{
    bool OwnsTextEditMenu { get; }
}
