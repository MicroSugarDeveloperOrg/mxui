using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// DragDrop 的使用示例（应用内拖拽 v1 + OS 级拖入）。
///
/// <para>
/// <b>用法各两行</b>：源 <c>EnableDragDropSource()</c> + 订阅 <see cref="IDragSource.DragStarting"/>
/// （填 <see cref="DragData"/>）；目标 <c>EnableDropTarget()</c> + 订阅四个事件。
/// 本页把两者都接上了：把「源」拖到任一目标上松手，目标的 Enter / Leave 会当场换底色，
/// Drop 的文本 / 坐标 / 次数打到读数按钮上。
/// </para>
///
/// <para>
/// <b>OS 级拖入走同一套目标</b>：宿主注册了 <c>UseDragDrop&lt;DragDropProvider&gt;()</c> 的平台
///（WinForms / GTK3 / GTK4 / Wasm），从别的应用拖文本进来，
/// 命中的目标收到的是<b>同一组事件</b> —— 读数会显示"OS"来源（文本以 drop 时刻为准，
/// 悬停阶段各平台的文本可用性不同：GTK3 / 浏览器保护模式下是 null）。
/// </para>
///
/// <para>
/// <b>事件不冒泡</b>：命中的目标独占 —— 拖到 A 上 B 不会有任何事件。
/// </para>
///
/// <para>
/// ⚠️ 说明列用 Button 当标签（本页的既有惯例：显式给宽）；读数不自动刷新，
/// Drop / Enter / Leave 回调里直接写文本 —— 这些回调本身就在交互之后，无需额外刷新路径。
/// </para>
/// </summary>
public class DragDropWindow : Window
{
    readonly Button _readout;
    readonly Panel _targetA;
    readonly Panel _targetB;
    readonly Brush _aBase = new SolidColorBrush(Colors.LightGray);
    readonly Brush _aHot = new SolidColorBrush(Colors.LightGreen);
    readonly Brush _bBase = new SolidColorBrush(Colors.LightGray);
    readonly Brush _bHot = new SolidColorBrush(Colors.LightBlue);
    int _dragCounter;
    int _dropCount;

    public DragDropWindow()
    {
        Title = "DragDrop 验证";
        Width = 860;
        Height = 560;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Colors.White);

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 12,
            Padding = new Thickness(20),
        };

        // 说明列（Button 当标签的既有惯例：显式给宽）
        root.Children.Add(Caption("把「源」按住拖到任一目标上松手；也可从别的应用拖文本进来", 820));
        root.Children.Add(Caption("（OS 级拖入走同一套目标，读数会标出来源；事件不冒泡，命中的目标独占）", 820));

        // 三列：源 / 目标 A / 目标 B
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 40 };
        row.Children.Add(SourceColumn());
        row.Children.Add(TargetColumn("目标 A", out _targetA));
        row.Children.Add(TargetColumn("目标 B", out _targetB));
        root.Children.Add(row);

        // 读数
        _readout = new Button
        {
            Content = "Drop 计数 0 —— 把「源」拖到目标上试试（Enter/Leave 会换底色）",
            Width = 820,
            Height = 56,
        };
        root.Children.Add(_readout);

        Content = root;
    }

    Button Caption(string text, double width) =>
        new() { Content = text, Width = width, Height = 34 };

    StackPanel SourceColumn()
    {
        // ⚠️ 源必须是 Panel（PointerView + 平台桥转发指针事件）——
        // WinForms 的 Button 控件不走指针事件通道（点击经原生 Click → OnClick），
        // 用 Button 当源的话引擎收不到 PointerPressed，实机实测过。
        var source = new Panel
        {
            Width = 140,
            Height = 70,
            Background = new SolidColorBrush(Colors.LightGray),
        };

        // 诊断：指针通道是否通到源视图（平台桥是否转发）。按下后读数应立刻变化。
        source.PointerPressed += (_, _) =>
            _readout.Content = "源收到 PointerPressed ✓（指针通道通）—— 继续拖动…";

        var controller = source.EnableDragDropSource();
        controller.DragStarting += (_, e) =>
        {
            _dragCounter++;
            e.Data.Text = $"拖拽 #{_dragCounter}";
        };

        var column = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };
        column.Children.Add(Caption("源（按住拖动）", 150));
        column.Children.Add(source);
        return column;
    }

    StackPanel TargetColumn(string name, out Panel panel)
    {
        panel = new Panel
        {
            Width = 150,
            Height = 100,
            Background = new SolidColorBrush(Colors.LightGray),
        };

        var isA = name == "目标 A";
        var view = panel;   // lambda 里不能用 out 参数（CS1628），用本地副本
        var drop = panel.EnableDropTarget();

        // Enter / Leave 换底色：拖拽悬停的现场反馈（生命周期可直观看见）。
        drop.DragEnter += (_, _) =>
        {
            view.Background = isA ? _aHot : _bHot;
            _readout.Content = $"{name} DragEnter ✓";
        };
        drop.DragLeave += (_, _) =>
        {
            view.Background = isA ? _aBase : _bBase;
            _readout.Content = $"{name} DragLeave";
        };
        drop.DragOver += (_, e) =>
            _readout.Content = $"{name} Over ({e.X:0.#}, {e.Y:0.#})";

        drop.Drop += (_, e) =>
        {
            _dropCount++;
            view.Background = isA ? _aBase : _bBase;

            // 来源判定：Files 非空 = OS 文件拖入；文本以 "拖拽 #" 开头 = 应用内；否则 OS 文本。
            var origin = e.Data.Files.Count > 0 ? "OS 文件拖入"
                : string.IsNullOrEmpty(e.Data.Text) || (e.Data.Text ?? "").StartsWith("拖拽 #") ? "应用内"
                : "OS 拖入";
            var files = e.Data.Files.Count > 0
                ? $"  文件 {e.Data.Files.Count} 个: {string.Join(", ", e.Data.Files.Select(f => f.Name))}"
                : "";
            var text = e.Data.Files.Count > 0 ? "" : $"  文本: \"{e.Data.Text ?? "(无)"}\"";
            _readout.Content =
                $"Drop #{_dropCount} → {name}  来源: {origin}{text}{files}  位置: ({e.X:0.#}, {e.Y:0.#})";
        };

        var column = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };
        column.Children.Add(Caption(name, 150));
        column.Children.Add(panel);
        return column;
    }
}
