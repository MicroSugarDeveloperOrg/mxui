using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleAvatars : DrawingStack
{
    protected override Type? LayoutInkBoundsOwner => typeof(RenderSampleAvatars);
    public AvatarExampleModel Model { get; } = new();
    public DrawingAvatar Main { get; }
    public RenderSampleAvatars()
    {
        Spacing = 24; Label("Avatar 头像框", 24); Label("图片、图标与文字；图片失败时优先回退图标，再回退文字。尺寸、形状和文字适配属于模板。");
        foreach (var shape in new[] { AvatarShape.Circle, AvatarShape.Square })
        {
            var row = new DrawingSpace { Spacing = 16, Wrap = true, Alignment = SpaceAlignment.Center };
            foreach (var size in new[] { AvatarSize.Small, AvatarSize.Medium, AvatarSize.Large })
            {
                var avatar = new DrawingAvatar(); AvatarAssist.SetSize(avatar, size); AvatarAssist.SetShape(avatar, shape); row.Children.Add(avatar);
                var text = new DrawingAvatar { Content = "U", Background = new SolidColorBrush(Color.FromHtml("#1677ff")) }; AvatarAssist.SetSize(text, size); AvatarAssist.SetShape(text, shape); row.Children.Add(text);
                var image = new DrawingAvatar { Source = AvatarImageExampleData.Portrait, SourceLoader = AvatarImageExampleData.Loader, AlternativeText = "示例头像" }; AvatarAssist.SetSize(image, size); AvatarAssist.SetShape(image, shape); row.Children.Add(image);
            }
            Children.Add(row);
        }
        Label("自动适配长文字 / 自定义尺寸 / 自定义图标");
        var letters = new DrawingSpace { Spacing = 16, Wrap = true, Alignment = SpaceAlignment.Center };
        foreach (var label in new[] { "U", "USER", "Mxui 用户", "VeryLongName" }) letters.Children.Add(new DrawingAvatar { Content = label, Background = new SolidColorBrush(Color.FromHtml("#f56a00")) });
        var custom = new DrawingAvatar { Icon = "★", Background = new SolidColorBrush(Color.FromHtml("#87d068")) }; AvatarAssist.SetDiameter(custom, 64); letters.Children.Add(custom); Children.Add(letters);
        Label("MVVM：修改图片、文字、间距；失败后保留原业务值并显示回退内容");
        Main = new DrawingAvatar { SourceLoader = AvatarImageExampleData.Loader, AlternativeText = "绑定的用户头像" }; AvatarAssist.SetDiameter(Main, 48);
        Main.SetBinding(DrawingAvatar.SourceProperty, new TypedBinding<AvatarExampleModel, ImageSource?>(Model, static m => m.Source, nameof(AvatarExampleModel.Source)));
        Main.SetBinding(DrawingContentControl.ContentProperty, new TypedBinding<AvatarExampleModel, object?>(Model, static m => m.Name, nameof(AvatarExampleModel.Name)));
        Main.SetBinding(AvatarAssist.GapProperty, new TypedBinding<AvatarExampleModel, double>(Model, static m => m.Gap, nameof(AvatarExampleModel.Gap))); Children.Add(Main);
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "图片 / 失败回退", Command = Model.ToggleSource });
        actions.Children.Add(new DrawingButton { Content = "修改用户名称", Command = Model.ChangeName });
        actions.Children.Add(new DrawingButton { Content = "修改文字间距", Command = Model.ChangeGap }); Children.Add(actions);
        Label("与 Badge、ToolTip 组合；普通 ItemsSource + ItemTemplate 展示团队成员");
        var badges = new DrawingSpace { Spacing = 28, Wrap = true, ClipToBounds = false };
        badges.Children.Add(new DrawingBadge { Count = 5, Content = new DrawingAvatar { Content = "U" } });
        badges.Children.Add(new DrawingBadge { Dot = true, Content = new DrawingAvatar { Source = AvatarImageExampleData.Portrait, SourceLoader = AvatarImageExampleData.Loader, AlternativeText = "在线成员" } }); Children.Add(badges);
        var members = new DrawingItemsControl { ItemsSource = Model.Members, ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 8 }),
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                var member = (ImageExampleItem)item!; var avatar = new DrawingAvatar { SourceLoader = AvatarImageExampleData.Loader };
                avatar.SetBinding(DrawingAvatar.SourceProperty, new TypedBinding<ImageExampleItem, ImageSource?>(member, static m => m.Source, nameof(ImageExampleItem.Source)));
                avatar.SetBinding(DrawingContentControl.ContentProperty, new TypedBinding<ImageExampleItem, object?>(member, static m => m.Name, nameof(ImageExampleItem.Name)));
                DrawingToolTip.SetTip(avatar, member.Name); return avatar;
            }) }; Children.Add(members);
    }
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
}

