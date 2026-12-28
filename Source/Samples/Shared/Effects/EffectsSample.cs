using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.SampleEffects;

// Shared sample source, compiled into each sample application without a framework dependency on samples.
internal sealed class EffectsSample : DrawingStack
{
    private readonly EffectsModel _model = new();
    internal EffectsSample()
    {
        Spacing = 16; DataContext = _model;
        Styles.Add(EffectsMotion.Create());
        Children.Add(Text("Effect 效果：阴影、模糊与组合", 24));
        Children.Add(Text("对照圆角边框与不同阴影；调整参数、数量或更新内容，观察首次呈现、滚动和交互。", 14));
        var applicationPolicy = new DrawingWrapPanel();
        var globalCorners = new DrawingSwitch { AutomationName = "应用圆角", IsEnabled = _model.CanConfigureApplication, Margin = new Thickness(8) };
        globalCorners.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<EffectsModel, bool?>(_model,
            m => m.ApplicationRoundedCornersEnabled, nameof(EffectsModel.ApplicationRoundedCornersEnabled), BindingMode.TwoWay,
            (m, value) => m.ApplicationRoundedCornersEnabled = value == true));
        var globalEffects = new DrawingSwitch { AutomationName = "应用 Effect", IsEnabled = _model.CanConfigureApplication, Margin = new Thickness(8) };
        globalEffects.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<EffectsModel, bool?>(_model,
            m => m.ApplicationEffectsEnabled, nameof(EffectsModel.ApplicationEffectsEnabled), BindingMode.TwoWay,
            (m, value) => m.ApplicationEffectsEnabled = value == true));
        applicationPolicy.Children.Add(Text("应用圆角", 14)); applicationPolicy.Children.Add(globalCorners);
        applicationPolicy.Children.Add(Text("应用 Effect（含盒阴影）", 14)); applicationPolicy.Children.Add(globalEffects);
        Children.Add(applicationPolicy);
        Children.Add(Text("默认全部启用；应用开关影响所有场景，关闭后保留原配置，重新开启恢复。下方“启用效果”只控制本页对照内容。", 14));
        AddLiquidGlassPreview();
        AddGlassPreview();
        Children.Add(Text("CSS 动效：悬停左侧观察颜色与阴影过渡；悬停右侧暂停呼吸，移出后继续。遵循全局动效开关。", 14));
        var cssMotion = new DrawingWrapPanel();
        foreach (var example in new[] { (Title: "CSS shadow transition", Class: "css-shadow-motion"), (Title: "CSS pulse · hover pause", Class: "css-pulse-motion") })
        {
            var tile = new DrawingBorder { Width = 184, Height = 104, Margin = new Thickness(24),
                Padding = new Thickness(12), CornerRadius = new CornerRadius(10), ClipToBounds = false,
                Child = Text(example.Title, 14) };
            tile.StyleClasses.Add(example.Class);
            cssMotion.Children.Add(tile);
        }
        Children.Add(cssMotion);
        var controls = new DrawingWrapPanel();
        var enabled = new DrawingSwitch { AutomationName = "启用效果", Margin = new Thickness(8) };
        enabled.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<EffectsModel, bool?>(_model, m => m.Enabled,
            nameof(EffectsModel.Enabled), BindingMode.TwoWay, (m, value) => m.Enabled = value == true));
        controls.Children.Add(Text("启用效果", 14)); controls.Children.Add(enabled);
        controls.Children.Add(Number("模糊 σ", m => m.Sigma, (m, v) => m.Sigma = v, nameof(EffectsModel.Sigma), 0, 24));
        controls.Children.Add(Number("横向偏移", m => m.OffsetX, (m, v) => m.OffsetX = v, nameof(EffectsModel.OffsetX), -24, 24));
        controls.Children.Add(Number("纵向偏移", m => m.OffsetY, (m, v) => m.OffsetY = v, nameof(EffectsModel.OffsetY), -24, 24));
        controls.Children.Add(Number("不透明度 %", m => m.Alpha, (m, v) => m.Alpha = v, nameof(EffectsModel.Alpha), 0, 100));
        controls.Children.Add(Number("卡片数量", m => m.Count, (m, v) => m.Count = v, nameof(EffectsModel.Count), 1, 96));
        Children.Add(controls);
        var actions = new DrawingWrapPanel();
        foreach (var count in new[] { 12, 48, 96 })
            actions.Children.Add(new DrawingButton { Content = $"{count} 张卡片", Width = 120, Command = new Command(() => _model.Count = count), Margin = new Thickness(4) });
        actions.Children.Add(new DrawingButton { Content = "更新全部卡片内容", Width = 200, Command = new Command(() => _model.Revision++), Margin = new Thickness(4) });
        Children.Add(actions);

        Children.Add(Text("外观对照（开关统一控制；参数只调整下方卡片墙）", 18));
        var comparisons = new DrawingWrapPanel();
        foreach (var example in new (string Title, DrawingEffectChain Effects)[]
        {
            ("仅圆角边框", DrawingEffectChain.Empty),
            ("轻阴影 · σ2", new(new DrawingDropShadowEffect(2, 0, 2, Color.FromArgb(64, 0, 0, 0)))),
            ("浮起 · σ6", new(new DrawingDropShadowEffect(6, 0, 6, Color.FromArgb(85, 0, 0, 0)))),
            ("大阴影 · σ12", new(new DrawingDropShadowEffect(12, 0, 10, Color.FromArgb(100, 0, 0, 0)))),
            ("主题色光晕", new(new DrawingDropShadowEffect(6, 0, 0, Color.FromArgb(150, 22, 119, 255)))),
            ("内容模糊 · σ2", new(new DrawingBlurEffect(2))),
            ("透明度 + 阴影", new(new DrawingOpacityEffect(.6), new DrawingDropShadowEffect(4, 0, 4, Color.FromArgb(100, 0, 0, 0))))
        })
        {
            var tile = Tile(example.Title);
            tile.SetBinding(EffectsProperty, new TypedBinding<EffectsModel, IDrawingEffectChain>(_model,
                m => m.Enabled ? example.Effects : DrawingEffectChain.Empty, nameof(EffectsModel.Enabled)));
            comparisons.Children.Add(tile);
        }
        Children.Add(comparisons);

        Children.Add(Text("CSS BoxShadow 盒阴影 · 背景与内容分层", 18));
        Children.Add(Text("支持 inset、多层和正负 spread；外阴影需允许绘制到边框之外。现有 Effect 滤镜阴影保持独立。", 14));
        var boxExamples = new DrawingWrapPanel();
        foreach (var example in new (string Title, DrawingBoxShadowCollection Shadows)[]
        {
            ("内阴影 · inset", new(new DrawingBoxShadow(3, 4, 12, 0, Color.FromArgb(130, 0, 0, 0), true))),
            ("内阴影 + 扩散", new(new DrawingBoxShadow(0, 0, 8, 5, Color.FromArgb(150, 22, 119, 255), true))),
            ("内外多层", new(new DrawingBoxShadow(0, 0, 2, 1, Color.FromArgb(160, 22, 119, 255), true), new DrawingBoxShadow(0, 6, 16, 2, Color.FromArgb(80, 0, 0, 0)))),
            ("负扩散外阴影", new(new DrawingBoxShadow(0, 10, 12, -6, Color.FromArgb(160, 0, 0, 0))))
        })
        {
            var tile = Tile(example.Title);
            tile.SetBinding(DrawingBorder.BoxShadowProperty, new TypedBinding<EffectsModel, DrawingBoxShadowCollection>(_model,
                m => m.Enabled ? example.Shadows : DrawingBoxShadowCollection.Empty, nameof(EffectsModel.Enabled)));
            boxExamples.Children.Add(tile);
        }
        Children.Add(boxExamples);
        var boxControls = new DrawingWrapPanel();
        var inset = new DrawingSwitch { AutomationName = "内阴影", Margin = new Thickness(8) };
        inset.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<EffectsModel, bool?>(_model, m => m.Inset,
            nameof(EffectsModel.Inset), BindingMode.TwoWay, (m, value) => m.Inset = value == true));
        boxControls.Children.Add(Text("内阴影", 14)); boxControls.Children.Add(inset);
        boxControls.Children.Add(Number("扩散 spread", m => m.Spread, (m, v) => m.Spread = v, nameof(EffectsModel.Spread), -16, 16));
        var preview = Tile("参数预览 · blur = 2σ");
        preview.SetBinding(DrawingBorder.BoxShadowProperty, new TypedBinding<EffectsModel, DrawingBoxShadowCollection>(_model, m => m.BoxShadow, nameof(EffectsModel.BoxShadow)));
        boxControls.Children.Add(preview); Children.Add(boxControls);

        Children.Add(Text("裁剪边界：左侧保留外扩阴影，右侧由父容器裁剪", 18));
        var clipping = new DrawingWrapPanel();
        foreach (var clip in new[] { false, true })
        {
            var tile = Tile(clip ? "父级裁剪" : "外扩阴影"); tile.Margin = new Thickness(4);
            tile.SetBinding(EffectsProperty, new TypedBinding<EffectsModel, IDrawingEffectChain>(_model, m => m.Shadow, nameof(EffectsModel.Shadow)));
            var host = new DrawingBorder { Child = tile, ClipToBounds = clip, Width = 192, Height = 108,
                BorderThickness = 1, CornerRadius = new CornerRadius(8), Margin = new Thickness(24), Background = Brushes.Transparent };
            host.SetDynamicResource(BorderBrushProperty, "antd.border"); clipping.Children.Add(host);
        }
        Children.Add(clipping);
        Children.Add(Text("交互卡片墙 · 悬停按钮、修改输入和更新文本都会产生真实重绘", 18));
        var wall = new DrawingItemsControl { ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingWrapPanel()),
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                var index = (int)item!;
                var tile = Tile($"Card {index + 1}");
                var label = (DrawingTextBlock)((DrawingStack)tile.Child!).Children[0];
                label.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<EffectsModel, string>(_model,
                    m => $"Card {index + 1} · 更新 {m.Revision}", nameof(EffectsModel.Revision)));
                tile.SetBinding(EffectsProperty, new TypedBinding<EffectsModel, IDrawingEffectChain>(_model, m => m.Shadow, nameof(EffectsModel.Shadow)));
                return tile;
            }) };
        wall.SetBinding(DrawingItemsControl.ItemsSourceProperty, new TypedBinding<EffectsModel, System.Collections.IEnumerable?>(_model, m => m.Items, nameof(EffectsModel.Items)));
        Children.Add(new DrawingScrollViewer { Height = 520, Content = wall, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
    }
    private DrawingElement Number(string caption, Func<EffectsModel, decimal> get, Action<EffectsModel, decimal> set, string property, decimal min, decimal max)
    {
        var panel = new DrawingStack { Spacing = 4, Margin = new Thickness(8) }; panel.Children.Add(Text(caption, 12));
        var input = new DrawingNumericUpDown { AutomationName = caption, Width = 112, Minimum = min, Maximum = max, Precision = 0 };
        input.SetBinding(DrawingNumericUpDown.ValueProperty, new TypedBinding<EffectsModel, decimal?>(_model, m => get(m), property,
            BindingMode.TwoWay, (m, value) => { if (value is decimal number) set(m, number); }));
        panel.Children.Add(input); return panel;
    }
    private void AddGlassPreview()
    {
        var toggle = new DrawingSwitch { AutomationName = "实时玻璃" };
        toggle.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<EffectsModel, bool?>(_model,
            m => m.GlassEnabled, nameof(EffectsModel.GlassEnabled), BindingMode.TwoWay,
            (m, value) => m.GlassEnabled = value == true));
        var row = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 8 };
        row.Children.Add(Text("实时玻璃", 16));
        row.Children.Add(toggle);
        var drawer = new DrawingDrawer { Title = "玻璃工具栏", Edge = DrawerEdge.Right, Extent = 260,
            Content = new DrawingTextBox { AutomationName = "抽屉输入", Width = 160 } };
        var open = new DrawingButton { Content = "打开抽屉" };
        open.Command = new Command(() => drawer.Show(open));
        row.Children.Add(open);
        Children.Add(row);
        var layers = new DrawingGrid { Height = 180, ClipToBounds = true };
        layers.Children.Add(CreateGlassBackdrop(180));
        var toolbar = new GlassSurface
        {
            CornerRadius = new CornerRadius(14), BorderThickness = 1, BorderBrush = Brushes.White,
            Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new DrawingComboBox { Width = 148, ItemsSource = new[] { "标准", "紧凑", "宽松" }, SelectedIndex = 0 }
        };
        toolbar.SetBinding(GlassSurface.IsGlassEnabledProperty,
            new TypedBinding<EffectsModel, bool>(_model, m => m.GlassEnabled, nameof(EffectsModel.GlassEnabled)));
        layers.Children.Add(toolbar);
        Children.Add(layers);
    }

    private static DrawingTextBlock Text(string text, double size) => new() { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap };

    private void AddLiquidGlassPreview()
    {
        var switches = new DrawingWrapPanel();
        switches.Children.Add(Text("液态玻璃", 16));
        switches.Children.Add(MaterialSwitch("液态玻璃", nameof(EffectsModel.LiquidGlassEnabled),
            m => m.LiquidGlassEnabled, (m, value) => m.LiquidGlassEnabled = value));
        switches.Children.Add(Text("边框流光", 16));
        switches.Children.Add(MaterialSwitch("边框流光", nameof(EffectsModel.BeamEnabled),
            m => m.BeamEnabled, (m, value) => m.BeamEnabled = value));
        Children.Add(switches);

        var layers = new DrawingGrid { Height = 172, ClipToBounds = true };
        layers.Children.Add(CreateGlassBackdrop(172));

        var radius = new CornerRadius(22);
        var form = new DrawingStack { Spacing = 7 };
        form.Children.Add(Text("快速搜索", 16));
        form.Children.Add(new DrawingTextBox { Placeholder = "输入关键词", AutomationName = "快速搜索" });
        var glass = new GlassSurface
        {
            CornerRadius = radius, Padding = new Thickness(13), RefractionStrength = 1,
            BlurSigma = 3, Child = form
        };
        glass.SetBinding(GlassSurface.IsGlassEnabledProperty, new TypedBinding<EffectsModel, bool>(_model,
            m => m.LiquidGlassEnabled, nameof(EffectsModel.LiquidGlassEnabled)));

        var beam = new DrawingBorderBeam
        {
            Content = glass, CornerRadius = radius, Width = 262, Height = 102,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Outset = 0, GlowRadius = 16, LineWidth = 2, BeamSize = 136,
            Duration = TimeSpan.FromSeconds(3.6), IsReversed = true,
            BeamBrush = new LinearGradientBrush(
                new GradientStop(0, Color.FromRgb(108, 235, 250)),
                new GradientStop(.43, Color.FromRgb(112, 114, 255)),
                new GradientStop(.78, Color.FromRgb(230, 104, 223)),
                new GradientStop(1, Color.FromRgb(255, 154, 114)))
        };
        beam.SetBinding(DrawingBorderBeam.IsBeamVisibleProperty, new TypedBinding<EffectsModel, bool>(_model,
            m => m.BeamEnabled, nameof(EffectsModel.BeamEnabled)));
        layers.Children.Add(beam);
        Children.Add(layers);
    }

    private static DrawingScrollViewer CreateGlassBackdrop(double height)
    {
        var bands = new DrawingStack();
        bands.Children.Add(new DrawingBorder
        {
            Height = height,
            Background = new LinearGradientBrush(new Point(0, .15), new Point(1, .9),
                new GradientStop(0, Color.FromRgb(26, 41, 99)),
                new GradientStop(.35, Color.FromRgb(69, 83, 185)),
                new GradientStop(.35, Color.FromRgb(238, 188, 128)),
                new GradientStop(.40, Color.FromRgb(238, 188, 128)),
                new GradientStop(.40, Color.FromRgb(86, 139, 214)),
                new GradientStop(.57, Color.FromRgb(86, 139, 214)),
                new GradientStop(.57, Color.FromRgb(170, 242, 223)),
                new GradientStop(.61, Color.FromRgb(170, 242, 223)),
                new GradientStop(.61, Color.FromRgb(34, 130, 135)),
                new GradientStop(1, Color.FromRgb(22, 53, 82)))
        });
        bands.Children.Add(new DrawingBorder
        {
            Height = height,
            Background = new LinearGradientBrush(Color.FromRgb(52, 45, 104), Color.FromRgb(197, 114, 144))
        });
        return new DrawingScrollViewer { Content = bands };

    }

    private DrawingSwitch MaterialSwitch(string name, string property, Func<EffectsModel, bool> get, Action<EffectsModel, bool> set)
    {
        var toggle = new DrawingSwitch { AutomationName = name, Margin = new Thickness(8, 0, 16, 0) };
        toggle.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<EffectsModel, bool?>(_model,
            model => get(model), property, BindingMode.TwoWay, (model, value) => set(model, value == true)));
        return toggle;
    }
    private DrawingBorder Tile(string title)
    {
        var content = new DrawingStack { Spacing = 8 }; content.Children.Add(Text(title, 14));
        content.Children.Add(new DrawingButton { Content = "更新内容", Height = 28, Command = new Command(() => _model.Revision++) });
        var tile = new DrawingBorder { Width = 184, Height = 104, Margin = new Thickness(24), Padding = new Thickness(12),
            BorderThickness = 1, CornerRadius = new CornerRadius(10), ClipToBounds = false, Child = content };
        tile.SetDynamicResource(BackgroundProperty, "antd.surface-elevated"); tile.SetDynamicResource(BorderBrushProperty, "antd.border");
        return tile;
    }
}

