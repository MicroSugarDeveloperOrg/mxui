using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.Styles.Assists;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class AntDesignButtonTemplateContractTests
{
    private static Brush Token(DrawingElement element, string name)
    {
        Assert.IsTrue(element.TryFindResource("antd." + name, out var value));
        return (Brush)value!;
    }
    private static SolidColorBrush Paint(string color) => new(Color.FromHtml(color));
    private static PointerEventArgs Pointer(PointerPhase phase) => new(phase, PointerDeviceType.Mouse)
        { X = 10, Y = 10, Button = phase is PointerPhase.Pressed or PointerPhase.Released ? MouseButton.Left : MouseButton.None };

    [TestMethod]
    [DataRow(ButtonSize.Small, 24d)]
    [DataRow(ButtonSize.Medium, 32d)]
    [DataRow(ButtonSize.Large, 40d)]
    public void DefaultButtonKeepsItsDesignHeightInAStretchingSlot(ButtonSize size, double height)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton { Content = "Button" };
        scene.Content = button;
        ButtonAssist.SetSize(button, size);
        scene.Measure(300, 100);
        scene.Arrange(new Rect(0, 0, 300, 100));

        Assert.AreEqual(height, button.DesiredSize.Height);
        Assert.AreEqual(new Rect(0, 0, button.DesiredSize.Width, height), button.LayoutRect);
    }

    [TestMethod]
    [DataRow(ButtonSize.Small, 24d)]
    [DataRow(ButtonSize.Medium, 32d)]
    [DataRow(ButtonSize.Large, 40d)]
    public void SplitButtonKeepsBothActionsAtTheSameSizeAndHeight(ButtonSize size, double height)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var split = new DrawingSplitButton { Content = "Run" };
        ButtonAssist.SetSize(split, size);
        scene.Content = split;

        void Layout()
        {
            scene.Measure(300, 120);
            scene.Arrange(new Rect(0, 0, 300, 120));
        }

        Layout();
        var secondary = split.TemplateNameScope!.Get<DrawingButton>("PART_SecondaryButton");
        Assert.AreEqual(height, split.LayoutRect.Height);
        Assert.AreEqual(size, ButtonAssist.GetSize(secondary));
        Assert.AreEqual(height, secondary.LayoutRect.Height);

        using var tallContent = new DrawingBorder { Width = 50, Height = 58 };
        split.Content = tallContent;
        Layout();
        Assert.IsTrue(split.LayoutRect.Height >= 58);
        Assert.AreEqual(split.LayoutRect.Height, secondary.LayoutRect.Height);
    }

    [TestMethod]
    public void VerticalPaddingAndMultilineContentGrowTheChromeButExplicitHeightWins()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var caption = new DrawingStack();
        using var firstLine = new DrawingTextBlock { Text = "First", Height = 18 };
        using var secondLine = new DrawingTextBlock { Text = "Second", Height = 18 };
        using var button = new DrawingButton { Content = caption, Padding = new Thickness(24, 8) };
        caption.Children.Add(firstLine);
        caption.Children.Add(secondLine);
        scene.Content = button;

        void Layout()
        {
            scene.Measure(300, 110);
            scene.Arrange(new Rect(0, 0, 300, 110));
        }

        Layout();
        var chrome = button.TemplateNameScope!.Get<DrawingBorder>("PART_Container");
        Assert.IsTrue(chrome.LayoutRect.Height >= 52);
        Assert.AreEqual(18d, secondLine.LayoutRect.Height);
        Assert.IsTrue(secondLine.LayoutRect.Bottom <= caption.LayoutRect.Height);
        button.Height = 44;
        Layout();
        Assert.AreEqual(44d, button.LayoutRect.Height);

        button.Height = 20;
        Layout();
        Assert.AreEqual(20d, button.LayoutRect.Height);
        Assert.AreEqual(0d, button.MinHeight);

        button.MinHeight = 22;
        Layout();
        Assert.AreEqual(22d, button.LayoutRect.Height);
        button.ClearValue(DrawingElement.MinHeightProperty);
        button.Height = double.NaN;
        Layout();
        Assert.AreEqual(32d, button.MinHeight);
        Assert.IsTrue(chrome.LayoutRect.Height >= 52);
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.Android, 48d)]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    public void SmallButtonRetainsTheMobileTouchFloor(AdaptivePlatform platform, double height)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton { Content = "Button" };
        scene.Content = button;
        ButtonAssist.SetSize(button, ButtonSize.Small);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);
        scene.Measure(300, 100);
        scene.Arrange(new Rect(0, 0, 300, 100));

        Assert.AreEqual(height, button.LayoutRect.Height);
    }

    [TestMethod]
    public void SlotsTrackContentAndReplacementNeverOwnsUserElements()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Width = 200, Content = "caption" };
        using var left = new DrawingTextBlock { Text = "left", Width = 20 };
        using var right = new DrawingTextBlock { Text = "right", Width = 20 };
        ControlAssist.SetInnerLeftContent(button, left); ControlAssist.SetInnerRightContent(button, right);
        scene.Children.Add(button);
        using var styles = AntDesignStyles.Attach(scene);
        var root = button.TemplateRoot!;
        var grid = (DrawingPanel)button.TemplateNameScope!.Get<DrawingBorder>("PART_Container").Child!;
        Assert.AreEqual(4, grid.Children.Count);
        var center = button.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        var leftSlot = button.TemplateNameScope.Get<DrawingContentPresenter>("PART_LeftContentPresenter");
        Assert.AreSame(left, leftSlot.PresentedContent);
        Assert.AreEqual("caption", ((DrawingTextBlock)center.PresentedContent!).Text);
        button.Content = "updated";
        Assert.AreEqual("updated", ((DrawingTextBlock)center.PresentedContent!).Text);
        button.HorizontalContentAlignment = HorizontalAlignment.Right;
        Assert.AreEqual(HorizontalAlignment.Right, center.HorizontalContentAlignment);
        scene.Arrange(new Rect(0, 0, 200, 32)); button.Arrange(new Rect(0, 0, 200, 32));
        Assert.AreSame(button, scene.HitTest(new Point(20, 10)));
        button.Template = AntDesignButtonTemplate.Create();
        Assert.IsTrue(root.IsDisposed); Assert.IsFalse(left.IsDisposed); Assert.IsFalse(right.IsDisposed);
        Assert.AreSame(left, button.TemplateNameScope!.Get<DrawingContentPresenter>("PART_LeftContentPresenter").PresentedContent);
        button.Theme = null; button.ClearValue(DrawingTemplatedControl.TemplateProperty);
        Assert.IsNull(left.VisualParent); Assert.IsNull(right.VisualParent);
        Assert.IsFalse(left.IsDisposed); Assert.IsFalse(right.IsDisposed);
    }

    [TestMethod]
    public void StateAppearanceIsOnTheButtonAndDisabledWinsOverClassesAndPressed()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Width = 160, Content = "state" };
        button.StyleClasses.Add("primary"); button.StyleClasses.Add("error");
        scene.Children.Add(button); using var styles = AntDesignStyles.Attach(scene);
        button.Arrange(new Rect(0, 0, 160, 32));
        var chrome = button.TemplateNameScope!.Get<DrawingBorder>("PART_Container");
        var caption = button.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        Assert.AreEqual(Token(button, "error"), chrome.Background);
        button.OnPointerEntered(Pointer(PointerPhase.Entered));
        Assert.AreEqual(Token(button, "error-hover"), chrome.Background);
        Assert.AreEqual(Token(button, "error-hover"), button.Background);
        ControlAssist.SetPointerOverBackground(button, Brushes.Gold);
        Assert.AreSame(Brushes.Gold, chrome.Background);
        button.OnPointerPressed(Pointer(PointerPhase.Pressed));
        Assert.AreEqual(Token(button, "error-active"), chrome.Background);
        button.IsEnabled = false;
        Assert.AreEqual(Token(button, "surface-disabled"), chrome.Background);
        Assert.AreEqual(Token(button, "text-disabled"), caption.Foreground);
        Assert.AreEqual(new Thickness(1d), chrome.BorderThickness); Assert.AreEqual(CursorShape.No, button.Cursor);
        button.IsEnabled = true; button.OnPointerExited(Pointer(PointerPhase.Exited));
        Assert.AreEqual(Token(button, "error"), chrome.Background); Assert.AreEqual(new Thickness(1d), chrome.BorderThickness);
        Assert.AreEqual(CursorShape.Hand, button.Cursor);
    }

    [TestMethod]
    [DataRow("stop")]
    [DataRow("stop primary")]
    [DataRow("stop primary error")]
    public void ApplicationStylesReplaceTheStateColors(string classes)
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Width = 160, Content = "stop" };
        foreach (var name in classes.Split(' ')) button.StyleClasses.Add(name);
        scene.Children.Add(button); using var theme = AntDesignStyles.Attach(scene);
        static DrawingStyleRule Rule(string? state, string background, string? border = null, string? foreground = null)
        {
            var selector = DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForClass("stop"));
            if (state is not null) selector = selector.And(DrawingStyleSelector.ForState(state));
            var setters = new List<DrawingStyleSetter> { new(DrawingElement.BackgroundProperty, Paint(background)) };
            if (border is not null) setters.Add(new(DrawingTemplatedControl.BorderBrushProperty, Paint(border)));
            if (foreground is not null) setters.Add(new(DrawingButton.ForegroundProperty, Paint(foreground)));
            return new DrawingStyleRule(selector, setters);
        }
        using var styles = new DrawingStyleSheet([Rule(null, "#d92d20", "#d92d20", "#ffffff"),
            Rule("hover", "#000000", "#111111", "#eeeeee"), Rule("pressed", "#00aa00")]).Attach(button);
        button.Arrange(new Rect(0, 0, 160, 32));
        var chrome = button.TemplateNameScope!.Get<DrawingBorder>("PART_Container");
        var caption = button.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        void Shows(string background, string border, string foreground)
        {
            Assert.AreEqual(Paint(background), chrome.Background);
            Assert.AreEqual(Paint(border), chrome.BorderBrush);
            Assert.AreEqual(Paint(foreground), caption.Foreground);
        }
        Shows("#d92d20", "#d92d20", "#ffffff");
        button.OnPointerEntered(Pointer(PointerPhase.Entered)); Shows("#000000", "#111111", "#eeeeee");
        button.OnPointerPressed(Pointer(PointerPhase.Pressed)); Shows("#00aa00", "#111111", "#eeeeee");
        button.IsEnabled = false; button.IsEnabled = true; button.OnPointerExited(Pointer(PointerPhase.Exited)); Shows("#d92d20", "#d92d20", "#ffffff");
    }

    [TestMethod]
    [DataRow("", "surface", "text", 1d)]
    [DataRow("primary", "primary", "text-light", 1d)]
    [DataRow("error", "surface", "error", 1d)]
    [DataRow("warning", "surface", "warning", 1d)]
    [DataRow("success", "surface", "success", 1d)]
    [DataRow("primary error", "error", "text-light", 1d)]
    [DataRow("primary warning", "warning", "text-light", 1d)]
    [DataRow("primary success", "success", "text-light", 1d)]
    [DataRow("text", null, "text", 0d)]
    [DataRow("link", null, "primary", 0d)]
    [DataRow("link error", null, "error", 0d)]
    [DataRow("link warning", null, "warning", 0d)]
    [DataRow("link success", null, "success", 0d)]
    public void VariantsFollowLocalThemeAndResources(string classes, string? background, string foreground, double border)
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Content = "variant" };
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) button.StyleClasses.Add(name);
        scene.Children.Add(button); using var styles = AntDesignStyles.Attach(scene);
        var chrome = button.TemplateNameScope!.Get<DrawingBorder>("PART_Container");
        var caption = button.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        Assert.AreEqual(background is null ? Brushes.Transparent : Token(button, background), chrome.Background);
        Assert.AreEqual(Token(button, foreground), caption.Foreground); Assert.AreEqual(new Thickness(border), chrome.BorderThickness);
        button.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(Token(button, foreground), caption.Foreground);
        if (background is not null) Assert.AreEqual(Token(button, background), chrome.Background);
        button.Resources["antd." + foreground] = Brushes.Gold;
        Assert.AreSame(Brushes.Gold, caption.Foreground);
        button.StyleClasses.Add("right-angle"); Assert.AreEqual(new CornerRadius(0), chrome.CornerRadius);
        caption.Foreground = Brushes.Blue; button.IsEnabled = false;
        Assert.AreSame(Brushes.Blue, caption.Foreground);
        caption.ClearValue(DrawingContentPresenter.ForegroundProperty);
        Assert.AreEqual(Token(button, "text-disabled"), caption.Foreground);
    }
    [TestMethod]
    [DataRow("", -1, false)]
    [DataRow("", 0, false)]
    [DataRow("", 128, false)]
    [DataRow("", 255, false)]
    [DataRow("primary", -1, true)]
    [DataRow("primary", 0, true)]
    [DataRow("primary", 128, true)]
    [DataRow("primary", 255, true)]
    [DataRow("primary error", -1, false)]
    [DataRow("primary error", 0, false)]
    [DataRow("primary error", 128, false)]
    [DataRow("primary error", 255, false)]
    public void ShadowOnlyPaintsBelowTheButtonAndCanBeOverridden(string classes, int alpha, bool dark)
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        scene.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        using var styles = AntDesignStyles.Attach(scene);
        using var canvas = new DrawingCanvas { Background = new SolidColorBrush(Colors.White) };
        using var button = new DrawingButton { Width = 48, Height = 32, CornerRadius = new CornerRadius(6) };
        foreach (var styleClass in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            button.StyleClasses.Add(styleClass);
        button.StyleClasses.Add("test-shadow-override");
        button.Background = alpha < 0 ? null : new SolidColorBrush(Color.FromArgb((byte)alpha, 80, 120, 160));
        DrawingCanvas.SetLeft(button, 8);
        DrawingCanvas.SetTop(button, 8);
        canvas.Children.Add(button);
        scene.Children.Add(canvas);
        scene.OnLoaded();

        var backend = TestSnapshots.Create();
        var options = new DrawingSnapshotOptions(new Size(72, 56));
        byte[] Render() => scene.RenderToImage(backend, options).CopyRgba32Pixels();
        var withShadow = Render();
        var chrome = button.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Container");
        Assert.IsInstanceOfType<SolidColorBrush>(chrome.ShadowBrush);
        Assert.IsTrue(((SolidColorBrush)chrome.ShadowBrush).Color.A > 0);

        var selector = DrawingStyleSelector.ForType<AntDesignInteractionBorder>()
            .And(DrawingStyleSelector.ForId("PART_Container"))
            .TemplateOf(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForClass("test-shadow-override")));
        using var overrideStyle = new DrawingStyleSheet([
            new DrawingStyleRule(selector, [
                new DrawingStyleSetter(AntDesignInteractionBorder.ShadowBrushProperty, Brushes.Transparent)], BindableValuePriority.StyleTrigger)])
            .AttachScope(button);
        Assert.AreSame(Brushes.Transparent, chrome.ShadowBrush);
        var withoutShadow = Render();

        const int stride = 72 * 4;
        for (var y = 8; y < 40; y++)
        {
            var offset = y * stride + 8 * 4;
            Assert.IsTrue(withShadow.AsSpan(offset, 48 * 4).SequenceEqual(withoutShadow.AsSpan(offset, 48 * 4)),
                $"Shadow painted inside the button on row {y}.");
        }
        var below = 40 * stride + 32 * 4;
        Assert.IsFalse(withShadow.AsSpan(below, 4).SequenceEqual(withoutShadow.AsSpan(below, 4)),
            "The default shadow should still paint below the button.");
    }

    [TestMethod]
    public void SplitChromeAndDataGridFilterSizingRespectApplicationStyles()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var split = new DrawingSplitButton();
        using var header = new DrawingDataGridColumnHeader();
        scene.Children.Add(split);
        scene.Children.Add(header);

        var chrome = split.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Container");
        var filter = header.TemplateNameScope!.Get<DrawingButton>("PART_FilterButton");
        Assert.IsInstanceOfType<SolidColorBrush>(chrome.ShadowBrush);
        Assert.AreEqual(26d, filter.Width);
        Assert.AreEqual(26d, filter.Height);

        using var overrides = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForId("PART_Container")
                .TemplateOf(DrawingStyleSelector.ForType<DrawingSplitButton>()), [
                new DrawingStyleSetter(AntDesignInteractionBorder.ShadowBrushProperty, Brushes.Blue)]),
            new DrawingStyleRule(DrawingStyleSelector.ForId("PART_FilterButton")
                .TemplateOf(DrawingStyleSelector.ForType<DrawingDataGridColumnHeader>()), [
                new DrawingStyleSetter(DrawingElement.WidthProperty, 34d),
                new DrawingStyleSetter(DrawingElement.HeightProperty, 30d)])]).AttachScope(scene);
        Assert.AreSame(Brushes.Blue, chrome.ShadowBrush);
        Assert.AreEqual(34d, filter.Width);
        Assert.AreEqual(30d, filter.Height);
    }

}
