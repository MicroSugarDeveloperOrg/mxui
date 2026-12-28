using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Scene-level user behaviours as commands. <see cref="DrawingScene.SceneBindings"/> declares which keys trigger
/// them (defaults below); the scene checks them at the same point of its key pipeline as before. An application can
/// rebind or remove gestures, or add a <see cref="CommandBinding"/> to the scene's <see cref="DrawingElement.CommandBindings"/>
/// to take a behaviour over (<see cref="DrawingSceneCommandParameter.RunDefault"/> runs the built-in one).
/// </summary>
public static class DrawingSceneCommands
{
    /// <summary>Opens the focused element's context menu. Defaults: Apps, Shift+F10.</summary>
    public static readonly RoutedCommand OpenContextMenu = new(nameof(OpenContextMenu), typeof(DrawingScene));
    /// <summary>Sequential focus to the next or previous tab stop. Defaults: Tab, Shift+Tab.</summary>
    public static readonly RoutedCommand MoveFocusNext = new(nameof(MoveFocusNext), typeof(DrawingScene));
    public static readonly RoutedCommand MoveFocusPrevious = new(nameof(MoveFocusPrevious), typeof(DrawingScene));
    /// <summary>Directional (XY) focus for keys the focused element left unhandled. Defaults: arrow keys.</summary>
    public static readonly RoutedCommand MoveFocusLeft = new(nameof(MoveFocusLeft), typeof(DrawingScene));
    public static readonly RoutedCommand MoveFocusRight = new(nameof(MoveFocusRight), typeof(DrawingScene));
    public static readonly RoutedCommand MoveFocusUp = new(nameof(MoveFocusUp), typeof(DrawingScene));
    public static readonly RoutedCommand MoveFocusDown = new(nameof(MoveFocusDown), typeof(DrawingScene));
    /// <summary>XY focus engagement of an element that requires it, and leaving it. Defaults: Enter, Escape.</summary>
    public static readonly RoutedCommand EngageFocus = new(nameof(EngageFocus), typeof(DrawingScene));
    public static readonly RoutedCommand DisengageFocus = new(nameof(DisengageFocus), typeof(DrawingScene));
    /// <summary>Activates the default or the cancel button. Defaults: Enter, Escape.</summary>
    public static readonly RoutedCommand ActivateDefaultButton = new(nameof(ActivateDefaultButton), typeof(DrawingScene));
    public static readonly RoutedCommand ActivateCancelButton = new(nameof(ActivateCancelButton), typeof(DrawingScene));
    /// <summary>Cancels a data drag in progress. Default: Escape.</summary>
    public static readonly RoutedCommand CancelDataDrag = new(nameof(CancelDataDrag), typeof(DrawingScene));

    internal static readonly RoutedCommand[] All =
    {
        OpenContextMenu, MoveFocusNext, MoveFocusPrevious, MoveFocusLeft, MoveFocusRight, MoveFocusUp, MoveFocusDown,
        EngageFocus, DisengageFocus, ActivateDefaultButton, ActivateCancelButton, CancelDataDrag,
    };
}

/// <summary>The parameter of a scene command run from a key: the key and the scene's built-in behaviour.</summary>
public sealed class DrawingSceneCommandParameter
{
    private readonly Func<bool> _default;
    internal DrawingSceneCommandParameter(KeyEventArgs key, Func<bool> builtIn) { Key = key; _default = builtIn; }
    public KeyEventArgs Key { get; }
    /// <summary>Runs the scene's built-in behaviour; true when it acted.</summary>
    public bool RunDefault() => _default();
}

public sealed partial class DrawingScene
{
    private InputBindingCollection? _sceneBindings;
    /// <summary>Gestures of the scene commands (<see cref="DrawingSceneCommands"/>); edit, clear or
    /// <see cref="InputBindingCollection.ResetToDefaults"/>.</summary>
    public InputBindingCollection SceneBindings => _sceneBindings ??= new(() => !IsDisposed, CreateDefaultSceneBindings);

    /// <summary>Modifiers of access keys (mnemonics). Default Alt; Ctrl or ⌘ held together never counts.</summary>
    public GestureModifiers AccessKeyModifiers { get; set; } = GestureModifiers.Alt;

    public static IEnumerable<InputBinding> CreateDefaultSceneBindings()
    {
        static KeyBinding Bind(Key key, ModifierKeys modifiers, RoutedCommand command) => new() { Gesture = new KeyGesture(key, modifiers), Command = command };
        return new InputBinding[]
        {
            Bind(Key.Apps, ModifierKeys.None, DrawingSceneCommands.OpenContextMenu),
            Bind(Key.F10, ModifierKeys.Shift, DrawingSceneCommands.OpenContextMenu),
            Bind(Key.Tab, ModifierKeys.None, DrawingSceneCommands.MoveFocusNext),
            Bind(Key.Tab, ModifierKeys.Shift, DrawingSceneCommands.MoveFocusPrevious),
            Bind(Key.Left, ModifierKeys.None, DrawingSceneCommands.MoveFocusLeft),
            Bind(Key.Right, ModifierKeys.None, DrawingSceneCommands.MoveFocusRight),
            Bind(Key.Up, ModifierKeys.None, DrawingSceneCommands.MoveFocusUp),
            Bind(Key.Down, ModifierKeys.None, DrawingSceneCommands.MoveFocusDown),
            Bind(Key.Return, ModifierKeys.None, DrawingSceneCommands.EngageFocus),
            Bind(Key.Escape, ModifierKeys.None, DrawingSceneCommands.DisengageFocus),
            Bind(Key.Return, ModifierKeys.None, DrawingSceneCommands.ActivateDefaultButton),
            Bind(Key.Escape, ModifierKeys.None, DrawingSceneCommands.ActivateCancelButton),
            Bind(Key.Escape, ModifierKeys.None, DrawingSceneCommands.CancelDataDrag),
        };
    }

    private static readonly IDisposable[] SceneCommandBindings = DrawingSceneCommands.All.Select(command =>
        CommandManager.RegisterClassCommandBinding(typeof(DrawingScene), new CommandBinding(command,
            static (_, e) => e.Handled = e.Parameter is DrawingSceneCommandParameter parameter && parameter.RunDefault(),
            static (_, e) => e.CanExecute = e.Parameter is DrawingSceneCommandParameter))).ToArray();

    /// <summary>The first of <paramref name="commands"/> whose enabled scene binding matches the key, or null.</summary>
    private RoutedCommand? MatchSceneCommand(KeyEventArgs e, params RoutedCommand[] commands)
    {
        GC.KeepAlive(SceneCommandBindings);
        foreach (var binding in SceneBindings)
            if (binding is KeyBinding { IsEnabled: true, Command: RoutedCommand command } key && Array.IndexOf(commands, command) >= 0 && key.Matches(e))
                return command;
        return null;
    }

    /// <summary>Runs a matched scene command: application scene bindings first, then the built-in behaviour.</summary>
    private bool RunSceneCommand(RoutedCommand command, KeyEventArgs e, Func<bool> builtIn)
        => command.TryExecute(new DrawingSceneCommandParameter(e, builtIn), this);

    /// <summary>Matches and runs one scene command; true when it acted.</summary>
    private bool TrySceneCommand(KeyEventArgs e, RoutedCommand command, Func<bool> builtIn)
        => MatchSceneCommand(e, command) is not null && RunSceneCommand(command, e, builtIn);
}
