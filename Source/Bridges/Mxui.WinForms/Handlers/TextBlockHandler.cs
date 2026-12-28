using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Label>>;
// 与 ButtonHandler 同一套别名约定：裸名 Size/Point 被 Core 抢走、
// Media 的 Brush/Color 与 System.Drawing 构成 CS0104 二义 —— 平台侧同名类型一律写全名。
using WinFormsSize = System.Drawing.Size;
using WinFormsPoint = System.Drawing.Point;

using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="ITextBlock"/> 的 WinForms 落地：宿主 <see cref="System.Windows.Forms.Label"/>。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// 换行、行数上限和省略由 <see cref="TextLabel"/> 绘制，测量侧（<see cref="TextMeasurer"/>）
/// 用同一组格式，"量出来的"就是"画出来的"。
/// <see cref="ITextBlock.LineHeight"/> / <see cref="ITextBlock.Direction"/> /
/// <see cref="ITextBlock.Language"/> 在本桥<b>静默降级</b>（收下通知、不落任何原生属性），测量侧同样忽略。
/// </para>
///
/// <para>
/// <b>AutoSize 必须关</b>：框架的布局权威在 Core（平台照旧只收一个
/// <see cref="LayoutCommands.SetFrame"/>），Label 的 AutoSize 是第二个布局权威，
/// 开着它会跟 SetFrame 打架。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<Label>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter, INativeThemeScope
{
    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }

    // "我干预过"的记账（与 ButtonHandler 同一模式）：让"不干预"能精确还原一次，
    // 而不是每次都 Reset 触发无谓重绘。handler 会被复用，DisconnectHandler 里归零。
    bool _hasLocalBackColor;
    bool _hasLocalForeColor;
    NativeThemeColors? _scopeColors;
    bool _hasLocalFont;

    public static IPropertyMapper<ITextBlock, ITextBlockHander> TextBlockMapper = new PropertyMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBlock.Text)] = MapText,
        [nameof(ITextBlock.TextStyle)] = MapTextStyle,
        [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBlock.Trimming)] = MapLines,
        [nameof(ITextBlock.Wrapping)] = MapLines,
        [nameof(ITextBlock.MaxLines)] = MapLines,

        // 前景键注册在本桥自己的 TextBlockMapper 上，理由见 IForegroundSetter ——
        // 与 ButtonMapper 共用 Core 的 ForegroundMapping.Map 闸门（IForeground 泛化后同一份）。
        [nameof(ITextBlock.Foreground)] = ForegroundMapping.Map,

        [nameof(ITextBlock.Width)] = MapWidth,
        [nameof(ITextBlock.Height)] = MapHeight,
    };

    public static ICommandMapper<ITextBlock, ITextBlockHander> TextBlockCommandMapper = new CommandMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Label> CreatePlatformElement()
    {
        var label = new TextLabel();
        return new PlatformView<Label>(label, label.Handle, label.Dispose);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传（点击/键盘归未来的交互控件）。
    // 基类的抽象成员必须显式落一个空实现。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<Label> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<Label> platformView)
    {
        _hasLocalBackColor = false;
        _hasLocalForeColor = false;
        _hasLocalFont = false;
        _scopeColors = null;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 WinForms 落地。
    /// Label 与 Button 不同：<c>BackColor</c> 没有 <c>FlatStyle.System</c> 那个吞色的坑，
    /// 但渐变/贴图同样没有原生表达 —— 降级为撤下底色（与按钮侧同一立场）。
    /// </summary>
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        if (PlatformView?.View is not { } label) return;

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasLocalBackColor) return;
            _hasLocalBackColor = false;
            label.ResetBackColor();
            return;
        }

        var color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (label.BackColor == color) return;

        _hasLocalBackColor = true;
        label.BackColor = color;
    }

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
    {
        _scopeColors = NativeThemeColors.For(variant);
        if (PlatformView?.View is not { } label) return;
        if (!_hasLocalForeColor) { if (_scopeColors is { } scope) label.ForeColor = scope.Text; else label.ResetForeColor(); }
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 WinForms 落地 —— 与 ButtonHandler 逐行同构：
    /// 一切 <see cref="MicroSugar.Mxui.Media.Color"/> 值都能落地（<c>Label.ForeColor</c> 收颜色，无降级分支）；
    /// "不干预"是 <c>ResetForeColor</c>（交还 <see cref="Control.DefaultForeColor"/>）。
    /// </summary>
    void IForegroundSetter.SetForeground(MicroSugar.Mxui.Media.Color? color)
    {
        if (PlatformView?.View is not { } label) return;

        if (color is not { } c)
        {
            if (!_hasLocalForeColor) return;
            _hasLocalForeColor = false;
            if (_scopeColors is { } scope) label.ForeColor = scope.Text; else label.ResetForeColor();
            return;
        }

        var foreColor = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (_hasLocalForeColor && label.ForeColor == foreColor) return;

        _hasLocalForeColor = true;
        label.ForeColor = foreColor;
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView?.View;
        if (label is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (label.Text != text) label.Text = text;
    }

    /// <summary>
    /// 字体落地。<see cref="GdiFonts.FromDescriptor"/> 负责描述符 → GDI <see cref="System.Drawing.Font"/>
    /// 的换算与缓存；TextStyle 为默认实例时<b>不写</b> <c>label.Font</c> ——
    /// "平台默认字体"的语义就是保留 <see cref="Control.DefaultFont"/> 的主题观感。
    /// </summary>
    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView?.View;
        if (label is null) return;

        var handler = (TextBlockHandler)viewHandler;
        var font = GdiFonts.FromDescriptor(virtualView.TextStyle);
        if (font is null)
        {
            // 默认实例（不干预）：撤下本地值，交还平台默认字体。
            if (!handler._hasLocalFont) return;
            handler._hasLocalFont = false;
            label.ResetFont();
            return;
        }

        if (handler._hasLocalFont && ReferenceEquals(label.Font, font)) return;

        handler._hasLocalFont = true;
        label.Font = font;
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView?.View;
        if (label is null) return;

        var align = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => ContentAlignment.MiddleCenter,
            TextLayoutAlignment.End => ContentAlignment.TopRight,
            _ => ContentAlignment.TopLeft,
        };
        if (label.TextAlign != align) label.TextAlign = align;
    }

    static void MapLines(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler?.PlatformView?.View is not TextLabel label) return;
        label.Wrapping = virtualView.Wrapping;
        label.Trimming = virtualView.Trimming;
        label.MaxLines = virtualView.MaxLines;
    }

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView?.View;
        if (label is null) return;
        int w = Dpi.ToDevice(label, virtualView.Width);
        if (label.Width != w) label.Width = w;
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView?.View;
        if (label is null) return;
        int h = Dpi.ToDevice(label, virtualView.Height);
        if (label.Height != h) label.Height = h;
    }

    static void MapSetFrame(ITextBlockHander viewHandler, ITextBlock virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView?.View;
        if (label is null) return;

        int x = Dpi.ToDevice(label, rect.X);
        int y = Dpi.ToDevice(label, rect.Y);
        int w = Dpi.ToDevice(label, rect.Width);
        int h = Dpi.ToDevice(label, rect.Height);
        if (label.Location != new WinFormsPoint(x, y)) label.Location = new WinFormsPoint(x, y);
        if (label.Size != new WinFormsSize(w, h)) label.Size = new WinFormsSize(w, h);
    }
}
