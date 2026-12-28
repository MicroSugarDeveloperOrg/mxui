using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Unnamed groups share a logical parent; named groups share a logical tree. No global registry.</summary>
public class DrawingRadioButton : DrawingToggleButton, IDrawingRadioButton, IDrawingSemanticRadioElement
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingRadioButton);
    public static readonly BindableProperty<DrawingRadioButton, string?> GroupNameProperty =
        BindableProperty<DrawingRadioButton, string?>.Create(nameof(GroupName), null,
            propertyChanged: static (button, _, _) => button.EnforceGroup());
    public string? GroupName { get => GetValue(GroupNameProperty); set => SetValue(GroupNameProperty, value); }
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.RadioButton;
    public string? SemanticGroupName => GroupName;
    public IDrawingElement SemanticGroupScope
    {
        get
        {
            var scope = LogicalParent ?? TemplatedParent ?? this;
            if (!string.IsNullOrEmpty(GroupName))
                while ((scope.LogicalParent ?? scope.TemplatedParent) is { } ancestor) scope = ancestor;
            return scope;
        }
    }
    protected override void Toggle() => IsChecked = true;
    protected override void OnIsCheckedChanged(bool? oldValue, bool? newValue)
    {
        EnforceGroup();
        base.OnIsCheckedChanged(oldValue, newValue);
    }
    private IEnumerable<DrawingRadioButton> Group()
    {
        var parent = LogicalParent ?? TemplatedParent;
        if (parent is null) return new[] { this };
        if (string.IsNullOrEmpty(GroupName)) return parent.LogicalChildren.OfType<DrawingRadioButton>()
            .Where(button => !button.IsDisposed && string.IsNullOrEmpty(button.GroupName));
        while ((parent.LogicalParent ?? parent.TemplatedParent) is { } ancestor) parent = ancestor;
        return LogicalDescendants(parent).OfType<DrawingRadioButton>()
            .Where(button => !button.IsDisposed && string.Equals(button.GroupName, GroupName, StringComparison.Ordinal));
    }
    private static IEnumerable<IDrawingElement> LogicalDescendants(IDrawingElement root)
    {
        yield return root;
        foreach (var child in root.LogicalChildren)
            foreach (var descendant in LogicalDescendants(child)) yield return descendant;
    }
    private void EnforceGroup()
    {
        if (IsChecked != true || IsDisposed) return;
        foreach (var other in Group().ToArray())
            if (!ReferenceEquals(other, this) && other.IsChecked != false) other.IsChecked = false;
    }
    public override void OnAncestryChanged()
    {
        base.OnAncestryChanged();
        EnforceGroup();
    }
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingRadioButton));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingRadioButton));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingRadioButton));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingRadioButton));
    static DrawingRadioButton() => ControlKeyMap.Register<DrawingRadioButton>(
        static (owner, key, source, action) => { owner.HandleKey(key, action); },
        GestureModifiers.Primary | GestureModifiers.Shift | GestureModifiers.Alt,
        (Key.Left, MoveLeftCommand),
        (Key.Right, MoveRightCommand),
        (Key.Up, MoveUpCommand),
        (Key.Down, MoveDownCommand));

    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (IsFocused && CanActivate && action is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var group = Group().Where(button => button.IsVisible && button.CanActivate && button.Focusable).ToArray();
            var index = Array.IndexOf(group, this);
            if (index >= 0 && group.Length != 0)
            {
                var step = action is Key.Left or Key.Up ? -1 : 1;
                var next = group[(index + step + group.Length) % group.Length];
                if (next.Focus()) next.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
                e.Handled = true;
                return;
            }
        }
    }
}