public sealed class RenderSampleImages : DrawingStack
{
    public ImageExampleModel Model { get; } = new();
    public DrawingImagePreview GroupPreview { get; }
    public DrawingImageView Main { get; }
    public DrawingImageView Deferred { get; }
    public RenderSampleImages()
    {
        Spacing = 24; Label("Image 图片与预览", 24); Label("已有 ImageView 继续承担解码、缓存与像素绘制；增加占位、失败回退、预览遮罩与图片组。所有示例资源离线可用。");
        Label("系统解码：不注册解码器也能显示，PNG 透明像素");
        using (var encoded = typeof(RenderSampleImages).Assembly.GetManifestResourceStream("Mxui.WidgetBubble.png"))
        {
            if (encoded is not null)
            {
                using var bytes = new MemoryStream(); encoded.CopyTo(bytes);
                Children.Add(new DrawingImageView { Source = ImageSource.FromBytes(bytes.ToArray()),
                    Width = 192, Height = 128, AlternativeText = "System PNG", IsPreviewEnabled = false });
            }
        }
        GroupPreview = new DrawingImagePreview { SourceLoader = AvatarImageExampleData.Loader, ItemsSource = Model.Items,
            SourceSelector = static item => ((ImageExampleItem)item!).Source, AlternativeTextSelector = static item => ((ImageExampleItem)item!).Name };
        GroupPreview.SetBinding(DrawingImagePreview.SelectedIndexProperty, new TypedBinding<ImageExampleModel, int>(Model, static m => m.Index, nameof(ImageExampleModel.Index), BindingMode.TwoWay, static (m, v) => m.Index = v));
        Main = Picture(AvatarImageExampleData.Landscape, "首张图片"); Main.Preview = GroupPreview;
        Main.SetBinding(DrawingImageView.IsPreviewOpenProperty, new TypedBinding<ImageExampleModel, bool>(Model, static m => m.Open, nameof(ImageExampleModel.Open), BindingMode.TwoWay, static (m, v) => m.Open = v)); Children.Add(Main);
        Children.Add(new DrawingButton { Content = "VM 打开 / 关闭预览", Command = Model.ToggleOpen });
        Label("图片组：← / → 切换、↑ / ↓ 或滚轮缩放；工具栏旋转、翻转和重置；放大后可拖动；Esc 关闭");
        var group = new DrawingItemsControl { ItemsSource = Model.Items,
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingWrapPanel { ItemSpacing = 16, LineSpacing = 16 }),
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                var model = (ImageExampleItem)item!; var image = Picture(model.Source, model.Name); image.Preview = GroupPreview;
                image.SetBinding(DrawingImageView.SourceProperty, new TypedBinding<ImageExampleItem, ImageSource?>(model, static m => m.Source, nameof(ImageExampleItem.Source)));
                image.SetBinding(DrawingImageView.AlternativeTextProperty, new TypedBinding<ImageExampleItem, string?>(model, static m => m.Name, nameof(ImageExampleItem.Name))); return image;
            }) }; Children.Add(group);
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "修改当前图片名称", Command = Model.Rename });
        actions.Children.Add(new DrawingButton { Content = "增删图片", Command = Model.ChangeItems }); Children.Add(actions);
        Label("失败回退 / 错误占位 / 禁用预览 / 图片圆角");
        var failures = new DrawingSpace { Spacing = 16, Wrap = true };
        var fallback = Picture(AvatarImageExampleData.Missing, "原图失败，显示备用图"); fallback.FallbackSource = AvatarImageExampleData.Landscape;
        var missing = Picture(AvatarImageExampleData.Missing, "无法加载图片");
        missing.IsFaultTolerant = true;
        var plain = Picture(AvatarImageExampleData.Portrait, "关闭预览"); plain.IsPreviewEnabled = false; plain.CornerRadius = new CornerRadius(16);
        failures.Children.Add(fallback); failures.Children.Add(missing); failures.Children.Add(plain); Children.Add(failures);
        Label("渐进加载：自定义 Skeleton 占位，点击后开始模拟异步请求；由框架取消离开的请求");
        var placeholder = new DrawingSkeleton(); SkeletonAssist.SetKind(placeholder, SkeletonKind.Image); SkeletonAssist.SetIsActive(placeholder, true);
        Deferred = Picture(AvatarImageExampleData.Landscape, "延迟加载图片"); Deferred.Placeholder = placeholder;
        Deferred.SetBinding(DrawingImageView.LoadAsynchronouslyProperty, new TypedBinding<ImageExampleModel, bool>(Model, static m => m.Async, nameof(ImageExampleModel.Async)));
        Deferred.SetBinding(DrawingImageView.SourceProperty, new TypedBinding<ImageExampleModel, ImageSource?>(Model, static m => m.AsyncSource, nameof(ImageExampleModel.AsyncSource))); Children.Add(Deferred);
        Children.Add(new DrawingButton { Content = "模拟加载 1s", Command = Model.Reload });
        Label("生成模式：VM 提供真实进度；未知进度显示渐变占位，动效关闭后仍保留状态");
        var progressRow = new DrawingSpace { Spacing = 16, Wrap = true };
        var waiting = Picture(null, "等待生成"); waiting.IsGenerating = true; ImageAssist.SetShowProgress(waiting, true); progressRow.Children.Add(waiting);
        var generating = Picture(null, "生成图片"); ImageAssist.SetShowProgress(generating, true);
        generating.SetBinding(DrawingImageView.SourceProperty, new TypedBinding<ImageExampleModel, ImageSource?>(Model, static m => m.GeneratedSource, nameof(ImageExampleModel.GeneratedSource)));
        generating.SetBinding(DrawingImageView.IsGeneratingProperty, new TypedBinding<ImageExampleModel, bool>(Model, static m => m.Generating, nameof(ImageExampleModel.Generating)));
        generating.SetBinding(DrawingImageView.LoadingProgressProperty, new TypedBinding<ImageExampleModel, double?>(Model, static m => m.GenerationProgress, nameof(ImageExampleModel.GenerationProgress)));
        var description = new DrawingTextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        description.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<ImageExampleModel, string>(Model, static m => m.GenerationDescription, nameof(ImageExampleModel.GenerationDescription)));
        generating.Placeholder = description; progressRow.Children.Add(generating); Children.Add(progressRow);
        Children.Add(new DrawingButton { Content = "Generate / 重新生成", Command = Model.Generate });
        Label("模糊占位与图片色调：共享原图保持不变；灰度、棕褐、亮度、对比度、饱和度、色相和反色");
        var adjusted = new DrawingSpace { Spacing = 16, Wrap = true };
        var blurred = Picture(AvatarImageExampleData.Landscape, "模糊图片"); blurred.IsPreviewEnabled = false; blurred.Effects = new DrawingEffectChain(new DrawingBlurEffect(3)); adjusted.Children.Add(blurred);
        foreach (var adjustment in new[] { new DrawingImageColorAdjustment(grayscale: 1), new DrawingImageColorAdjustment(sepia: 1), new DrawingImageColorAdjustment(brightness: 1.15, contrast: 1.3, saturation: 1.6), new DrawingImageColorAdjustment(hueRotation: 150), new DrawingImageColorAdjustment(invert: 1) })
        { var picture = Picture(AvatarImageExampleData.Landscape, "色调调整，预览保留原图"); picture.ColorAdjustment = adjustment; adjusted.Children.Add(picture); }
        Children.Add(adjusted);
        var lowResolution = Picture(AvatarImageExampleData.Landscape, "低清模糊占位"); lowResolution.Width = 240; lowResolution.Height = 160; lowResolution.IsDecorative = true; lowResolution.Effects = new DrawingEffectChain(new DrawingBlurEffect(4));
        var progressive = Picture(AvatarImageExampleData.Portrait, "渐进图片"); progressive.Placeholder = lowResolution;
        progressive.SetBinding(DrawingImageView.LoadAsynchronouslyProperty, new TypedBinding<ImageExampleModel, bool>(Model, static m => m.Async, nameof(ImageExampleModel.Async)));
        progressive.SetBinding(DrawingImageView.SourceProperty, new TypedBinding<ImageExampleModel, ImageSource?>(Model, static m => m.AsyncSource, nameof(ImageExampleModel.AsyncSource))); Children.Add(progressive);
    }
    private static DrawingImageView Picture(ImageSource? source, string alternative) => new() { Source = source, AlternativeText = alternative, SourceLoader = AvatarImageExampleData.Loader, Width = 240, Height = 160, Stretch = ImageStretch.UniformToFill };
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
}

