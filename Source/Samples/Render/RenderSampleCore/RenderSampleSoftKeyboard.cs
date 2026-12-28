using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleSoftKeyboard : DrawingStack
{
    public RenderSampleSoftKeyboard()
    {
        Spacing = 12;
        var model = new SoftKeyboardExampleModel(OpenNativeWindow);
        this[!Adaptive.IdiomProperty] = TypedBinding.Create(model, static value => value.DeviceOverride, nameof(model.DeviceOverride));
        // The foundation has no Chinese input method; the extension samples register one.
        var composes = RenderSampleRegistration.InputMethodFactory is not null;
        Children.Add(new DrawingTextBlock { Text = "跟随应用环境与外部视口：手机或窄屏时完整键盘停靠到窗口底部，桌面宽屏仍内嵌；切换布局保留当前输入目标" + (composes ? "及拼音" : "") + "。系统键盘已显示时不会叠加自绘键盘。", Wrapping = TextLayoutWrapping.Wrap });
        var layout = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        layout.Children.Add(new DrawingButton { Content = "跟随环境", Focusable = false, Command = model.FollowEnvironmentCommand });
        layout.Children.Add(new DrawingButton { Content = "手机呈现", Focusable = false, Command = model.PhoneCommand });
        layout.Children.Add(new DrawingButton { Content = "桌面呈现", Focusable = false, Command = model.DesktopCommand });
        Children.Add(layout);
        if (MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.TryGetDrawingSoftKeyboardOptions(out var options))
        {
            var automatic = new DrawingSwitch { Focusable = false, AutomationName = "全局自动打开自绘键盘" };
            automatic[!DrawingSwitch.IsCheckedProperty] = TypedBinding.Create(options, static value => value.AutoShow,
                nameof(options.AutoShow), static (value, enabled) => value.AutoShow = enabled);
            Children.Add(new DrawingTextBlock { Text = "全局自动显示：仅无实体键盘且系统软键盘未显示时生效；状态未知时不自动打开。", Wrapping = TextLayoutWrapping.Wrap });
            Children.Add(automatic);
        }
        Children.Add(new DrawingTextBlock { Text = !composes ? "自绘软键盘：大小写与数字／符号，长按自绘退格连续删除。设置 InputMethod 后可以输入中文，例如 Mxui.Input.Pinyin 扩展。" : "离线自绘软键盘：全拼预编辑、候选翻页、空格选词、大小写与数字／符号。已有拼音时，实体键盘字母可继续拼音；粘贴、外部改值或系统输入法接管会取消旧候选。方向键选择候选（上下移动四格）、Enter／空格选词、Escape 取消、Backspace 删除拼音、PageUp／PageDown 翻页；选词后再次 Enter 才执行输入框动作。长按自绘退格连续删除；密码不查询或播报候选。", Wrapping = TextLayoutWrapping.Wrap });
        var first = new DrawingTextBox { UseSystemSoftKeyboard = false, ReturnKey = TextInputReturnKey.Next, Placeholder = "姓名 / 下一项", Height = 44 };
        first[!DrawingTextBox.TextProperty] = TypedBinding.Create(model, static value => value.Name, nameof(model.Name), static (value, text) => value.Name = text);
        var query = new DrawingTextBox { UseSystemSoftKeyboard = false, ReturnKey = TextInputReturnKey.Search, ReturnCommand = model.SearchCommand, Placeholder = "搜索 / ICommand + CanExecute", Height = 44 };
        query[!DrawingTextBox.TextProperty] = TypedBinding.Create(model, static value => value.Query, nameof(model.Query), static (value, text) => value.Query = text);
        var notes = new DrawingTextBox { UseSystemSoftKeyboard = false, AcceptsReturn = true, ReturnKey = TextInputReturnKey.Return, Placeholder = "多行 / 换行", Height = 88 };
        notes[!DrawingTextBox.TextProperty] = TypedBinding.Create(model, static value => value.Notes, nameof(model.Notes), static (value, text) => value.Notes = text);
        Children.Add(first); Children.Add(query); Children.Add(notes);
        var keyboard = new DrawingSoftKeyboard { InputMethod = RenderSampleRegistration.InputMethodFactory?.Invoke() };
        var hideOnBlur = new DrawingSwitch { Focusable = false, AutomationName = "离开输入区域自动收起键盘" };
        hideOnBlur[!DrawingSwitch.IsCheckedProperty] = TypedBinding.Create(model, static value => value.AutoHide,
            nameof(model.AutoHide), static (value, enabled) => value.AutoHide = enabled);
        keyboard[!DrawingSoftKeyboard.AutoHideOnFocusLostProperty] = TypedBinding.Create(model, static value => value.AutoHide, nameof(model.AutoHide));
        Children.Add(new DrawingTextBlock { Text = "离开输入区域自动收起（输入框之间切换不收起）", Wrapping = TextLayoutWrapping.Wrap });
        Children.Add(hideOnBlur);
        Children.Add(new DrawingButton { Content = "将焦点移出输入框，验证自动收起" });
        var announcements = new DrawingSwitch { IsChecked = true, AutomationName = "播报拼音候选" };
        announcements[!DrawingSwitch.IsCheckedProperty] = TypedBinding.Create(model, static value => value.CandidateAnnouncements, nameof(model.CandidateAnnouncements), static (value, enabled) => value.CandidateAnnouncements = enabled);
        keyboard[!DrawingSoftKeyboard.AreCandidateAnnouncementsEnabledProperty] = TypedBinding.Create(model, static value => value.CandidateAnnouncements, nameof(model.CandidateAnnouncements));
        Children.Add(announcements);
        keyboard[!DrawingSoftKeyboard.ModeProperty] = TypedBinding.Create(model, static value => value.Mode, nameof(model.Mode), static (value, mode) => value.Mode = mode);
        keyboard[!DrawingSoftKeyboard.IsOpenProperty] = TypedBinding.Create(model, static value => value.KeyboardOpen, nameof(model.KeyboardOpen), static (value, open) => value.KeyboardOpen = open);
        var actions = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        actions.Children.Add(new DrawingButton { Content = "显示键盘", Focusable = false, Command = model.OpenCommand });
        if (keyboard.InputMethod is not null)
            actions.Children.Add(new DrawingButton { Content = "中文全拼", Focusable = false, Command = model.PinyinCommand });
        actions.Children.Add(new DrawingButton { Content = "数字键盘", Focusable = false, Command = model.NumericCommand });
        actions.Children.Add(new DrawingButton { Content = "打开 native TextBox 验证窗口", Focusable = false, Command = model.NativeCommand });
        Children.Add(actions);
        var overlayActions = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        var drawerButton = new DrawingButton { Content = "抽屉内输入与嵌套 Modal" };
        drawerButton.Command = new Command(() => OpenInputOverlay(drawerButton, false));
        var modalButton = new DrawingButton { Content = "Modal 内输入与焦点返回" };
        modalButton.Command = new Command(() => OpenInputOverlay(modalButton, true));
        overlayActions.Children.Add(drawerButton); overlayActions.Children.Add(modalButton);
        Children.Add(overlayActions); Children.Add(keyboard);
        var status = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
        status[!DrawingTextBlock.TextProperty] = TypedBinding.Create(model, static value => value.Status, nameof(model.Status)); Children.Add(status);
    }
    private static void OpenInputOverlay(IDrawingElement anchor, bool modal)
    {
        var first = new DrawingTextBox { Placeholder = "弹层姓名 / 下一项", RichText = RichTextDocument.FromText(string.Empty), UseSystemSoftKeyboard = false, ReturnKey = TextInputReturnKey.Next, Height = 44 };
        var second = new DrawingTextBox { Placeholder = "弹层备注 / 上一项", RichText = new RichTextDocument(new[] { new RichTextRun("富文本备注", new(Color: Colors.Red)) }), UseSystemSoftKeyboard = false, ReturnKey = TextInputReturnKey.Previous, Height = 44 };
        var keyboard = new DrawingSoftKeyboard { InputMethod = RenderSampleRegistration.InputMethodFactory?.Invoke(), Mode = RenderSampleRegistration.DefaultKeyboardMode };
        var form = new DrawingStack { Spacing = 8 };
        form.Children.Add(new DrawingTextBlock { Text = "键盘只编辑当前模态层。可复制红色备注，在姓名框预编辑期间粘贴并撤销，检查富文本样式。Ctrl+X 剪切原选区，Ctrl+Z 撤销已提交编辑；Delete 不删除预编辑末尾之后的已提交文字。Escape 关闭最内层并返回原触发项；退出动画中停止输入。", Wrapping = TextLayoutWrapping.Wrap });
        form.Children.Add(first); form.Children.Add(second);
        if (!modal)
        {
            form.Children.Add(new DrawingComboBox { ItemsSource = new[] { "普通表单", "嵌套选择" }, PlaceholderText = "原生弹层选择不会关闭抽屉", PopupPresentationMode = DrawingPopupPresentationMode.Native, Height = 36 });
            var nested = new DrawingButton { Content = "打开内层 Modal" };
            nested.Command = new Command(() => OpenInputOverlay(nested, true)); form.Children.Add(nested);
        }
        form.Children.Add(keyboard);
        DrawingOverlayPopup popup = modal
            ? new DrawingOverlayMessageBox { Title = "Modal 自绘输入", Width = 720, IsCentered = true }
            : new DrawingDrawer { Title = "Drawer 自绘输入", Extent = 720 };
        popup.Content = form;
        if (popup.Show(anchor)) first.Focus();
    }
    private static void OpenNativeWindow()
    {
        var editor = new TextBox { Text = "native：姓名 / 下一项", UseSystemSoftKeyboard = false, ReturnKey = TextInputReturnKey.Next, Width = 960, Height = 44 };
        var second = new TextBox { Text = "native：备注 / 上一项", UseSystemSoftKeyboard = false, ReturnKey = TextInputReturnKey.Previous, Width = 960, Height = 44 };
        var password = new TextBox { UseSystemSoftKeyboard = false, IsPassword = true, ReturnKey = TextInputReturnKey.Done, Width = 960, Height = 44 };
        var keyboard = new DrawingSoftKeyboard { InputMethod = RenderSampleRegistration.InputMethodFactory?.Invoke(), Mode = RenderSampleRegistration.DefaultKeyboardMode };
        var scene = new DrawingScene { Content = keyboard };
        var window = new Window { Title = "native TextBox + 自绘中文软键盘", Width = 1000, Height = 700 };
        password.ReturnCommand = new Command(() => window.Title = "已确认 native 输入");
        var form = new StackPanel { Spacing = 8 };
        form.Children.Add(editor); form.Children.Add(second); form.Children.Add(password);
        form.Children.Add(new Button { Content = "显示自绘键盘并输入姓名", Command = new Command(() => { keyboard.IsOpen = true; editor.Focus(); }), Width = 960, Height = 44 });
        var grid = new Grid(); grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1)));
        grid.Children.Add(form); var content = new DrawingContentView(scene); Grid.SetRow(content, 1); grid.Children.Add(content);
        window.Content = grid; window.Show();
    }
    private sealed class SoftKeyboardExampleModel : BindableObject
    {
        private string _name = string.Empty, _query = string.Empty, _notes = string.Empty, _status = "可输入 nihao、zhongguo、nihaoshijie；使用 v 输入 ü，使用 ' 指定音节边界。词库首次按需加载。";
        private bool _open = true, _candidateAnnouncements = true, _autoHide = true; private SoftKeyboardMode _mode = RenderSampleRegistration.DefaultKeyboardMode;
        private AdaptiveIdiom? _deviceOverride;
        public AdaptiveIdiom? DeviceOverride { get => _deviceOverride; set => SetProperty(ref _deviceOverride, value); }
        public bool CandidateAnnouncements { get => _candidateAnnouncements; set => SetProperty(ref _candidateAnnouncements, value); }
        public bool AutoHide { get => _autoHide; set => SetProperty(ref _autoHide, value); }
        public string Name { get => _name; set => SetProperty(ref _name, value); }
        public string Query { get => _query; set { if (SetProperty(ref _query, value)) ((Command)SearchCommand).RaiseCanExecuteChanged(); } }
        public string Notes { get => _notes; set => SetProperty(ref _notes, value); }
        public string Status { get => _status; set => SetProperty(ref _status, value); }
        public bool KeyboardOpen { get => _open; set => SetProperty(ref _open, value); }
        public SoftKeyboardMode Mode { get => _mode; set => SetProperty(ref _mode, value); }
        public ICommand SearchCommand { get; }
        public ICommand OpenCommand { get; }
        public ICommand PinyinCommand { get; }
        public ICommand NumericCommand { get; }
        public ICommand NativeCommand { get; }
        public ICommand FollowEnvironmentCommand { get; }
        public ICommand PhoneCommand { get; }
        public ICommand DesktopCommand { get; }
        internal SoftKeyboardExampleModel(Action openNative)
        {
            SearchCommand = new Command(() => Status = "搜索：" + Query, () => !string.IsNullOrWhiteSpace(Query));
            OpenCommand = new Command(() => KeyboardOpen = true);
            PinyinCommand = new Command(() => { Mode = SoftKeyboardMode.Pinyin; KeyboardOpen = true; });
            NumericCommand = new Command(() => { Mode = SoftKeyboardMode.Numeric; KeyboardOpen = true; });
            NativeCommand = new Command(openNative);
            FollowEnvironmentCommand = new Command(() => DeviceOverride = null);
            PhoneCommand = new Command(() => DeviceOverride = AdaptiveIdiom.Phone);
            DesktopCommand = new Command(() => DeviceOverride = AdaptiveIdiom.Desktop);
        }
    }
}
