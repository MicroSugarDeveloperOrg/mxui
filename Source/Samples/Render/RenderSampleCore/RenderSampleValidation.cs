using System.Collections;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One shared form, including AOT-safe two-way binding and asynchronous model validation.</summary>
public sealed class RenderSampleValidation : DrawingStack
{
    readonly FormModel _model = new();
    readonly DataValidationGroup _form = new();
    readonly AsyncDataValidator<string> _nameValidation;
    readonly DrawingButton _submit = new() { Content = "等待校验并提交" };
    readonly DrawingTextBlock _pending = new();
    public DrawingTextBox NameInput { get; } = new() { Placeholder = "至少两个字符；admin 为异步保留名称" };
    public DrawingTextBox AgeInput { get; } = new() { Placeholder = "年龄 1—120；输入 abc 查看转换错误" };
    public DrawingTextBlock Status { get; } = new() { Wrapping = Rendering.TextLayoutWrapping.Wrap };
    public RenderSampleValidation()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "统一校验：模型错误、回写/转换错误、字段提示、表单汇总与无障碍提示。", Wrapping = Rendering.TextLayoutWrapping.Wrap });
        NameInput.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<FormModel, string>(_model, static model => model.Name,
            nameof(FormModel.Name), BindingMode.TwoWay, static (model, value) => model.Name = value));
        AgeInput.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<FormModel, string>(_model, static model => model.Age.ToString(CultureInfo.InvariantCulture),
            nameof(FormModel.Age), BindingMode.TwoWay, static (model, value) => model.Age = int.Parse(value, CultureInfo.InvariantCulture)));
        Children.Add(NameInput); Children.Add(new DrawingValidationMessage { Target = NameInput });
        Children.Add(AgeInput); Children.Add(new DrawingValidationMessage { Target = AgeInput });
        _form.Add(NameInput, DrawingTextBox.TextProperty); _form.Add(AgeInput, DrawingTextBox.TextProperty);
        _nameValidation = new AsyncDataValidator<string>(NameInput, DrawingTextBox.TextProperty, CheckNameAsync);
        _form.Add(_nameValidation);
        NameInput.PropertyChanged += NameChanged;
        _form.ValidationStateChanged += FormStateChanged;
        Children.Add(_pending);
        Children.Add(new DrawingValidationMessage { Target = _form });
        _submit.Click += Submit;
        Children.Add(_submit); Children.Add(Status);
        _ = _nameValidation.ValidateAsync(NameInput.Text ?? "");
        FormStateChanged(this, EventArgs.Empty);
    }
    static async Task<IReadOnlyList<DataValidationError>> CheckNameAsync(string value, CancellationToken token)
    {
        if (value.Length < 2) return Array.Empty<DataValidationError>(); // Synchronous model owns the required rule.
        await Task.Delay(300, token);
        return value.Equals("admin", StringComparison.OrdinalIgnoreCase) ? new[] { new DataValidationError("admin 是保留名称。") } : Array.Empty<DataValidationError>();
    }
    void NameChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(DrawingTextBox.Text)) _ = _nameValidation.ValidateAsync(NameInput.Text ?? ""); }
    void FormStateChanged(object? sender, EventArgs args)
    {
        if (IsDisposed) return;
        _pending.Text = _form.IsValidating ? "名称校验中；点击提交会等待最新结果。" : "校验状态：" + _form.ValidationStatus;
        _submit.IsEnabled = !_form.IsSubmitting;
    }
    async void Submit(object? sender, ClickEventArgs args)
    {
        try
        {
            var name = ""; var age = 0;
            var result = await _form.SubmitAsync(async token =>
            { name = _model.Name; age = _model.Age; await Task.Delay(150, token); });
            DispatchStatus(result == DataFormSubmitResult.Submitted ? $"已提交：{name} / {age}" : "提交结果：" + result);
        }
        catch (Exception error) { DispatchStatus("提交失败：" + error.Message); }
    }
    void DispatchStatus(string text)
    {
        void Apply() { if (!IsDisposed) Status.Text = text; }
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        if (dispatcher?.IsInvokeRequired == true) dispatcher.Invoke(Apply); else Apply();
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        base.OnVisualRootChanged(args);
        if (_nameValidation is null) return;
        if (args.NewRoot is null) { _form.CancelSubmission(); _nameValidation.Cancel(); }
        else _ = _nameValidation.ValidateAsync(NameInput.Text ?? "");
    }
    protected override void OnDispose()
    {
        NameInput.PropertyChanged -= NameChanged; _form.ValidationStateChanged -= FormStateChanged; _submit.Click -= Submit;
        _form.Dispose(); _nameValidation.Dispose(); _model.Dispose(); base.OnDispose();
    }
    sealed class FormModel : INotifyPropertyChanged, INotifyDataErrorInfo, IDisposable
    {
        string _name = ""; int _age; string? _nameError = "姓名至少两个字符。";
        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                _nameError = value.Length < 2 ? "姓名至少两个字符。" : null;
                PropertyChanged?.Invoke(this, new(nameof(Name))); ErrorsChanged?.Invoke(this, new(nameof(Name)));
            }
        }
        public int Age { get => _age; set { _age = value; PropertyChanged?.Invoke(this, new(nameof(Age))); ErrorsChanged?.Invoke(this, new(nameof(Age))); } }
        public bool HasErrors => _nameError is not null || Age is < 1 or > 120;
        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
        public IEnumerable GetErrors(string? propertyName) => propertyName switch
        {
            nameof(Name) => _nameError is null ? Array.Empty<string>() : new[] { _nameError },
            nameof(Age) => Age is < 1 or > 120 ? new[] { "年龄必须为 1—120。" } : Array.Empty<string>(),
            _ => Array.Empty<string>()
        };
        public void Dispose() { PropertyChanged = null; ErrorsChanged = null; }
    }
}
