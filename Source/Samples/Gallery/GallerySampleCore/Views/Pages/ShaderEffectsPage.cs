using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GallerySample.Views;

internal static class ShaderEffectsPage
{
    public static DrawingElement Create()
    {
        var day = new DrawingImageBrush(Landscape(false));
        var night = Landscape(true);
        var noise = Noise();
        var rotate = new DrawingCheckBox { Content = "旋转预览 10°" };
        var cards = new DrawingWrapPanel { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, ItemSpacing = 24, LineSpacing = 20 };
        var page = new DrawingStack { Spacing = 12 };
        page.Children.Add(new DrawingTextBlock { Text = "着色器效果", FontSize = 24 });
        page.Children.Add(new DrawingTextBlock { Text = "使用 GPU 查看效果。软件渲染显示原图。", Wrapping = TextLayoutWrapping.Wrap });
        page.Children.Add(rotate);
        page.Children.Add(cards);

        Add("调色", 70, value => new SunsetEffect(value));
        Add("波纹", 65, value => new RippleEffect(value));
        Add("溶解", 38, value => new ScatterEffect(value, noise));
        Add("两图过渡", 80, value => new DayNightEffect(value, night));
        return page;

        void Add(string name, int initial, Func<float, DrawingShaderEffect> create)
        {
            var preview = new DrawingBorder { Width = 224, Height = 112, Background = day, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = RelativePoint.Center };
            var label = new DrawingTextBlock { FontSize = 16 };
            var slider = new DrawingSlider { Minimum = 0, Maximum = 100, Value = initial };
            void Update()
            {
                label.Text = $"{name}   {slider.Value:0}%";
                preview.Effects = new DrawingEffectChain(create((float)(slider.Value / 100)));
            }
            slider.ValueChanged += (_, _) => Update();
            rotate.IsCheckedChanged += (_, _) => preview.RenderTransform = rotate.IsChecked == true
                ? DrawingTransform.Rotation(Math.PI / 18) : DrawingTransform.Identity;
            Update();
            var card = new DrawingStack { Width = 248, Spacing = 6 };
            card.Children.Add(label);
            card.Children.Add(new DrawingBorder { Height = 154, Child = preview });
            card.Children.Add(slider);
            cards.Children.Add(card);
        }
    }

    // Keep the two inputs aligned and independent of network or image decoders.
    private static DrawingImage Landscape(bool night)
    {
        const int width = 448, height = 224;
        var rgba = new byte[width * height * 4];
        for (int x = 0; x < width; x++)
        {
            double ridge = 108 + 24 * Math.Sin(x / 54d) + 9 * Math.Sin(x / 21d);
            double shore = 158 + 19 * Math.Sin(x / 68d - 1);
            for (int y = 0; y < height; y++)
            {
                int dx = x - (night ? 116 : 328), dy = y - 58;
                int color = y > shore ? (night ? 0x111735 : 0x145268)
                    : y > ridge ? (night ? 0x3c417f : 0x389ca4)
                    : dx * dx + dy * dy < 900 ? (night ? 0xfff6d9 : 0xffdc73)
                    : night ? 0x202052 + (y / 4) * 0x020103 : 0x49b4ec + y * 0x010000;
                int i = (y * width + x) * 4;
                rgba[i] = (byte)(color >> 16);
                rgba[i + 1] = (byte)(color >> 8);
                rgba[i + 2] = (byte)color;
                rgba[i + 3] = 255;
            }
        }
        return DrawingImage.FromRgba32(width, height, rgba);
    }

    private static DrawingImage Noise()
    {
        var random = new Random(355);
        var rgba = new byte[112 * 56 * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = rgba[i + 1] = rgba[i + 2] = (byte)random.Next(256);
            rgba[i + 3] = 255;
        }
        return DrawingImage.FromRgba32(112, 56, rgba);
    }
}
