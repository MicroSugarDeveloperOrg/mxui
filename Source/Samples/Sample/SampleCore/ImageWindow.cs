using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;

namespace SampleCore;

/// <summary>
/// Image（native 图片控件）的实机验证载体。
///
/// <para>
/// <b>它验的是什么</b>：<see cref="Image"/> 是首个消费图片解码尺寸的控件 ——
/// ⑥ 那一格<b>不设宽高</b>，尺寸经 <c>IMeasureCapability&lt;ImageSource&gt;</c> 由平台解码器量出。
/// 一轮运行能看出：
/// <list type="number">
/// <item><b>四种 Stretch 对照</b> —— 同一张图放进同尺寸的四个格子
///（None 不缩放裁剪 / Fill 变形铺满 / Uniform 等比留白 / UniformToFill 等比铺满裁剪；
/// WinForms 的 UniformToFill 降级为 Zoom，能力矩阵已记录）；</item>
/// <item><b>Bytes 形态</b> —— 内存态来源与 Asset 形态同效（可切换来源）；</item>
/// <item><b>自然尺寸</b> —— 未设宽高的图片按原始尺寸占位（不塌 0）；</item>
/// <item><b>DPI</b> —— 150% 缩放下自然尺寸应与几何同比例
///（解码像素 ÷ DPI，WinForms 桥与 TextMeasurer 同一条换算纪律）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不放进 MainWindow</b>：与 TextBlockWindow/TextBoxWindow 同一条理由 ——
/// 控件的专项验证隔离进自己的窗口，坏了只坏一个窗口。
/// </para>
/// </summary>
public class ImageWindow : Window
{
    public ImageWindow()
    {
        Title = "Image 验证";
        Width = 760;
        Height = 620;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Colors.White);

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Padding = new Thickness(20),
        };

        // ①—④ 四种 Stretch 对照：同尺寸盒子（240×140），同一张 Asset 图。
        // 各格左上角的说明文字标注期望行为（文字照抄 ImageStretch 的语义）。
        stack.Children.Add(new TextBlock
        {
            Text = "四种 Stretch 对照（横向滚动，240×140）：",
            Foreground = Colors.Black,
        });

        var stretchGrid = new Grid { ColumnSpacing = 12, Width = 4 * 240 + 3 * 12 };
        stretchGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < 4; c++)
            stretchGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        var stretches = new (string Label, ImageStretch Stretch)[]
        {
            ("None 不缩放·裁剪", ImageStretch.None),
            ("Fill 变形铺满", ImageStretch.Fill),
            ("Uniform 等比留白", ImageStretch.Uniform),
            ("UniformToFill 等比铺满裁剪", ImageStretch.UniformToFill),
        };

        for (var i = 0; i < stretches.Length; i++)
        {
            var (label, stretch) = stretches[i];

            var cell = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
            var caption = new TextBlock { Text = label, Foreground = Colors.Black };
            var box = new Border
            {
                Width = 240,
                Height = 140,
                Background = new SolidColorBrush(Colors.LightGray),
                ClipToBounds = true,
            };
            var picture = new Image
            {
                Source = SampleAssets.Image("image-demo.png"),
                Stretch = stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            box.Children.Add(picture);

            cell.Children.Add(caption);
            cell.Children.Add(box);

            Grid.SetColumn(cell, i);
            stretchGrid.Children.Add(cell);
        }

        var strip = new ScrollViewer
        {
            // The enclosing vertical ScrollViewer measures its content with infinite width.
            Width = 320,
            Height = 184,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        strip.Children.Add(stretchGrid);
        stack.Children.Add(strip);

        // ⑤ Bytes 形态：与 Asset 形态同效（解码缓存的键是 ImageSource 值相等）。
        var bytes = SampleAssets.ImageBytes("image-demo.png");
        var preview = new Image { Source = bytes, Width = 240, Height = 140 };
        var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        void Choice(string label, System.Func<ImageSource?> create)
            => choices.Children.Add(new Button
            {
                Content = label,
                Width = 60,
                Height = 36,
                Command = new Command(() => preview.Source = create()),
            });
        Choice("字节", () => bytes);
        Choice("流", () => ImageSource.FromStream(new System.IO.MemoryStream(bytes.Bytes!, writable: false)));
        Choice("资源", () => SampleAssets.Image("image-demo.png"));
        Choice("损坏", () => ImageSource.FromBytes([1, 2, 3]));
        Choice("清空", () => null);
        stack.Children.Add(choices);
        stack.Children.Add(preview);

        // ⑥ 自然尺寸：不设宽高 —— 尺寸由平台解码器量出（Auto 列吃图片的真实大小）。
        stack.Children.Add(new TextBlock
        {
            Text = "⑥ 自然尺寸（未指定宽高）：",
            Foreground = Colors.Black,
        });
        var naturalGrid = new Grid { ColumnSpacing = 12 };
        naturalGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        naturalGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        naturalGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        var naturalImage = new Image
        {
            Source = SampleAssets.Image("image-demo.png"),
            Stretch = ImageStretch.Uniform,
        };
        Grid.SetColumn(naturalImage, 0);
        naturalGrid.Children.Add(naturalImage);
        var naturalCaption = new TextBlock
        {
            Text = "← Auto 列按图片自然宽度收缩",
            Foreground = Colors.Gray,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(naturalCaption, 1);
        naturalGrid.Children.Add(naturalCaption);
        stack.Children.Add(naturalGrid);

        // ⑦ 来源失效降级：不存在的文件 —— 静默空白。
        stack.Children.Add(new TextBlock
        {
            Text = "⑦ 文件不存在，图片区域应为空白。",
            Foreground = Colors.Black,
        });
        stack.Children.Add(new Image
        {
            Source = ImageSource.FromFile("no-such-image-file.png"),
            Stretch = ImageStretch.Uniform,
            Width = 240,
            Height = 140,
            Background = new SolidColorBrush(Colors.LightGray),
        });

        var page = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        page.Children.Add(stack);
        Content = page;
    }
}
