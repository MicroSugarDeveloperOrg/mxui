using Android.Text;
using Android.Views;
using Android.Widget;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using AView = global::Android.Views.View;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<Android.Widget.TextView>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="ITextBlock"/> 的 Android 落地：宿主 <c>TextView</c>。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// 文本/字体/颜色/对齐/换行/省略/行数/方向/行高（经 SetLineSpacing 精确行高）都有原生表达。
/// </para>
///
/// <para>
/// <b>单行/省略的联动</b>：Android 的 <c>Ellipsize</c> 只在单行（<c>SetSingleLine(true)</c>）
/// 或固定行数下生效 —— 开省略时强制单行（浏览器/GTK 同一语义），撤下时按 Wrapping 恢复多行。
/// Wrapping=NoWrap 本身也走 <c>SetSingleLine(true)</c> 表达。
/// </para>
///
/// <para>
/// <b>字体/字号都要留底</b>：与前景的 <c>ColorStateList</c> 同一道理 ——
/// 主题给的 Typeface/字号是主题的一部分，"不干预"必须原样还回去。
/// </para>
///
/// <para>
/// <b>测量同源</b>：<see cref="TextMeasurer"/> 用 <c>TextPaint</c> +
/// <c>StaticLayout</c>（与 TextView 同一套排版引擎）测量。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<TextView>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter, INativeThemeScope
{
    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }
    IDisposable? _nativeTheme;
    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
        => (_nativeTheme as INativeThemeScope)?.SetThemeScope(variant);

    global::Android.Content.Res.ColorStateList? _originalBackgroundTint;

    // 字体/字号留底（与 ButtonHandler 的背景/前景留底同一模式）。
    global::Android.Graphics.Typeface? _originalTypeface;
    float _originalTextSize;
    bool _capturedFont;
    bool _hasFont;

    // 前景留底（照抄 ButtonHandler：主题给的是带多状态的 ColorStateList）。
    global::Android.Content.Res.ColorStateList? _originalTextColors;
    int _originalTextColor;
    bool _capturedTextColors;
    bool _hasForeground;
    Color _appliedForegroundColor;

    public static IPropertyMapper<ITextBlock, ITextBlockHander> TextBlockMapper = new PropertyMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBlock.Text)] = MapText,
        [nameof(ITextBlock.TextStyle)] = MapTextStyle,
        [nameof(ITextBlock.Wrapping)] = MapWrapping,
        [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBlock.Trimming)] = MapTrimming,
        [nameof(ITextBlock.Direction)] = MapDirection,
        [nameof(ITextBlock.MaxLines)] = MapMaxLines,
        [nameof(ITextBlock.LineHeight)] = MapLineHeight,

        // 前景键在本桥自己的 TextBlockMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(ITextBlock.Foreground)] = ForegroundMapping.Map,
    };

    // 上游是平台级 mapper（SetFrame 在里面，含安全区换算）—— ButtonHandler 同款。
    public static ICommandMapper<ITextBlock, ITextBlockHander> TextBlockCommandMapper = new CommandMapper<ITextBlock, ITextBlockHander>(MxuiPlatformCommands.Default)
    {
    };

    protected override PlatformView<TextView> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var textView = new TextView(context);
        return new PlatformView<TextView>(textView, nint.Zero, textView.Dispose);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<TextView> platformView)
    {
        if (platformView.View is { } text) _nativeTheme = AndroidNativeAppearance.BindText(text, defaults => {
            _originalBackground = defaults.Background; _originalBackgroundTint = defaults.BackgroundTint; _capturedOriginalBackground = true;
            _originalTextColors = defaults.Text; _originalTextColor = defaults.TextColor; _capturedTextColors = true;
            if (!_hasBackground) AndroidNativeAppearance.ApplyBackground(text, defaults.Background, defaults.BackgroundTint);
            if (!_hasForeground) text.SetTextColor(defaults.Text);
        });
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<TextView> platformView)
    {
        _nativeTheme?.Dispose(); _nativeTheme = null; _originalBackgroundTint = null;
        // handler 会被复用而平台视图会被 Dispose 重建，记账全部归零（ButtonHandler 同一条注释）。
        _singleLine = false;
        _originalTypeface = null;
        _originalTextSize = default;
        _capturedFont = false;
        _hasFont = false;

        _originalBackground = null;
        _capturedOriginalBackground = false;
        _hasBackground = false;
        _appliedBackgroundColor = default;

        _originalTextColors = null;
        _originalTextColor = default;
        _capturedTextColors = false;
        _hasForeground = false;
        _appliedForegroundColor = default;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 Android 落地 —— 与 ButtonHandler 逐行同构
    ///（留底原 Drawable、纯色换 ColorDrawable、其余形态还回原生背景；代价是静态文本无涟漪概念）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } textView) return;

        // 第一次进来先留底：此刻的 Background 还是主题给的那一份。
        if (!_capturedOriginalBackground)
        {
            _originalBackground = textView.Background;
            _originalBackgroundTint = textView.BackgroundTintList;
            _capturedOriginalBackground = true;
        }

        if (!brush.TryGetSolid(out var c))
        {
            // null（不干预）/ 渐变 / 贴图 / 认不出的形态：还回覆盖前的原生背景。
            if (!_hasBackground) return;
            _hasBackground = false;
            AndroidNativeAppearance.ApplyBackground(textView, _originalBackground, _originalBackgroundTint);
            return;
        }

        var color = new global::Android.Graphics.Color(c.R, c.G, c.B, c.A);
        if (_hasBackground && _appliedBackgroundColor == color) return;

        _hasBackground = true;
        if (textView.BackgroundTintList is not null) textView.BackgroundTintList = null;
        _appliedBackgroundColor = color;
        textView.Background = new global::Android.Graphics.Drawables.ColorDrawable(color);
    }

    global::Android.Graphics.Drawables.Drawable? _originalBackground;
    bool _capturedOriginalBackground;
    bool _hasBackground;
    global::Android.Graphics.Color _appliedBackgroundColor;

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 Android 落地 —— 与 ButtonHandler 逐行同构
    ///（捕获主题的 <c>ColorStateList</c> 留底；⚠️ <c>SetTextColor</c> 会吃掉状态列表，
    /// 禁用态不再变灰，与按钮侧同一条已知代价）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } textView) return;

        if (!_capturedTextColors)
        {
            _originalTextColors = textView.TextColors;
            _originalTextColor = textView.CurrentTextColor;
            _capturedTextColors = true;
        }

        if (color is not { } c)
        {
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;

            if (_originalTextColors is not null) textView.SetTextColor(_originalTextColors);
            else textView.SetTextColor(new global::Android.Graphics.Color(_originalTextColor));
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        textView.SetTextColor(new global::Android.Graphics.Color(c.R, c.G, c.B, c.A));
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (textView.Text != text) textView.Text = text;
    }

    /// <summary>
    /// 字体落地：族名 → <c>Typeface.Create</c>（null 保留主题族 = 不干预那一项）、
    /// 字号 → <c>ComplexUnitType.Px</c>（逻辑像素经 Dpi 换算）、粗斜 → <c>TypefaceStyle</c>。
    /// 默认实例 → 整体还回捕获的主题字体/字号。
    /// </summary>
    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        var handler = (TextBlockHandler)viewHandler;
        if (!handler._capturedFont)
        {
            handler._originalTypeface = textView.Typeface;
            handler._originalTextSize = textView.TextSize;
            handler._capturedFont = true;
        }

        var style = virtualView.TextStyle;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            if (!handler._hasFont) return;
            handler._hasFont = false;
            if (handler._originalTypeface is not null) textView.Typeface = handler._originalTypeface;
            textView.SetTextSize(global::Android.Util.ComplexUnitType.Px, handler._originalTextSize);
            return;
        }

        var typefaceStyle = (style.Weight == FontWeight.Bold, style.Style == FontStyle.Italic) switch
        {
            (true, true) => global::Android.Graphics.TypefaceStyle.BoldItalic,
            (true, false) => global::Android.Graphics.TypefaceStyle.Bold,
            (false, true) => global::Android.Graphics.TypefaceStyle.Italic,
            _ => global::Android.Graphics.TypefaceStyle.Normal,
        };
        textView.Typeface = AndroidFonts.Create(style);
        textView.SetTextSize(global::Android.Util.ComplexUnitType.Px, Dpi.ToPx(style.FontSize, textView));
        handler._hasFont = true;
    }

    static void MapWrapping(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        // 省略开启时 MapTrimming 已钉成单行（Ellipsize 只在单行下生效），这里让位。
        if (virtualView.Trimming != TextLayoutTrimming.None) return;

        SetSingleLine((TextBlockHandler)viewHandler, textView,
            virtualView.Wrapping == TextLayoutWrapping.NoWrap);
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        // Gravity 的 Start/End 是逻辑口径（RTL 下 Start = 右），与 TextLayoutAlignment 同义。
        var gravity = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => GravityFlags.CenterHorizontal,
            TextLayoutAlignment.End => GravityFlags.End,
            _ => GravityFlags.Start,
        };
        if (textView.Gravity != gravity) textView.Gravity = gravity;
    }

    static void MapTrimming(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        // Android 的省略只有"末尾"一档：两种 Ellipsis 收敛到 End。
        // Ellipsize 必须配单行 —— 开省略强制单行。
        if (virtualView.Trimming != TextLayoutTrimming.None)
        {
            textView.Ellipsize = TextUtils.TruncateAt.End;
            SetSingleLine((TextBlockHandler)viewHandler, textView, singleLine: true);
            return;
        }

        textView.Ellipsize = null;
        // 撤下省略：按当前 Wrapping 恢复单行/多行。
        SetSingleLine((TextBlockHandler)viewHandler, textView,
            virtualView.Wrapping == TextLayoutWrapping.NoWrap);
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        // FirstStrong = Android 的 Auto bidi（按首个强方向字符解析），与 Auto 同义。
        // ⚠️ 全限定：本命名空间与 Android.Text 里各有一个 TextLayoutDirection，
        // 裸名撞车；Android.Views.TextDirection 是常量类。
        var direction = virtualView.Direction switch
        {
            MicroSugar.Mxui.Rendering.TextLayoutDirection.LeftToRight => global::Android.Views.TextDirection.Ltr,
            MicroSugar.Mxui.Rendering.TextLayoutDirection.RightToLeft => global::Android.Views.TextDirection.Rtl,
            _ => global::Android.Views.TextDirection.FirstStrong,
        };
        if (textView.TextDirection != direction) textView.TextDirection = direction;
    }

    static void MapMaxLines(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        // 不限行数用 int.MaxValue（Android 的 setMaxLines 没有 -1 语义）。
        var maxLines = virtualView.MaxLines ?? int.MaxValue;
        textView.SetMaxLines(maxLines);
    }

    static void MapLineHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;

        // SetLineSpacing(add, mult) 全 API 级可用：行高 = 字体自然行高 × mult + add，
        // mult=1、add = 目标行高 - 自然行高，即得到精确的目标行高；重置 add=0。
        // （API 34 才有 setLineHeight(int)，绑定签名还不齐 —— 不依赖它。）
        if (virtualView.LineHeight is { } lineHeight)
        {
            if (textView.Paint is not { } paint) return;
            var metrics = new global::Android.Graphics.Paint.FontMetrics();
            paint.GetFontMetrics(metrics);
            var natural = metrics.Descent - metrics.Ascent;
            textView.SetLineSpacing((float)(Dpi.ToPx(lineHeight, textView) - natural), 1f);
        }
        else
        {
            textView.SetLineSpacing(0f, 1f);
        }
    }

    /// <summary>单行/多行切换（TextView 绑定没有 isSingleLine getter，状态记在 handler 上）。</summary>
    static void SetSingleLine(TextBlockHandler handler, TextView textView, bool singleLine)
    {
        if (handler._singleLine == singleLine) return;
        textView.SetSingleLine(singleLine);
        handler._singleLine = singleLine;
    }

    bool _singleLine;

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;
        ApplyWidth(textView, virtualView.Width);
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textView = GetTextView(viewHandler);
        if (textView is null) return;
        ApplyHeight(textView, virtualView.Height);
    }

    // 与 ButtonHandler.MapWidth/Height 同一套 LayoutParameters 克隆逻辑
    //（单位一致性的注释、克隆保留 margin 的坑，逐条见那边的说明）。
    static void ApplyWidth(AView view, double logicalWidth)
    {
        int w = Dpi.ToPx(logicalWidth, view);
        var lp = view.LayoutParameters;
        if (lp is null)
        {
            view.SetMinimumWidth(w);
            return;
        }
        if (lp.Width == w) return;

        view.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Width = w },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Width = w },
            _ => new ViewGroup.LayoutParams(w, lp.Height),
        };
    }

    static void ApplyHeight(AView view, double logicalHeight)
    {
        int h = Dpi.ToPx(logicalHeight, view);
        var lp = view.LayoutParameters;
        if (lp is null)
        {
            view.SetMinimumHeight(h);
            return;
        }
        if (lp.Height == h) return;

        view.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Height = h },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Height = h },
            _ => new ViewGroup.LayoutParams(lp.Width, h),
        };
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static TextView? GetTextView(ITextBlockHander? handler)
        => handler?.PlatformView?.View as TextView;
}