public sealed class AvatarExampleModel : INotifyPropertyChanged
{
    private ImageSource? _source = AvatarImageExampleData.Portrait; private string _name = "用户"; private double _gap = 4;
    public ImageSource? Source { get => _source; set { _source = value; Changed(nameof(Source)); } }
    public string Name { get => _name; set { _name = value; Changed(nameof(Name)); } }
    public double Gap { get => _gap; set { _gap = value; Changed(nameof(Gap)); } }
    public ObservableCollection<ImageExampleItem> Members { get; } = [new("甲", AvatarImageExampleData.Portrait), new("乙", null), new("丙", AvatarImageExampleData.Missing)];
    public Command ToggleSource { get; }
    public Command ChangeName { get; }
    public Command ChangeGap { get; }
    public AvatarExampleModel()
    { ToggleSource = new(() => Source = Equals(Source, AvatarImageExampleData.Portrait) ? AvatarImageExampleData.Missing : AvatarImageExampleData.Portrait); ChangeName = new(() => Name = Name == "用户" ? "VeryLongName" : "用户"); ChangeGap = new(() => Gap = Gap == 4 ? 8 : 4); }
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class ImageExampleModel : INotifyPropertyChanged
{
    private bool _generating; private double? _generationProgress; private ImageSource? _generatedSource = AvatarImageExampleData.Landscape;
    public bool Generating { get => _generating; private set { _generating = value; Changed(nameof(Generating)); Generate.RaiseCanExecuteChanged(); } }
    public double? GenerationProgress { get => _generationProgress; private set { _generationProgress = value; Changed(nameof(GenerationProgress)); Changed(nameof(GenerationDescription)); } }
    public string GenerationDescription => GenerationProgress is double progress ? $"Generating {progress:0}%" : "等待生成";
    public ImageSource? GeneratedSource { get => _generatedSource; private set { _generatedSource = value; Changed(nameof(GeneratedSource)); } }
    private Command? _generate;
    public Command Generate => _generate ??= new(() => _ = GenerateAsync(), () => !Generating);
    private async Task GenerateAsync()
    {
        var dispatcher = MxuiApplication.SharedApplication.Dispatcher;
        Generating = true; GenerationProgress = 0; GeneratedSource = null;
        for (var step = 1; step <= 20; step++)
        {
            await Task.Delay(100).ConfigureAwait(false);
            var percent = step * 5;
            await dispatcher.InvokeAsync(() => GenerationProgress = percent).ConfigureAwait(false);
        }
        await dispatcher.InvokeAsync(() => { GeneratedSource = AvatarImageExampleData.Portrait; Generating = false; }).ConfigureAwait(false);
    }
    private bool _open, _async; private int _index, _request; private ImageSource? _asyncSource = AvatarImageExampleData.Landscape;
    public bool Open { get => _open; set { if (_open == value) return; _open = value; Changed(nameof(Open)); } }
    public int Index { get => _index; set { if (_index == value) return; _index = value; Changed(nameof(Index)); } }
    public bool Async { get => _async; set { if (_async == value) return; _async = value; Changed(nameof(Async)); } }
    public ImageSource? AsyncSource { get => _asyncSource; set { _asyncSource = value; Changed(nameof(AsyncSource)); } }
    public ObservableCollection<ImageExampleItem> Items { get; } = [new("山景", AvatarImageExampleData.Landscape), new("头像", AvatarImageExampleData.Portrait), new("夜景", AvatarImageExampleData.Night)];
    public Command ToggleOpen { get; }
    public Command Rename { get; }
    public Command ChangeItems { get; }
    public Command Reload { get; }
    public ImageExampleModel()
    {
        ToggleOpen = new(() => Open = !Open);
        Rename = new(() => { if (Items.Count > 0) Items[Math.Min(Index, Items.Count - 1)].Name += " · 更新"; });
        ChangeItems = new(() => { if (Items.Count > 3) Items.RemoveAt(Items.Count - 1); else Items.Add(new("新增风景", AvatarImageExampleData.Extra)); });
        Reload = new(() => { Async = true; AsyncSource = ImageSource.FromAsset("avatar-images/reload-" + ++_request); });
    }
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class ImageExampleItem(string name, ImageSource? source) : INotifyPropertyChanged
{
    private string _name = name; private ImageSource? _source = source;
    public string Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
    public ImageSource? Source { get => _source; set { _source = value; PropertyChanged?.Invoke(this, new(nameof(Source))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public static class AvatarImageExampleData
{
    public static ImageSource Portrait { get; } = ImageSource.FromAsset("avatar-images/portrait");
    public static ImageSource Landscape { get; } = ImageSource.FromAsset("avatar-images/landscape");
    public static ImageSource Night { get; } = ImageSource.FromAsset("avatar-images/night");
    public static ImageSource Extra { get; } = ImageSource.FromAsset("avatar-images/extra");
    public static ImageSource Missing { get; } = ImageSource.FromAsset("avatar-images/missing");
    public static IDrawingImageSourceLoader Loader { get; } = new Pictures();
    private sealed class Pictures : IAsyncDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source)
        {
            if (Equals(source, Missing)) throw new IOException("示例图片不存在");
            const int width = 240, height = 180; var pixels = new byte[width * height * 4];
            var portrait = Equals(source, Portrait); var night = Equals(source, Night);
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                var body = portrait && ((x - 120) * (x - 120) + (y - 62) * (y - 62) < 30 * 30 || y > 110 && Math.Abs(x - 120) < (y - 90) * 1.1);
                var mountain = !portrait && y > 100 - 65 * Math.Sin(x / 45d);
                pixels[i] = (byte)(body ? 245 : mountain ? 35 : night ? 25 : 90 + y / 3);
                pixels[i + 1] = (byte)(body ? 225 : mountain ? 85 : night ? 35 : 165 + y / 4);
                pixels[i + 2] = (byte)(body ? 205 : mountain ? 80 : night ? 70 + y / 3 : 225);
                pixels[i + 3] = 255;
            }
            return DrawingImage.FromRgba32(width, height, pixels);
        }
        public async Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken token)
        { await Task.Delay(1000, token).ConfigureAwait(false); return Load(source); }
    }
}
