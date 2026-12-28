using System.Threading.Tasks;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>
/// 系统文件对话框的 Controls 侧实现：<b>打开文件 / 选择文件夹 / 保存文件</b> 三形态合一，
/// 由 <see cref="Mode"/> 选择。
///
/// <para>
/// ⚠️ <b>类名与能力范围不完全一致，这是已知的</b>：它叫 <c>OpenFileDialog</c>，
/// 但 <c>Mode = Save</c> 时它是保存对话框。名字沿用模块的命名。
/// 之所以不做成三个类型，理由写在 <see cref="FileDialogMode"/> 上 ——
/// 八平台的三套入口共享绝大部分配置面。
/// </para>
///
/// <para>
/// ⚠️ <b>另一个已知问题：本类名与 <c>System.Windows.Forms.OpenFileDialog</c> 重名</b>
/// （2026-09-19 `[实测]`）。一个同时写了
/// <c>using System.Windows.Forms;</c> 与 <c>using MicroSugar.Mxui;</c> 的应用
/// 在不带限定名地写 <c>new OpenFileDialog()</c> 时会得到
/// <c>error CS0104: "OpenFileDialog" 是"System.Windows.Forms.OpenFileDialog"和"MicroSugar.Mxui.OpenFileDialog"之间的不明确的引用</c>。
/// WPF 的 <c>Microsoft.Win32.OpenFileDialog</c> 同理。
/// 八个桥接层不受影响（它们只引用 <c>Core</c>、不引用 <c>Controls</c>）；
/// 受影响的是应用代码。
/// </para>
///
/// <para>
/// <b>不改名，用命名空间隔离</b>。
/// 两个同名类型各自在自己的命名空间里
/// 都叫对了名字，冲突只发生在"应用同时 <c>using</c> 两边、且对该名字不带限定"这一种写法上 ——
/// 而那是应用侧**一行别名**就能解决的：
/// </para>
///
/// <code>
/// using Mxui = MicroSugar.Mxui;            // 与 System.Windows.Forms 并存时的隔离手法
///
/// var dialog = new Mxui.OpenFileDialog();     // 或只对被撞的那个类型写全限定名
/// </code>
///
/// <para>
/// 让框架为"某个平台恰好有同名类型"改名（<c>FileDialog</c> / <c>SystemFileDialog</c> …）
/// 代价更大：会偏离 已定的模块命名，而重名本身并不构成语义问题。
/// </para>
///
/// <para>
/// <b>它是"虚拟对象"档，不是控件</b>：继承 <see cref="MxObject"/> 而不是 <see cref="View"/>，
/// 所以没有 <c>Width</c> / <c>Height</c> / <c>Margin</c> / <c>Background</c> 那一整批
/// 布局成员，也<b>不进视觉树</b>。完整判据见 <see cref="IFileDialog"/>。
/// </para>
///
/// <para>
/// <b>呈现走 handler 侧的能力接口</b>（照抄 WebView 的既有范式）：
/// 本类只做两件事 —— 把"平台支不支持"如实公开出来（<see cref="IsSupported"/>）；
/// 不支持时返回<b>中性值</b>（<see cref="ShowAsync"/> 返回 <c>null</c>，<b>绝不抛</b>）。
/// 用本类而不是 handler 做门面的理由：使用者的手里只有这个对象，没有 handler。
/// </para>
///
/// <example>
/// <code>
/// var dialog = new OpenFileDialog
/// {
///     Title = "选择要导入的图片",
///     AllowMultiple = true,
///     SuggestedStartLocation = FilePickerLocation.Pictures,
/// };
/// dialog.Filters.Add(FileTypeFilter.FromExtensions("图片", ".png", ".jpg"));
///
/// var result = await dialog.ShowAsync(owner);
/// if (result is null) return;               // 平台不支持
/// if (result.IsCanceled) return;            // 用户取消
/// foreach (var file in result.Files)
///     using var stream = await file.OpenReadAsync();
/// </code>
/// </example>
/// </summary>
public sealed class OpenFileDialog : MxObject, IFileDialog
{
    /// <summary>Creates a file dialog using the current application's handler.</summary>
    public OpenFileDialog() { }

    internal OpenFileDialog(MxuiApplication app) : base(app, allowMissingHandler: true) { }

