using Button = MicroSugar.Mxui.Button;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;

internal sealed class ScopedThemeChecks
{
    public readonly StackPanel Root = new();
    private readonly StackPanel first = new(), second = new();
    private readonly TextBlock label = new() { Text = "Scoped text", Width = 240, Height = 44 };
    private readonly Button button = new() { Content = "Button", Width = 240, Height = 48 };
    private readonly TextBox input = new() { Placeholder = "Placeholder", Width = 240, Height = 48 };

    public ScopedThemeChecks()
    {
        Root.Children.Add(first);
        Root.Children.Add(second);
        first.Children.Add(label);
        first.Children.Add(button);
        first.Children.Add(input);
    }

    // Allow GTK transitions, browser layout and Android UI notifications to settle between changes.
    public IEnumerable<View> InteractiveControls()
    {
        foreach (var panel in new[] { first, second })
            foreach (var child in panel.Children)
                if (child is Button or TextBox) yield return (View)child;
    }

    public IEnumerable<int> Run(Action<View, string> check)
    {
        var app = MxuiApplication.SharedApplication!;
        app.RequestedThemeVariant = ThemeVariant.Light;
        yield return 350;
        check(label, "default");
        first.RequestedThemeVariant = ThemeVariant.Dark;
        yield return 350;
        CheckArea("dark");
        app.RequestedThemeVariant = ThemeVariant.Dark;
        yield return 350;
        CheckArea("dark");
        label.Foreground = Colors.Red;
        input.Background = Brushes.White;
        first.RequestedThemeVariant = ThemeVariant.Light;
        yield return 350;
        check(label, "red");
        check(input, "light");
        check(button, "light");
        label.Foreground = null;
        input.Background = null;
        yield return 350;
        CheckArea("light");
        second.RequestedThemeVariant = ThemeVariant.Dark;
        first.Children.Remove(label);
        second.Children.Add(label);
        yield return 350;
        check(label, "dark");
        second.RequestedThemeVariant = ThemeVariant.Default;
        yield return 350;
        check(label, "default");
        app.RequestedThemeVariant = ThemeVariant.Light;
        first.RequestedThemeVariant = ThemeVariant.Dark;
        first.Background = Brushes.Blue;
        second.RequestedThemeVariant = ThemeVariant.Light;
        second.Background = Brushes.White;
        second.Children.Add(new Button { Content = "Button", Width = 240, Height = 48 });
        second.Children.Add(new TextBox { Placeholder = "Placeholder", Width = 240, Height = 48 });
        first.Children.Insert(0, new TextBlock { Text = "Scoped text", Width = 240, Height = 44 });
        yield return 350;
        check(input, "dark");
        check(label, "light");

        void CheckArea(string mode)
        {
            check(label, mode);
            check(button, mode);
            check(input, mode);
        }
    }
}
