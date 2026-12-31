using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SmallControlsTextFitTests
{
    private const string SampleText = "Agjpq中文标签";
    private static readonly Color InkColor = Color.FromRgb(0xFF, 0x00, 0xFF);

    private static IEnumerable<IDrawingElement> VisualChildren(IDrawingElement root)
    {
        if (root is DrawingTemplatedControl { TemplateRoot: { } templateRoot }) yield return templateRoot;
        else if (root is IDrawingContainer container)
            foreach (var child in container.Children) yield return child;
    }

    private static IEnumerable<T> FindAll<T>(IDrawingElement root) where T : class
    {
        if (root is T match) yield return match;
        foreach (var child in VisualChildren(root))
            foreach (var item in FindAll<T>(child)) yield return item;
    }

    private static Point OriginRelativeTo(DrawingElement element, DrawingElement ancestor)
    {
        double x = 0, y = 0;
        for (DrawingElement? cur = element; cur is not null && !ReferenceEquals(cur, ancestor); cur = cur.VisualParent as DrawingElement)
        {
            x += cur.LayoutRect.Left;
            y += cur.LayoutRect.Top;
        }
        return new Point(x, y);
    }

    private static bool IsInk(byte r, byte g, byte b, byte a) => a > 16 && (r - g) >= 12 && (b - g) >= 12;

    private readonly record struct InkBand(int Top, int Bottom, int TopPixels, int BottomPixels)
    {
        public int Height => Bottom >= Top ? Bottom - Top + 1 : 0;
    }

    private static InkBand MeasureInk(byte[] rgba, int pixelWidth, int pixelHeight, int xMin, int xMax, int yMin, int yMax)
    {
        xMin = Math.Clamp(xMin, 0, pixelWidth - 1);
        xMax = Math.Clamp(xMax, xMin, pixelWidth - 1);
        yMin = Math.Clamp(yMin, 0, pixelHeight - 1);
        yMax = Math.Clamp(yMax, yMin, pixelHeight - 1);

        int top = -1, bottom = -1;
        int topPixels = 0, bottomPixels = 0;
        for (var y = yMin; y <= yMax; y++)
        {
            var count = 0;
            var row = y * pixelWidth * 4;
            for (var x = xMin; x <= xMax; x++)
            {
                var i = row + x * 4;
                if (IsInk(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3])) count++;
            }
            if (count > 0)
            {
                if (top < 0) { top = y; topPixels = count; }
                bottom = y;
                bottomPixels = count;
            }
        }
        return new InkBand(top, bottom, topPixels, bottomPixels);
    }

    private static InkBand RenderUnconstrainedInk(double fontSize, string text = SampleText)
    {
        const int w = 320, h = 80;
        using var scene = new DrawingScene { Background = Brushes.White };
        AntDesignStyles.Attach(scene);
        var tb = new DrawingTextBlock
        {
            Text = text,
            FontSize = fontSize,
            Foreground = new SolidColorBrush(InkColor),
            ClipToBounds = false,
            Margin = new Thickness(16, 20, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        scene.Content = tb;
        scene.OnLoaded();
        var image = scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(w, h)));
        var pixels = image.CopyRgba32Pixels();
        return MeasureInk(pixels, image.PixelWidth, image.PixelHeight, 0, image.PixelWidth - 1, 0, image.PixelHeight - 1);
    }

    private static InkBand RenderControlInk(DrawingElement control, Func<DrawingElement> xTarget, Action? verify = null, int width = 420, int height = 100)
    {
        using var scene = new DrawingScene { Background = Brushes.White };
        AntDesignStyles.Attach(scene);
        var inkBrush = new SolidColorBrush(InkColor);
        scene.Resources["antd.text"] = inkBrush;
        scene.Resources["antd.placeholder"] = inkBrush;
        scene.Resources["antd.primary"] = inkBrush;
        var host = new DrawingStack { Margin = new Thickness(20, 24, 20, 24) };
        host.Children.Add(control);
        scene.Content = host;
        scene.OnLoaded();
        var image = scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(width, height)));
        var pixels = image.CopyRgba32Pixels();
        var target = xTarget();
        var origin = OriginRelativeTo(target, host);
        var scaleX = image.PixelWidth / (double)width;
        var x0 = (int)Math.Floor((host.LayoutRect.Left + origin.X - 2) * scaleX);
        var x1 = (int)Math.Ceiling((host.LayoutRect.Left + origin.X + target.LayoutRect.Width + 2) * scaleX);
        verify?.Invoke();
        return MeasureInk(pixels, image.PixelWidth, image.PixelHeight, x0, x1, 0, image.PixelHeight - 1);
    }

    private static void AssertInkMatchesUnconstrained(string label, InkBand actual, InkBand expected)
    {
        Assert.IsTrue(expected.Height > 0, $"{label}: unconstrained reference produced no ink.");
        Assert.IsTrue(actual.Height >= expected.Height && actual.Height <= expected.Height + 1,
            $"{label}: painted glyph ink height {actual.Height} (rows {actual.Top}..{actual.Bottom}, topPx={actual.TopPixels}, botPx={actual.BottomPixels}) " +
            $"diverges from unconstrained {expected.Height} (rows {expected.Top}..{expected.Bottom}, topPx={expected.TopPixels}, botPx={expected.BottomPixels}).");
        Assert.IsTrue(Math.Abs(actual.TopPixels - expected.TopPixels) <= Math.Max(2, expected.TopPixels / 4),
            $"{label}: top inked row pixel count {actual.TopPixels} diverges from unconstrained {expected.TopPixels}.");
        Assert.IsTrue(Math.Abs(actual.BottomPixels - expected.BottomPixels) <= Math.Max(2, expected.BottomPixels / 4),
            $"{label}: bottom inked row pixel count {actual.BottomPixels} diverges from unconstrained {expected.BottomPixels}.");
    }

    [TestMethod]
    public void SmallControlsPaintFullGlyphInkAtHeight24()
    {
        var ref14 = RenderUnconstrainedInk(14d);
        var ref12 = RenderUnconstrainedInk(12d);
        var refOverflow12 = RenderUnconstrainedInk(12d, "+1");

        // 1. DrawingRadioButton .button.small vs plain .small
        var rb = new DrawingRadioButton { Content = SampleText, GroupName = "rb1" };
        rb.StyleClasses.Add("button"); rb.StyleClasses.Add("small");
        var rbInk = RenderControlInk(rb, () => rb, () =>
        {
            Assert.AreEqual(24d, rb.LayoutRect.Height, 0.01, "Small button radio height must be 24.");
            Assert.AreEqual(new Thickness(7, 0), rb.Padding, "Small button radio padding must be 7,0.");
        });
        AssertInkMatchesUnconstrained("DrawingRadioButton.button.small", rbInk, ref14);

        var rbPlain = new DrawingRadioButton { Content = SampleText, GroupName = "rb2" };
        rbPlain.StyleClasses.Add("small");
        _ = RenderControlInk(rbPlain, () => rbPlain, () =>
        {
            Assert.AreEqual(24d, rbPlain.LayoutRect.Height, 0.01, "Plain .small radio height must stay 24.");
            Assert.AreEqual(new Thickness(0), rbPlain.Padding, "Plain .small radio padding must remain 0.");
        });

        // 2. DrawingColorPicker Small
        var cp = new DrawingColorPicker { SelectedColor = Color.FromRgb(0x52, 0xc4, 0x1a) };
        PickerAssist.SetSize(cp, InputSize.Small);
        ColorPickerAssist.SetShowText(cp, true);
        ColorPickerAssist.SetText(cp, SampleText);
        var cpInk = RenderControlInk(cp,
            () => cp.TemplateNameScope!.Find<DrawingElement>("PART_Description")!,
            () =>
            {
                var cpSwatch = cp.TemplateNameScope!.Find<DrawingElement>("PART_ColorSwatch")!;
                Assert.AreEqual(24d, cp.LayoutRect.Height, 0.01, "Small ColorPicker height must be 24.");
                Assert.AreEqual(14d, cpSwatch.LayoutRect.Width, 0.01, "Small ColorPicker swatch width must stay 14.");
                Assert.AreEqual(14d, cpSwatch.LayoutRect.Height, 0.01, "Small ColorPicker swatch height must stay 14.");
                Assert.AreEqual(5d, OriginRelativeTo(cpSwatch, cp).Y, 0.5, "Small ColorPicker swatch top inset must stay 5px.");
            });
        AssertInkMatchesUnconstrained("DrawingColorPicker.Small", cpInk, ref14);

        // 3a. DrawingMultiSelect Small placeholder (FontSize 14, total height 24)
        var msEmpty = new DrawingMultiSelect { Width = 280, ItemsSource = new[] { "A" }, PlaceholderText = SampleText };
        MultiSelectAssist.SetSize(msEmpty, InputSize.Small);
        var phInk = RenderControlInk(msEmpty,
            () => msEmpty.TemplateNameScope!.Find<DrawingElement>("PART_Placeholder")!,
            () =>
            {
                Assert.AreEqual(24d, msEmpty.LayoutRect.Height, 0.01, "Empty Small MultiSelect height must be 24.");
                Assert.AreEqual(14d, msEmpty.TemplateNameScope!.Find<DrawingTextBlock>("PART_Placeholder")!.FontSize, 0.01, "Small MultiSelect placeholder FontSize must stay 14.");
            });
        AssertInkMatchesUnconstrained("DrawingMultiSelect.Small.Placeholder", phInk, ref14);

        // 3b. DrawingMultiSelect Small tag (FontSize 12, tag height 16) + "+1" overflow (FontSize 12, total height 24)
        var msSelected = new DrawingMultiSelect
        {
            Width = 300,
            IsSearchEnabled = false,
            ItemsSource = new[] { SampleText, "Extra" },
            SelectedValues = new object?[] { SampleText, "Extra" },
            MaxTagCount = 1
        };
        MultiSelectAssist.SetSize(msSelected, InputSize.Small);
        var tagInk = RenderControlInk(msSelected,
            () => FindAll<DrawingTag>(msSelected).First(t => t.IsVisible).TemplateNameScope!.Find<DrawingElement>("PART_ContentPresenter")!,
            () =>
            {
                var firstTag = FindAll<DrawingTag>(msSelected).First(t => t.IsVisible);
                var overflowText = msSelected.TemplateNameScope!.Find<DrawingTextBlock>("PART_OverflowText")!;
                Assert.AreEqual(24d, msSelected.LayoutRect.Height, 0.01, "Single-row Small MultiSelect height must be 24.");
                Assert.AreEqual(16d, firstTag.LayoutRect.Height, 0.01, "Small MultiSelect tag height must stay 16.");
                Assert.AreEqual(12d, firstTag.FontSize, 0.01, "Small MultiSelect tag default FontSize must be 12.");
                Assert.AreEqual(12d, overflowText.FontSize, 0.01, "Small MultiSelect overflow '+1' default FontSize must be 12.");
            });
        AssertInkMatchesUnconstrained("DrawingMultiSelect.Small.Tag", tagInk, ref12);

        var msOverflow = new DrawingMultiSelect
        {
            Width = 300,
            IsSearchEnabled = false,
            ItemsSource = new[] { SampleText, "Extra" },
            SelectedValues = new object?[] { SampleText, "Extra" },
            MaxTagCount = 1
        };
        MultiSelectAssist.SetSize(msOverflow, InputSize.Small);
        var overflowInk = RenderControlInk(msOverflow, () => msOverflow.TemplateNameScope!.Find<DrawingTextBlock>("PART_OverflowText")!);
        AssertInkMatchesUnconstrained("DrawingMultiSelect.Small.Overflow", overflowInk, refOverflow12);

        // 3c. DrawingMultiSelect Small search input (FontSize 14, total height 24)
        var msSearch = new DrawingMultiSelect { Width = 280, ItemsSource = new[] { "A" }, SearchText = SampleText };
        MultiSelectAssist.SetSize(msSearch, InputSize.Small);
        var searchInk = RenderControlInk(msSearch,
            () => msSearch.TemplateNameScope!.Find<DrawingElement>("PART_EditableTextBox")!,
            () =>
            {
                Assert.AreEqual(24d, msSearch.LayoutRect.Height, 0.01, "Small MultiSelect with search text must stay height 24.");
                Assert.AreEqual(14d, msSearch.TemplateNameScope!.Find<DrawingTextBox>("PART_EditableTextBox")!.FontSize, 0.01, "Small MultiSelect search editor FontSize must stay 14.");
            });
        AssertInkMatchesUnconstrained("DrawingMultiSelect.Small.SearchEditor", searchInk, ref14);
    }

    [TestMethod]
    public void MediumLargeTouchHeightsAndCustomFontSizeAndTemplatesWin()
    {
        using var scene = new DrawingScene();
        AntDesignStyles.Attach(scene);
        var host = new DrawingStack { Spacing = 12, Margin = new Thickness(16) };

        var rbMed = new DrawingRadioButton { Content = "Medium" }; rbMed.StyleClasses.Add("button");
        var rbLarge = new DrawingRadioButton { Content = "Large" }; rbLarge.StyleClasses.Add("button"); rbLarge.StyleClasses.Add("large");
        var rbCustom = new DrawingRadioButton { Content = "Custom", FontSize = 19, Padding = new Thickness(12, 2) };
        rbCustom.StyleClasses.Add("button"); rbCustom.StyleClasses.Add("small");

        var cpMed = new DrawingColorPicker { SelectedColor = Colors.Blue }; ColorPickerAssist.SetShowText(cpMed, true);
        var cpLarge = new DrawingColorPicker { SelectedColor = Colors.Green }; PickerAssist.SetSize(cpLarge, InputSize.Large); ColorPickerAssist.SetShowText(cpLarge, true);
        var cpCustom = new DrawingColorPicker { SelectedColor = Colors.Red, Content = new DrawingTextBlock { Text = "Custom", FontSize = 18 } };
        PickerAssist.SetSize(cpCustom, InputSize.Small);

        var msMed = new DrawingMultiSelect { Width = 240, ItemsSource = new[] { "A" }, PlaceholderText = "Medium" };
        var msLarge = new DrawingMultiSelect { Width = 240, ItemsSource = new[] { "A" }, PlaceholderText = "Large" };
        MultiSelectAssist.SetSize(msLarge, InputSize.Large);
        var msCustomFont = new DrawingMultiSelect
        {
            Width = 260,
            FontSize = 18,
            ItemsSource = new[] { "Custom", "More" },
            SelectedValues = new object?[] { "Custom", "More" },
            MaxTagCount = 1
        };
        MultiSelectAssist.SetSize(msCustomFont, InputSize.Small);
        var msCustomTemplate = new DrawingMultiSelect
        {
            Width = 200,
            IsSearchEnabled = false,
            Template = new DrawingControlTemplate(
                _ => new DrawingBorder { Height = 52, Child = new DrawingMultiSelectPresenter() },
                context => context.RegisterName("PART_SelectionPresenter", ((DrawingBorder)context.Root).Child!))
        };
        MultiSelectAssist.SetSize(msCustomTemplate, InputSize.Small);

        foreach (var el in new DrawingElement[] { rbMed, rbLarge, rbCustom, cpMed, cpLarge, cpCustom, msMed, msLarge, msCustomFont, msCustomTemplate })
            host.Children.Add(el);
        scene.Content = host;
        scene.OnLoaded();
        scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(800, 600)));

        Assert.AreEqual(32d, rbMed.LayoutRect.Height, 0.01);
        Assert.AreEqual(new Thickness(15, 4), rbMed.Padding);
        Assert.AreEqual(40d, rbLarge.LayoutRect.Height, 0.01);
        Assert.AreEqual(19d, rbCustom.FontSize, 0.01);
        Assert.AreEqual(new Thickness(12, 2), rbCustom.Padding);

        Assert.AreEqual(32d, cpMed.LayoutRect.Height, 0.01);
        Assert.AreEqual(22d, cpMed.TemplateNameScope!.Find<DrawingElement>("PART_ColorSwatch")!.LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, cpLarge.LayoutRect.Height, 0.01);
        Assert.AreEqual(30d, cpLarge.TemplateNameScope!.Find<DrawingElement>("PART_ColorSwatch")!.LayoutRect.Height, 0.01);
        Assert.AreEqual(18d, ((DrawingTextBlock)cpCustom.Content!).FontSize, 0.01);

        Assert.AreEqual(32d, msMed.LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, msLarge.LayoutRect.Height, 0.01);
        var customTag = FindAll<DrawingTag>(msCustomFont).First(t => t.IsVisible);
        Assert.AreEqual(18d, customTag.FontSize, 0.01, "User local FontSize on MultiSelect must win over Small tag default.");
        Assert.AreEqual(18d, msCustomFont.TemplateNameScope!.Find<DrawingTextBlock>("PART_OverflowText")!.FontSize, 0.01, "User local FontSize on MultiSelect must win over Small overflow default.");
        Assert.AreEqual(52d, msCustomTemplate.LayoutRect.Height, 0.01, "Custom template on Small MultiSelect must win.");

        // Touch-scale select height: tokenHeight > 16 must NOT force 16px LineHeight or 12px tag FontSize.
        using var touchScene = new DrawingScene();
        AntDesignStyles.Attach(touchScene);
        touchScene.Resources[AntDesignComponentTokens.SelectHeight.Name] = 48d;
        var msTouch = new DrawingMultiSelect
        {
            Width = 260,
            ItemsSource = new[] { "Touch", "More" },
            SelectedValues = new object?[] { "Touch", "More" },
            MaxTagCount = 1,
            PlaceholderText = "Touch"
        };
        MultiSelectAssist.SetSize(msTouch, InputSize.Small);
        touchScene.Content = msTouch;
        touchScene.OnLoaded();
        touchScene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(400, 120)));
        var touchTag = FindAll<DrawingTag>(msTouch).First(t => t.IsVisible);
        var touchPh = msTouch.TemplateNameScope!.Find<DrawingTextBlock>("PART_Placeholder")!;
        var touchOv = msTouch.TemplateNameScope.Find<DrawingTextBlock>("PART_OverflowText")!;
        var touchEd = msTouch.TemplateNameScope.Find<DrawingTextBox>("PART_EditableTextBox")!;
        Assert.IsTrue(touchTag.LayoutRect.Height > 16d, $"Touch Small tag height should exceed 16 (actual {touchTag.LayoutRect.Height}).");
        Assert.IsNull(touchPh.LineHeight, "Touch Small placeholder must not force 16px LineHeight when tokenHeight > 16.");
        Assert.AreEqual(Thickness.Zero, touchPh.Margin, "Touch Small placeholder must not apply compact vertical bleed.");
        Assert.IsNull(touchOv.LineHeight, "Touch Small overflow must not force 16px LineHeight when tokenHeight > 16.");
        Assert.AreEqual(Thickness.Zero, touchOv.Margin, "Touch Small overflow must not apply compact vertical bleed.");
        Assert.AreEqual(22d, touchEd.LineHeight, "Touch Small editor must keep standard 22px LineHeight when tokenHeight > 16.");
        Assert.AreEqual(Thickness.Zero, touchEd.Margin, "Touch Small editor must not apply compact vertical bleed.");
        Assert.IsNull(DrawingTextElement.GetLineHeight(touchTag), "Touch Small tag must not force 16px LineHeight when tokenHeight > 16.");
        Assert.AreEqual(14d, touchTag.FontSize, 0.01, "Touch Small tag must keep 14px FontSize when tokenHeight > 16.");
    }

    [TestMethod]
    public void MediumAndLargeMultiSelectRoundTripThroughSmallIsPixelIdentical()
    {
        static byte[] RenderPage(InputSize targetSize, InputSize? initialSize)
        {
            const int width = 340, height = 340;
            using var scene = new DrawingScene { Background = Brushes.White };
            AntDesignStyles.Attach(scene);
            var host = new DrawingStack { Spacing = 12, Margin = new Thickness(16) };
            var items = new[] { "中文标签", "Agjpq", "高亮" };
            var selects = new[]
            {
                new DrawingMultiSelect { Width = 280, IsSearchEnabled = false, ItemsSource = items, SelectedValues = new object?[] { "中文标签", "Agjpq", "高亮" }, MaxTagCount = 2 },
                new DrawingMultiSelect { Width = 280, ItemsSource = items, SelectedValues = new object?[] { "中文标签", "Agjpq", "高亮" }, MaxTagCount = 2 },
                new DrawingMultiSelect { Width = 280, ItemsSource = items, PlaceholderText = "请选择中文标签 Agjpq" },
                new DrawingMultiSelect { Width = 280, ItemsSource = items, SearchText = SampleText },
            };
            foreach (var ms in selects)
            {
                MultiSelectAssist.SetSize(ms, initialSize ?? targetSize);
                host.Children.Add(ms);
            }
            scene.Content = host;
            scene.OnLoaded();
            var backend = TestSnapshots.Create();
            var options = new DrawingSnapshotOptions(new Size(width, height));
            if (initialSize.HasValue)
            {
                _ = scene.RenderToImage(backend, options);
                foreach (var ms in selects) MultiSelectAssist.SetSize(ms, targetSize);
            }
            return scene.RenderToImage(backend, options).CopyRgba32Pixels();
        }

        foreach (var size in new[] { InputSize.Medium, InputSize.Large })
        {
            var direct = RenderPage(size, initialSize: null);
            var roundTrip = RenderPage(size, initialSize: InputSize.Small);
            CollectionAssert.AreEqual(direct, roundTrip, $"MultiSelect {size} toggled from Small must be pixel-identical to untouched {size}.");
        }

        var directSmall = RenderPage(InputSize.Small, initialSize: null);
        var fromMediumToSmall = RenderPage(InputSize.Small, initialSize: InputSize.Medium);
        CollectionAssert.AreEqual(directSmall, fromMediumToSmall, "MultiSelect Small toggled from Medium must be pixel-identical to untouched Small.");
    }
}