    /// <summary>
    /// 对话框形态。默认 <see cref="FileDialogMode.Open"/>。语义见 <see cref="IFileDialog.Mode"/>。
    /// </summary>
    public static readonly BindableProperty<OpenFileDialog, FileDialogMode> ModeProperty =
        BindableProperty<OpenFileDialog, FileDialogMode>.Create(
            nameof(Mode),
            defaultValue: FileDialogMode.Open);

    /// <inheritdoc cref="ModeProperty" />
    public FileDialogMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>对话框标题。默认 <c>null</c>。语义（含 WinUI 无标题这一条）见 <see cref="IFileDialog.Title"/>。</summary>
    public static readonly BindableProperty<OpenFileDialog, string?> TitleProperty =
        BindableProperty<OpenFileDialog, string?>.Create(
            nameof(Title),
            defaultValue: null);

    /// <inheritdoc cref="TitleProperty" />
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>
    /// 是否允许多选。默认 <c>false</c>。
    /// ⚠️ 仅 <see cref="FileDialogMode.Open"/> 与 <see cref="FileDialogMode.SelectFolder"/> 有效，
    /// 见 <see cref="IFileDialog.AllowMultiple"/>。
    /// </summary>
    public static readonly BindableProperty<OpenFileDialog, bool> AllowMultipleProperty =
        BindableProperty<OpenFileDialog, bool>.Create(
            nameof(AllowMultiple),
            defaultValue: false);

    /// <inheritdoc cref="AllowMultipleProperty" />
    public bool AllowMultiple
    {
        get => GetValue(AllowMultipleProperty);
        set => SetValue(AllowMultipleProperty, value);
    }

    /// <summary>初始目录（文件系统路径）。默认 <c>null</c>。部分平台忽略，见 <see cref="IFileDialog.InitialDirectory"/>。</summary>
    public static readonly BindableProperty<OpenFileDialog, string?> InitialDirectoryProperty =
        BindableProperty<OpenFileDialog, string?>.Create(
            nameof(InitialDirectory),
            defaultValue: null);

    /// <inheritdoc cref="InitialDirectoryProperty" />
    public string? InitialDirectory
    {
        get => GetValue(InitialDirectoryProperty);
        set => SetValue(InitialDirectoryProperty, value);
    }

    /// <summary>抽象的建议起始位置。默认 <see cref="FilePickerLocation.Unspecified"/>。语义见 <see cref="FilePickerLocation"/>。</summary>
    public static readonly BindableProperty<OpenFileDialog, FilePickerLocation> SuggestedStartLocationProperty =
        BindableProperty<OpenFileDialog, FilePickerLocation>.Create(
            nameof(SuggestedStartLocation),
            defaultValue: FilePickerLocation.Unspecified);

    /// <inheritdoc cref="SuggestedStartLocationProperty" />
    public FilePickerLocation SuggestedStartLocation
    {
        get => GetValue(SuggestedStartLocationProperty);
        set => SetValue(SuggestedStartLocationProperty, value);
    }

    /// <summary>
    /// 建议的文件名（含扩展名）。默认 <c>null</c>。
    /// ⚠️ 仅 <see cref="FileDialogMode.Save"/> 有效，见 <see cref="IFileDialog.SuggestedFileName"/>。
    /// </summary>
    public static readonly BindableProperty<OpenFileDialog, string?> SuggestedFileNameProperty =
        BindableProperty<OpenFileDialog, string?>.Create(
            nameof(SuggestedFileName),
            defaultValue: null);

    /// <inheritdoc cref="SuggestedFileNameProperty" />
    public string? SuggestedFileName
    {
        get => GetValue(SuggestedFileNameProperty);
        set => SetValue(SuggestedFileNameProperty, value);
    }

    /// <summary>内容呈现方式。默认 <see cref="FilePickerViewMode.List"/>。不支持的平台静默忽略。</summary>
    public static readonly BindableProperty<OpenFileDialog, FilePickerViewMode> ViewModeProperty =
        BindableProperty<OpenFileDialog, FilePickerViewMode>.Create(
            nameof(ViewMode),
            defaultValue: FilePickerViewMode.List);

