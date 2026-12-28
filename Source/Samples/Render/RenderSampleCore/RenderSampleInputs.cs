using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Input design matrix and ordinary ViewModel-driven editing, shared by native and Skia samples.</summary>
public sealed class RenderSampleInputs : DrawingStack
{
    public InputExampleModel Model { get; } = new();
    public DrawingTextBox Main { get; }
    public DrawingTextBox Password { get; }
    public DrawingTextBox Area { get; }
    public DrawingTextBox ScrollingArea { get; }
    public RenderSampleInputs()
    {
        // A phone is about 360 wide: the page takes the room there is, and rows wrap.
        MaxWidth = 1000; Spacing = 14; VerticalAlignment = VerticalAlignment.Top; ClipToBounds = false;
        Label("Input 输入框 · 尺寸、外观与 MVVM", 24);
        Label("Small 24 / Medium 32 / Large 40");
        var small = Box("Small"); InputAssist.SetSize(small, InputSize.Small);
        var medium = Box("Medium"); var large = Box("Large"); InputAssist.SetSize(large, InputSize.Large);
        Row(small, medium, large);
        Label("Outlined / Filled / Borderless / Underlined");
        foreach (var variants in new[] { new[] { InputVariant.Outlined, InputVariant.Filled }, new[] { InputVariant.Borderless, InputVariant.Underlined } })
        {
            var fields = variants.Select(variant => { var box = Box(variant.ToString()); InputAssist.SetVariant(box, variant); return box; }).ToArray();
            Row(fields);
        }
        Label("Error / Warning · 业务验证错误优先显示");
        var error = Box("错误状态"); InputAssist.SetStatus(error, InputStatus.Error);
        var warning = Box("警告状态"); InputAssist.SetStatus(warning, InputStatus.Warning); Row(error, warning);
        Label("只读仍可选中复制；禁用使用禁用底色和文字色");
        Row(new DrawingTextBox { Width = FieldWidth, Text = "只读文本 / Read only", IsReadOnly = true }, new DrawingTextBox { Width = FieldWidth, Text = "禁用输入 / Disabled", IsEnabled = false });
        Label("前后缀、清除与计数 · Text 双向绑定普通 ViewModel");
        Main = new DrawingTextBox { Placeholder = "请输入账号 / Unicode / IME" };
        InputAssist.SetPrefix(Main, "账号"); InputAssist.SetSuffix(Main, "@mxui"); InputAssist.SetAllowClear(Main, true);
        InputAssist.SetShowCount(Main, true); InputAssist.SetCountLimit(Main, 24);
        Main.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<InputExampleModel, string>(Model, static m => m.Value, nameof(InputExampleModel.Value), BindingMode.TwoWay, static (m, value) => m.Value = value));
        Main.SetBinding(DrawingTextBox.IsReadOnlyProperty, new TypedBinding<InputExampleModel, bool>(Model, static m => m.IsReadOnly, nameof(InputExampleModel.IsReadOnly)));
        Children.Add(Main);
        var actions = new DrawingSpace { Wrap = true, Spacing = 12, ClipToBounds = false };
        actions.Children.Add(new DrawingButton { Content = "ViewModel 修改文字", Command = Model.Replace });
        actions.Children.Add(new DrawingButton { Content = "切换只读状态", Command = Model.ToggleReadOnly }); Children.Add(actions);
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<InputExampleModel, string>(Model, static m => m.Status, nameof(InputExampleModel.Status))); Children.Add(status);
        Label("Password · 显隐使用控件命令，掩码与敏感文本策略由控件负责");
        Password = new DrawingTextBox { IsPassword = true, Placeholder = "请输入密码", AutomationName = "密码示例" };
        Password.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<InputExampleModel, string>(Model, static m => m.Password, nameof(InputExampleModel.Password), BindingMode.TwoWay, static (m, value) => m.Password = value));
        InputAssist.SetAllowClear(Password, true);
        Children.Add(Password);
        var passwordLength = new DrawingTextBlock();
        passwordLength.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<InputExampleModel, string>(Model, static m => m.PasswordLength, nameof(InputExampleModel.PasswordLength)));
        Children.Add(passwordLength);
        Children.Add(new DrawingButton { Content = "模型替换示例密码", Command = Model.ReplacePassword });
        Label("TextArea · 换行、独立滚动和外侧字数统计");
        Area = new DrawingTextBox { Height = 128, AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap, Text = "多行编辑与输入法保持原有实现。\n中文 😀 e\u0301 / Hello / שלום مرحبا\n计数不截断业务文本。" };
        InputAssist.SetShowCount(Area, true); InputAssist.SetCountLimit(Area, 80); Children.Add(Area);
        Children.Add(new DrawingTextBlock { Text = "清除可以撤销；计数按文本元素统计，CountLimit 为提示阈值。外观动效跟随框架统一设置。", Wrapping = TextLayoutWrapping.Wrap });
        Label("TextArea · 标准滚动模板：浏览文字、滚动条和插入点");
        ScrollingArea = new DrawingTextBox { Height = 150, AcceptsReturn = true, AutomationName = "标准滚动文本区", Template = RenderSampleScrollingTextAreaTemplate.Create(),
            Text = string.Join("\n", Enumerable.Range(1, 40).Select(line => line % 7 == 0
                ? $"第 {line} 行 · 这一行特意很长，用来展示横向滚动条：" + string.Concat(Enumerable.Repeat("Mxui ScrollViewer ", 12))
                : $"第 {line} 行 · 输入或移动插入点时视图跟随，滚动条同步。")) };
        Children.Add(ScrollingArea);
        Children.Add(new DrawingButton { Content = "滚动文本区回到开头",
            Command = new Command(() => ScrollingArea.ScrollViewer?.ScrollTo(0, 0)) });
    }
    private const double FieldWidth = 300;
    private static DrawingTextBox Box(string placeholder, double width = FieldWidth) => new() { Width = width, Placeholder = placeholder };
    private void Label(string text, double size = 16) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
    private void Row(params DrawingTextBox[] fields)
    { var row = new DrawingSpace { Wrap = true, Spacing = 20, Alignment = SpaceAlignment.Center, ClipToBounds = false, Margin = new Thickness(4) }; foreach (var field in fields) row.Children.Add(field); Children.Add(row); }
}

public sealed class InputExampleModel : INotifyPropertyChanged
{
    private string _value = "Hello 中文 😀"; private bool _readOnly;
    private string _password = "DemoPassword";
    public string Password { get => _password; set { if (_password == value) return; _password = value; Changed(nameof(Password)); Changed(nameof(PasswordLength)); } }
    public string PasswordLength => $"模型密码长度：{Password.Length}";
    public Command ReplacePassword { get; }
    public string Value { get => _value; set { if (_value == value) return; _value = value; Changed(nameof(Value)); Changed(nameof(Status)); } }
    public bool IsReadOnly { get => _readOnly; set { if (_readOnly == value) return; _readOnly = value; Changed(nameof(IsReadOnly)); Changed(nameof(Status)); } }
    public string Status => $"ViewModel：{Value}；只读：{IsReadOnly}";
    public Command Replace { get; }
    public Command ToggleReadOnly { get; }
    public InputExampleModel()
    {
        Replace = new Command(() => Value = "MVVM 更新 · 中文 😀 e\u0301");
        ToggleReadOnly = new Command(() => IsReadOnly = !IsReadOnly);
        ReplacePassword = new Command(() => Password = "Sample-42");
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string property) => PropertyChanged?.Invoke(this, new(property));
}
