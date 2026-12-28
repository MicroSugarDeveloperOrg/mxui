using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.SampleDesignVerification;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class ComponentThemeTokenContracts
{
    [TestMethod]
    public void ComponentConfigurationIsTypedImmutableAndPublishedForBothVariants()
    {
        var defaults = AntDesignComponentMetrics.Default;
        var custom = defaults.With(AntDesignComponentTokens.MenuItemHeight, 48d)
            .With(AntDesignComponentTokens.SelectPopupPadding, new Thickness(8))
            .With(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.Zero)
            .With(AntDesignComponentTokens.OverlayShadow, DrawingBoxShadowCollection.Empty);
        Assert.AreEqual(40d, defaults.Get(AntDesignComponentTokens.MenuItemHeight));
        Assert.AreEqual(48d, custom.Get(AntDesignComponentTokens.MenuItemHeight));
        Assert.ThrowsExactly<ArgumentException>(() => defaults.With(AntDesignComponentTokens.SelectHeight, double.NaN));
        Assert.ThrowsExactly<ArgumentException>(() => defaults.With(AntDesignComponentTokens.MenuItemPadding, new Thickness(-1)));
        Assert.ThrowsExactly<ArgumentException>(() => defaults.With(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.FromTicks(-1)));
        Assert.ThrowsExactly<ArgumentException>(() => defaults.With(new ThemeTokenKey<double>("consumer.other"), 12d));
        Assert.ThrowsExactly<ArgumentException>(() => defaults.With(new ThemeTokenKey<double>(AntDesignComponentTokens.SelectHeight.Name), double.NaN));
        Assert.ThrowsExactly<ArgumentException>(() => defaults.With(new ThemeTokenKey<string>(AntDesignComponentTokens.SelectHeight.Name), "40"));
        Assert.AreEqual(44d, defaults.With(new ThemeTokenKey<double>(AntDesignComponentTokens.SelectHeight.Name), 44d).Get(AntDesignComponentTokens.SelectHeight));
        var metrics = AntDesignMetrics.Default.WithComponents(custom);
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var tokens = new AntDesignThemeAlgorithm().Generate(AntDesignSeed.Default.WithMetrics(metrics), new(variant));
            Assert.AreEqual(48d, tokens.Get(AntDesignComponentTokens.MenuItemHeight));
            Assert.AreEqual(TimeSpan.Zero, tokens.Get(AntDesignComponentTokens.SwitchMotionDuration));
            Assert.AreSame(DrawingBoxShadowCollection.Empty, tokens.Get(AntDesignComponentTokens.OverlayShadow));
            var resources = new AntDesignResourceMapper().Map(tokens, variant);
            foreach (var key in AntDesignComponentTokens.All) Assert.IsTrue(resources.ContainsKey(key.Name), key.Name);
        }
    }

    [TestMethod]
    public void PopupsUseTheLightOrDarkVariantOfTheAreaTheyOpenFrom()
    {
        var saved = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            using var scene = new DrawingScene { AnimationsEnabled = false, RequestedThemeVariant = ThemeVariant.Light }; scene.Styles.Add(new AntDesignTheme());
            var inDark = new DrawingButton { Content = "Dark" }; var inLight = new DrawingButton { Content = "Light" };
            var dark = new DrawingStack { Children = { inDark }, RequestedThemeVariant = ThemeVariant.Dark };
            scene.Content = new DrawingStack { Children = { dark, inLight } };
            scene.Measure(800, 600); scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
            static bool Show(DrawingPopup popup, IDrawingElement target) =>
                popup is DrawingContextMenu menu ? menu.Open(target) : ((DrawingFlyout)popup).ShowAt(target);
            foreach (var popup in new DrawingPopup[] { new DrawingContextMenu { Items = { new DrawingMenuItem { Header = "Copy" } } },
                new DrawingMenuFlyout { Items = { new DrawingMenuItem { Header = "Copy" } } }, new DrawingFlyout { Content = "Text" }, new DrawingToolTip { Content = "Text" } })
            {
                Assert.IsTrue(Show(popup, inDark), popup.GetType().Name); scene.UpdateLayout();
                Assert.AreEqual(ThemeVariant.Dark, popup.ActualThemeVariant, popup.GetType().Name);
                dark.RequestedThemeVariant = ThemeVariant.Light;
                Assert.AreEqual(ThemeVariant.Light, popup.ActualThemeVariant, popup.GetType().Name + " while open");
                dark.RequestedThemeVariant = ThemeVariant.Dark; popup.Close(false);
                Assert.IsTrue(Show(popup, inLight), popup.GetType().Name); scene.UpdateLayout();
                Assert.AreEqual(ThemeVariant.Light, popup.ActualThemeVariant, popup.GetType().Name);
                popup.Close(false); popup.Dispose();
            }
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }

    [TestMethod]
    public void StandaloneAnchoredPopupsBorrowAndReleaseTheTargetsThemeScopeAutomatically()
    {
        var saved = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            using var scene = new DrawingScene { AnimationsEnabled = false }; scene.Styles.Add(new AntDesignTheme());
            var anchor = new DrawingButton { Content = "Open" }; var other = new DrawingButton { Content = "Other" };
            scene.Content = new DrawingStack { Children = { anchor, other } };
            anchor.Resources.SetToken(AntDesignComponentTokens.ToolTipPadding, new Thickness(16, 10));
            scene.Measure(1100, 1400); scene.Arrange(new(0, 0, 1100, 1400)); scene.OnLoaded();
            var tip = new DrawingToolTip { Content = "Scoped tooltip" };
            Assert.IsTrue(tip.ShowAt(anchor)); scene.UpdateLayout();
            Assert.AreSame(anchor, tip.LogicalParent); Assert.IsNotNull(tip.TemplateRoot);
            Assert.AreEqual(new Thickness(16, 10), tip.Padding); Assert.IsTrue(tip.LayoutRect.Width > 0);
            anchor.Resources.SetToken(AntDesignComponentTokens.ToolTipPadding, new Thickness(20)); Assert.AreEqual(new Thickness(20), tip.Padding);
            other.Resources.SetToken(AntDesignComponentTokens.ToolTipPadding, new Thickness(6));
            Assert.IsTrue(tip.ShowAt(other)); scene.UpdateLayout(); scene.HitTest(new Point(5, 5));
            Assert.AreSame(other, tip.LogicalParent); Assert.AreEqual(new Thickness(6), tip.Padding);
            tip.Close(false); Assert.IsNull(tip.LogicalParent); Assert.IsNull(tip.VisualParent); Assert.IsFalse(tip.IsDisposed);
            Assert.IsTrue(tip.ShowAt(anchor)); Assert.AreEqual(new Thickness(20), tip.Padding); tip.Close(false);
            // An explicitly assigned logical parent belongs to the caller, including after close.
            var caller = new DrawingStack(); anchor.LogicalOnlyChildren.Add(caller); caller.LogicalOnlyChildren.Add(tip);
            Assert.IsTrue(tip.ShowAt(anchor)); tip.Close(false); Assert.AreSame(caller, tip.LogicalParent);
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }

    [TestMethod]
    public void ExistingComponentTemplatesObserveScopedOverridesWithoutReplacingOwners()
    {
        var saved = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            var theme = new AntDesignTheme(); using var scene = new DrawingScene { AnimationsEnabled = false };
            scene.Styles.Add(theme); var board = new ComponentVerificationView(); scene.Content = board;
            Layout(); scene.OnLoaded(); var menuTemplate = board.Menu.TemplateRoot; var selectTemplate = board.Select.TemplateRoot;
            var switchTemplate = board.Toggle.TemplateRoot; var sliderTemplate = board.Slider.TemplateRoot;
            var custom = AntDesignComponentMetrics.Default.With(AntDesignComponentTokens.MenuWidth, 280d)
                .With(AntDesignComponentTokens.MenuItemHeight, 48d).With(AntDesignComponentTokens.MenuInlineIndent, 32d)
                .With(AntDesignComponentTokens.SelectHeight, 40d).With(AntDesignComponentTokens.SelectFontSize, 18d)
                .With(AntDesignComponentTokens.SelectRadius, new CornerRadius(10))
                .With(AntDesignComponentTokens.SwitchHeight, 28d).With(AntDesignComponentTokens.SwitchThumbInset, 3d)
                .With(AntDesignComponentTokens.SliderHandleDiameter, 14d).With(AntDesignComponentTokens.SliderTrackThickness, 6d);
            theme.Seed = theme.Seed.WithMetrics(AntDesignMetrics.Default.WithComponents(custom)); Layout();
            Assert.AreEqual(280d, board.Menu.Width); Assert.AreEqual(48d, board.Branch.MinHeight);
            Assert.AreEqual(32d, MenuAssist.GetInlineIndent(board.Menu));
            Assert.AreEqual(40d, board.Select.Height); Assert.AreEqual(18d, board.Select.FontSize); Assert.AreEqual(new CornerRadius(10), board.Select.CornerRadius);
            Assert.AreEqual(40d, board.Multiple.MinHeight); Assert.AreEqual(18d, board.Multiple.FontSize);
            Assert.AreEqual(28d, board.Toggle.Height);
            Assert.AreEqual(3d, board.Toggle.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch").ThumbInset);
            var track = board.Slider.TemplateNameScope!.Get<AntDesignSliderPresenter>("PART_Track");
            Assert.AreEqual(14d, track.ThumbDiameter); Assert.AreEqual(6d, track.TrackThickness);
            board.Select.Resources.SetToken(AntDesignComponentTokens.SelectHeight, 44d); Assert.AreEqual(44d, board.Select.Height);
            board.Select.Height = 53; board.Select.Resources.SetToken(AntDesignComponentTokens.SelectHeight, 60d); Assert.AreEqual(53d, board.Select.Height);
            board.Select.ClearValue(DrawingElement.HeightProperty); board.Select.Resources.RemoveToken(AntDesignComponentTokens.SelectHeight); Assert.AreEqual(40d, board.Select.Height);
            scene.RequestedThemeVariant = ThemeVariant.Dark; Layout();
            Assert.AreSame(menuTemplate, board.Menu.TemplateRoot); Assert.AreSame(selectTemplate, board.Select.TemplateRoot);
            Assert.AreSame(switchTemplate, board.Toggle.TemplateRoot); Assert.AreSame(sliderTemplate, board.Slider.TemplateRoot);
            scene.Content = null; Assert.IsFalse(board.IsDisposed); scene.Content = board; Layout();
            Assert.AreEqual(40d, board.Select.Height); Assert.AreSame(selectTemplate, board.Select.TemplateRoot);
            void Layout() { scene.Measure(1100, 1400); scene.Arrange(new(0, 0, 1100, 1400)); }
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
}