    /// <inheritdoc cref="ViewModeProperty" />
    public FilePickerViewMode ViewMode
    {
        get => GetValue(ViewModeProperty);
        set => SetValue(ViewModeProperty, value);
    }

    /// <summary>确认按钮文案。默认 <c>null</c>（用平台默认）。部分平台无此能力，见 <see cref="IFileDialog.CommitButtonText"/>。</summary>
    public static readonly BindableProperty<OpenFileDialog, string?> CommitButtonTextProperty =
        BindableProperty<OpenFileDialog, string?>.Create(
            nameof(CommitButtonText),
            defaultValue: null);

    /// <inheritdoc cref="CommitButtonTextProperty" />
    public string? CommitButtonText
    {
        get => GetValue(CommitButtonTextProperty);
        set => SetValue(CommitButtonTextProperty, value);
    }

    // MxObject 的基类构造阶段已装配 Handler 并执行 Mapper，
    // 所以集合必须延迟创建（与 TrayIcon.Menu 同一处理，见那里的注释）。
    private FileTypeFilterCollection? _filters;

    /// <summary>
    /// 文件类型过滤器集合。默认空（不过滤）。
    /// 增删改会自动通知平台，见 <see cref="FileTypeFilterCollection"/>。
    /// </summary>
    public FileTypeFilterCollection Filters => _filters ??= new FileTypeFilterCollection(this);

    /// <summary>
    /// 本平台能否真的弹出文件对话框
    /// （即 Handler 是否实现了 <see cref="IFileDialogPresenter"/>）。
    ///
    /// <para>
    /// <b>为什么这个位必须存在</b>：<see cref="ShowAsync"/> 在不支持时返回 <c>null</c>，
    /// 而 <c>null</c> 同时也可以是"这次呈现起不来"。
    /// 两种处境的表现一模一样，只有本属性能把它们分开 ——
    /// 而使用方对这两件事的处理通常不同（前者要给替代路径，后者多半只是安静收场）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么留在契约里，即使按设计八个桥都会实现它</b>：
    /// 它承载的是"<b>某个桥在某个模式上做不了</b>"这一天的表达能力 ——
    /// 例如 Wasm 的 Save 目前只能降级成"触发下载"。
    /// 一个恒为 <c>true</c> 的能力位<b>没有害处</b>，而在真的需要区分时
    /// 补一个能力位是<b>破坏性变更</b>（八桥都要跟着改）。
    /// 这与 <see cref="IDisplayProvider.IsSupported"/> 是同一个姿态：
    /// 让"这里不支持"是一句有据可查的结论，而不是一个静默的黑洞。
    /// </para>
    /// </summary>
    public bool IsSupported => Handler is IFileDialogPresenter;

    /// <summary>
    /// 呈现对话框并等用户操作，返回结果。完整语义（含三条出路、以及
    /// <paramref name="owner"/> 为什么是 <see cref="IVirtualView"/>）写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上。
    ///
    /// <para>
    /// <b>不支持时返回 <c>null</c>，不抛</b>：这是本框架契约接口的硬约束。
    /// 用 <see cref="IsSupported"/> 区分"平台不支持"与"这次没起来"。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 必须在 UI 线程上调用</b>：八平台的原生对话框都要在持有 UI 线程上下文的
    /// 地方弹出（WinForms 要在 STA 线程跑消息循环、macOS 要 <c>Begin</c>/<c>BeginSheet</c>、
    /// Android 要 <c>Activity.StartActivityForResult</c>）。
    /// 与 <c>ApplicationBuilder.Build()</c> 的落点要求是同一个道理 ——
    /// 时序框架不做跨线程编排，那属于调用方的意图。
    /// </para>
    /// </summary>
    public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
        => Handler is IFileDialogPresenter presenter
            ? presenter.ShowAsync(owner)
            : Task.FromResult<FileDialogResult?>(null);

    /// <summary>
    /// 本对象不持有平台侧的资源句柄 —— 原生对话框对象归桥的
    /// <c>PlatformView&lt;T&gt;</c> 所有，随 <c>DisconnectHandler</c> 一同释放，
    /// 所以这里无需额外收尾（与 <see cref="ITrayIcon"/> 要显式清菜单不同）。
    /// </summary>
    protected override void OnDispose(bool disposing) { }
}