internal sealed class EffectsModel : INotifyPropertyChanged
{
    private readonly IDrawingVisualPolicyHost? _application = MxuiApplication.SharedApplication as IDrawingVisualPolicyHost;
    public EffectsModel()
    {
        if (_application is not { } application) return;
        var weak = new WeakReference<EffectsModel>(this);
        EventHandler? changed = null;
        changed = (_, _) =>
        {
            if (!weak.TryGetTarget(out var model)) { application.DrawingVisualPolicyChanged -= changed; return; }
            model.Changed(nameof(ApplicationRoundedCornersEnabled)); model.Changed(nameof(ApplicationEffectsEnabled));
        };
        application.DrawingVisualPolicyChanged += changed;
    }
    public bool CanConfigureApplication => _application is not null;
    public bool ApplicationRoundedCornersEnabled
    {
        get => _application?.DrawingRoundedCornersEnabled ?? true;
        set { if (_application is not null) _application.DrawingRoundedCornersEnabled = value; }
    }
    public bool ApplicationEffectsEnabled
    {
        get => _application?.DrawingEffectsEnabled ?? true;
        set { if (_application is not null) _application.DrawingEffectsEnabled = value; }
    }
    private bool _glassEnabled, _liquidGlassEnabled, _beamEnabled;
    public bool GlassEnabled
    {
        get => _glassEnabled;
        set { if (_glassEnabled != value) { _glassEnabled = value; Changed(nameof(GlassEnabled)); } }
    }
    public bool LiquidGlassEnabled
    {
        get => _liquidGlassEnabled;
        set { if (_liquidGlassEnabled != value) { _liquidGlassEnabled = value; Changed(nameof(LiquidGlassEnabled)); } }
    }
    public bool BeamEnabled
    {
        get => _beamEnabled;
        set { if (_beamEnabled != value) { _beamEnabled = value; Changed(nameof(BeamEnabled)); } }
    }
    private bool _enabled = true;
    private decimal _sigma = 4, _offsetX, _offsetY = 6, _alpha = 30, _count = 12, _spread;
    private bool _inset = true;
    private int _revision;
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Enabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; Changed(nameof(Enabled)); RefreshShadow(); } }
    public decimal Sigma { get => _sigma; set { if (Set(ref _sigma, value, 0, 24, nameof(Sigma))) RefreshShadow(); } }
    public decimal OffsetX { get => _offsetX; set { if (Set(ref _offsetX, value, -24, 24, nameof(OffsetX))) RefreshShadow(); } }
    public decimal OffsetY { get => _offsetY; set { if (Set(ref _offsetY, value, -24, 24, nameof(OffsetY))) RefreshShadow(); } }
    public decimal Alpha { get => _alpha; set { if (Set(ref _alpha, value, 0, 100, nameof(Alpha))) RefreshShadow(); } }
    public decimal Spread { get => _spread; set { if (Set(ref _spread, value, -16, 16, nameof(Spread))) RefreshShadow(); } }
    public bool Inset { get => _inset; set { if (_inset == value) return; _inset = value; Changed(nameof(Inset)); RefreshShadow(); } }
    public DrawingBoxShadowCollection BoxShadow => Enabled ? new(new DrawingBoxShadow((double)OffsetX, (double)OffsetY, (double)Sigma * 2, (double)Spread,
        Color.FromArgb((byte)Math.Round(Alpha * 255 / 100, MidpointRounding.AwayFromZero), 0, 0, 0), Inset)) : DrawingBoxShadowCollection.Empty;
    public decimal Count
    {
        get => _count;
        set { if (Set(ref _count, decimal.Truncate(value), 1, 96, nameof(Count))) { Items = Enumerable.Range(0, (int)_count).ToArray(); Changed(nameof(Items)); } }
    }
    public int Revision { get => _revision; set { if (_revision == value) return; _revision = value; Changed(nameof(Revision)); } }
    public int[] Items { get; private set; } = Enumerable.Range(0, 12).ToArray();
    public IDrawingEffectChain Shadow { get; private set; } = new DrawingEffectChain(new DrawingDropShadowEffect(4, 0, 6, Color.FromArgb(77, 0, 0, 0)));
    private void RefreshShadow()
    {
        Shadow = Enabled ? new DrawingEffectChain(new DrawingDropShadowEffect((double)Sigma, (double)OffsetX, (double)OffsetY,
            Color.FromArgb((byte)Math.Round(Alpha * 255 / 100, MidpointRounding.AwayFromZero), 0, 0, 0))) : DrawingEffectChain.Empty;
        Changed(nameof(Shadow));
        Changed(nameof(BoxShadow));
    }
    private bool Set(ref decimal field, decimal value, decimal min, decimal max, string name)
    { value = Math.Max(min, Math.Min(max, value)); if (field == value) return false; field = value; Changed(name); return true; }
    private void Changed(string property) => PropertyChanged?.Invoke(this, new(property));
}
