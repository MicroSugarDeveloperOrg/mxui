using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using IndependentTemplates;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MxuiNativeTests;

internal static class IndependentTemplatesTests
{
    internal static void Run()
    {
        static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }

        var state = new State();
        var editor = new DrawingTextBox { Height = 32 };
        editor[!DrawingTextBox.TextProperty] = TypedBinding.Create(state, static value => value.Text,
            nameof(State.Text), static (value, text) => value.Text = text);
        var items = new ObservableCollection<string> { "alpha", "beta" };
        var list = new DrawingListBox { ItemsSource = items, Height = 160 };
        list[!DrawingListBox.SelectedIndexProperty] = TypedBinding.Create(state, static value => value.Selection,
            nameof(State.Selection), static (value, index) => value.Selection = index);
        var button = new DrawingButton { Content = "independent", Height = 32 };
        var command = new CountCommand(); button.Command = command;
        var page = new DrawingStack { Children = { button, editor, list } };
        using var scene = new DrawingScene { Content = page };
        var templates = Templates.Create();
        scene.Resources.MergedDictionaries.Add(templates);
        var paddingKey = new ThemeTokenKey<Thickness>("consumer.padding");
        var tokenResources = new DrawingThemeTokenMapper().Map(new ThemeTokenBuilder().Set(paddingKey, new Thickness(4, 8)).Build(), ThemeVariant.Light);
        editor.SetDynamicResource(DrawingTextBox.PaddingProperty, paddingKey.Name);
        scene.Resources.MergedDictionaries.Add(tokenResources);
        Require(editor.Padding == new Thickness(4, 8), "Independent typed metric mapping.");
        tokenResources.SetToken(paddingKey, new Thickness(12));
        Require(editor.Padding == new Thickness(12), "Independent local token override.");
        scene.Measure(640, 480); scene.Arrange(new Rect(0, 0, 640, 480));
        Require(button.TemplateRoot is DrawingContentPresenter, "Implicit independent button template.");
        Require(editor.TemplateRoot is DrawingTextBoxPresenter, "Independent text presenter.");
        Require(button.InvokeSemantic() && command.Count == 1, "Template-independent command activation.");
        command.Enabled = false;
        Require(!button.IsEnabledEffective && !button.InvokeSemantic() && command.Count == 1, "CanExecute disables activation.");
        editor.Text = "written";
        Require(state.Text == "written", "Typed TwoWay editor binding.");
        state.Text = "updated";
        Require(editor.Text == "updated", "Typed property notification.");
        var presenter = list.TemplateRoot as StackedListPresenter;
        Require(presenter is not null && presenter.Children.Count == 2, "Public presenter interface attachment.");
        ((DrawingButton)presenter!.Children[1]).Command!.Execute(null);
        Require(state.Selection == 1 && list.SelectedItem as string == "beta", "Presenter input and TwoWay selection.");
        items.Add("gamma");
        Require(presenter.Children.Count == 3, "Observable collection refresh.");
        list.Template = new DrawingControlTemplate(_ => new StackedListPresenter(),
            context => context.RegisterName("PART_ItemsPresenter", context.Root));
        scene.UpdateLayout();
        Require(presenter.DetachCount == 1, "Retired presenter lease must detach exactly once.");
        Require(list.SelectedIndex == 1, "Template replacement retains functional selection.");
        scene.Content = null;
        Require(!page.IsDisposed && DrawingTree.GetVisualRoot(page) is null, "Retained application page survives unmount.");
        scene.Content = page; scene.UpdateLayout();
        Require(list.TemplateRoot is StackedListPresenter && list.SelectedIndex == 1, "Retained page remounts.");
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var toggle = new DrawingSwitch { Content = "consumer switch", Height = 32 };
        var badge = new DrawingBadge { Count = 120 };
        page.Children.Add(toggle); page.Children.Add(badge); scene.UpdateLayout();
        Require(toggle.TemplateRoot is DrawingContentPresenter && toggle.InvokeSemantic() && toggle.IsChecked == true, "Independent switch activation.");
        toggle.IsLoading = true;
        Require(!toggle.InvokeSemantic() && toggle.IsChecked == true, "Independent loading input guard.");
        Require(badge.TemplateRoot is DrawingTextBlock count && count.Text == "99+", "Independent badge template projection.");
        badge.Count = 7;
        Require(((DrawingTextBlock)badge.TemplateRoot!).Text == "7", "Independent badge live value.");
        using (var drawer = new DrawingDrawer { Content = new DrawingButton { Content = "drawer action" } })
        {
            command.Enabled = true;
            Require(drawer.Show(button), "Independent drawer opens.");
            Require(drawer.TemplateRoot is DrawingContentPresenter, "Drawer uses only the consumer content template.");
            drawer.DismissFromKey(new KeyEventArgs(MicroSugar.Mxui.Input.Key.Escape));
            Require(!drawer.IsOpen, "Independent drawer Escape.");
        }
        Console.WriteLine("Independent template pack, custom interface presenter, MVVM, collection, replacement and remount: passed.");
        Console.WriteLine("Independent switch/loading, badge projection, drawer/Escape: passed.");
        Console.WriteLine($"dynamic-code-compiled={System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled}");
    }
}

sealed class State : INotifyPropertyChanged
{
    private string _text = "initial";
    private int _selection = -1;
    public string Text { get => _text; set { _text = value; PropertyChanged?.Invoke(this, new(nameof(Text))); } }
    public int Selection { get => _selection; set { _selection = value; PropertyChanged?.Invoke(this, new(nameof(Selection))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

sealed class CountCommand : ICommand
{
    public int Count { get; private set; }
    private bool _enabled = true;
    public bool Enabled { get => _enabled; set { _enabled = value; CanExecuteChanged?.Invoke(this, EventArgs.Empty); } }
    public bool CanExecute(object? parameter) => Enabled;
    public void Execute(object? parameter) => Count++;
    public event EventHandler? CanExecuteChanged;
}
