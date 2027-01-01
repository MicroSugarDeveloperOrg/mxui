using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace Core.ContractTests;

[TestClass]
public class C442TreeSelectAndPaginationLookTests
{
    private static void Layout(DrawingScene scene, double width = 600, double height = 400)
    {
        scene.OnLoaded();
        scene.Measure(width, height);
        scene.Arrange(new Rect(0, 0, width, height));
        scene.UpdateLayout();
    }

    private static DrawingTreeSelect CreatePicker(bool cascader)
    {
        DrawingTreeSelect picker = cascader ? new DrawingCascader() : new DrawingTreeSelect();
        var leaf = new DrawingTreeViewItem { Header = "Leaf A" };
        var root = new DrawingTreeViewItem { Header = "Root A" };
        root.Items.Add(leaf);
        picker.Items.Add(root);
        return picker;
    }

    private static bool IsTransparentOrNull(Brush? brush)
        => brush is null || brush is SolidColorBrush { Color.A: 0 };

    private static Color? SolidColorOf(Brush? brush)
        => brush is SolidColorBrush solid ? solid.Color : null;

    private static Color? ResourceColor(DrawingElement scope, string key)
        => scope.TryFindResource(key, out var value) ? SolidColorOf(value as Brush) : null;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TreeSelectAndCascader_DropDownButtonFillsControlAndClickEmptyAreaOpensDropDown(bool cascader)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var picker = CreatePicker(cascader);
        picker.Width = 240;
        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { picker } };
        Layout(scene);

        var button = picker.TemplateNameScope!.Find<DrawingButton>("PART_DropDownButton");
        Assert.IsNotNull(button);

        var ownerRect = DrawingVisualGeometry.GetBounds(scene, picker)!.Value;
        var buttonRect = DrawingVisualGeometry.GetBounds(scene, button)!.Value;
        Assert.AreEqual(ownerRect.Width, buttonRect.Width, 0.01, "PART_DropDownButton must stretch to full control width when empty.");
        Assert.AreEqual(ownerRect.Height, buttonRect.Height, 0.01, "PART_DropDownButton must stretch to full control height when empty.");
        Assert.AreEqual(ownerRect.Left, buttonRect.Left, 0.01);
        Assert.AreEqual(ownerRect.Top, buttonRect.Top, 0.01);

        var rightEmptyPoint = new Point(ownerRect.Left + ownerRect.Width * 0.75, ownerRect.Top + ownerRect.Height * 0.5);
        var hit = scene.HitTest(rightEmptyPoint);
        Assert.IsNotNull(hit);
        Assert.IsTrue(DrawingInputOwnership.BelongsTo(hit, button), $"Expected HitTest on right empty area to hit PART_DropDownButton, got {hit.GetType().Name}.");

        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = rightEmptyPoint.X, Y = rightEmptyPoint.Y });
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = rightEmptyPoint.X, Y = rightEmptyPoint.Y, Button = MouseButton.Left });
        scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = rightEmptyPoint.X, Y = rightEmptyPoint.Y, Button = MouseButton.Left });
        Assert.IsTrue(picker.IsDropDownOpen, "Clicking empty right-hand area must open the dropdown.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TreeSelectAndCascader_DrawsSingleBorderLayerAndSupportsStates(bool cascader)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var picker = CreatePicker(cascader);
        picker.Width = 200;
        var longLeaf = new DrawingTreeViewItem { Header = "Extremely Long Leaf Label That Must Truncate With Ellipsis Inside Two Hundred Pixels" };
        var longRoot = new DrawingTreeViewItem { Header = "Enterprise Division Infrastructure" };
        longRoot.Items.Add(longLeaf);
        picker.Items.Add(longRoot);
        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { picker } };
        Layout(scene);

        var button = picker.TemplateNameScope!.Find<DrawingButton>("PART_DropDownButton")!;
        Assert.AreEqual(new Thickness(1), picker.BorderThickness, "Outer picker draws the single border.");
        Assert.IsTrue(button.BorderThickness.IsZero, "PART_DropDownButton must not draw a second border.");
        Assert.IsTrue(IsTransparentOrNull(button.Background), "PART_DropDownButton must not paint a duplicate opaque background.");

        var normalBorder = SolidColorOf(picker.BorderBrush);
        var normalBg = SolidColorOf(picker.Background);
        var normalFg = SolidColorOf(picker.Foreground);
        Assert.IsNotNull(normalBorder);
        Assert.IsNotNull(normalBg);
        Assert.IsNotNull(normalFg);

        // Selected long text must stay within picker width and trim with CharacterEllipsis.
        picker.SelectedItem = longLeaf;
        Layout(scene);
        var presenter = button.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter");
        Assert.IsNotNull(presenter, "Expected PART_ContentPresenter inside PART_DropDownButton.");
        var textBlock = presenter.PresentedContent as DrawingTextBlock;
        Assert.IsNotNull(textBlock, "Expected generated DrawingTextBlock for selected text.");
        Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, textBlock.EffectiveTrimming);
        var pickerBounds = DrawingVisualGeometry.GetBounds(scene, picker)!.Value;
        var textBounds = DrawingVisualGeometry.GetBounds(scene, textBlock)!.Value;
        Assert.IsTrue(textBounds.Right <= pickerBounds.Right + 0.01, $"Long text overflowed picker right edge: {textBounds.Right} > {pickerBounds.Right}");

        // Focused (:focus-within) changes border to focus color.
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(picker.Focus());
        Layout(scene);
        var focusBorder = SolidColorOf(picker.BorderBrush);
        var expectedFocus = ResourceColor(picker, "antd.focus");
        Assert.AreEqual(expectedFocus, focusBorder, "Focused picker must apply focus border brush.");

        // Error (:error via validation) applies error border even when focused.
        var contributor = new object();
        picker.SetValidationErrors(DrawingTreeSelect.SelectedItemProperty, contributor, new[] { new DataValidationError("Required") });
        Layout(scene);
        var expectedError = ResourceColor(picker, "antd.error");
        Assert.AreEqual(expectedError, SolidColorOf(picker.BorderBrush), "Validation error must apply antd.error border brush.");
        picker.SetValidationErrors(DrawingTreeSelect.SelectedItemProperty, contributor, Array.Empty<DataValidationError>());
        Layout(scene);
        Assert.AreEqual(expectedFocus, SolidColorOf(picker.BorderBrush), "Clearing validation error must restore focus border.");

        // Error class (.error) also applies error border.
        picker.StyleClasses.Add("error");
        Layout(scene);
        Assert.AreEqual(expectedError, SolidColorOf(picker.BorderBrush), "Style class 'error' must apply antd.error border brush.");
        picker.StyleClasses.Remove("error");
        Layout(scene);

        // Disabled (:disabled) updates background and foreground across the entire picker.
        picker.IsEnabled = false;
        Layout(scene);
        var expectedDisabledBg = ResourceColor(picker, "antd.surface-disabled");
        var expectedDisabledFg = ResourceColor(picker, "antd.text-disabled");
        Assert.AreEqual(expectedDisabledBg, SolidColorOf(picker.Background), "Disabled picker must apply antd.surface-disabled background.");
        Assert.AreEqual(expectedDisabledFg, SolidColorOf(picker.Foreground), "Disabled picker must apply antd.text-disabled foreground.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TreeSelectAndCascader_PreservesDesktopTouchAndExplicitHeights(bool cascader)
    {
        foreach (var (platform, expectedHeight) in new[]
        {
            (AdaptivePlatform.MacOS, 32d),
            (AdaptivePlatform.IOS, 44d),
            (AdaptivePlatform.Android, 48d),
        })
        {
            using var scene = new DrawingScene(null) { AnimationsEnabled = false };
            using var styles = AntDesignStyles.Attach(scene);
            Adaptive.SetPlatform(scene, platform);
            Adaptive.SetInteraction(scene, platform == AdaptivePlatform.MacOS ? AdaptiveInteraction.Pointer : AdaptiveInteraction.Touch);
            using var autoHeight = CreatePicker(cascader);
            autoHeight.Width = 200;
            using var smallExplicit = CreatePicker(cascader);
            smallExplicit.Width = 200;
            smallExplicit.Height = 26;
            using var tallExplicit = CreatePicker(cascader);
            tallExplicit.Width = 200;
            tallExplicit.Height = 56;
            scene.Content = new DrawingStack { Spacing = 8, Children = { autoHeight, smallExplicit, tallExplicit } };
            Layout(scene);

            foreach (var (picker, expected) in new[] { (autoHeight, expectedHeight), (smallExplicit, 26d), (tallExplicit, 56d) })
            {
                var btn = picker.TemplateNameScope!.Find<DrawingButton>("PART_DropDownButton")!;
                Assert.AreEqual(expected, picker.LayoutRect.Height, 0.01, $"{platform} picker height mismatch.");
                Assert.AreEqual(expected, btn.LayoutRect.Height, 0.01, $"{platform} PART_DropDownButton height must match picker.");
                Assert.AreEqual(200d, btn.LayoutRect.Width, 0.01, $"{platform} PART_DropDownButton width must match picker.");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Pagination_PreviousAndNextButtonsHaveNoDefaultShadowAndKeepHoverDisabledStates(bool dark)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        scene.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;

        using var pagP1 = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 1 };
        using var pagP3 = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 3 };
        using var pagSmall = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 1 };
        pagSmall.StyleClasses.Add("small");

        // Baseline DrawingButtons configured identically to pre-fix PART_Previous/PART_Next for hover/disabled parity.
        using var refHover = new DrawingButton { Content = "‹", MinWidth = 32, Height = 32, Padding = Thickness.Zero, BorderThickness = Thickness.Zero, Background = Brushes.Transparent };
        using var refDisabled = new DrawingButton { Content = "‹", IsEnabled = false, MinWidth = 32, Height = 32, Padding = Thickness.Zero, BorderThickness = Thickness.Zero, Background = Brushes.Transparent };

        scene.Content = new DrawingStack { Spacing = 12, Margin = new Thickness(16), Children = { pagP1, pagP3, pagSmall, refHover, refDisabled } };
        Layout(scene);

        foreach (var pag in new[] { pagP1, pagP3, pagSmall })
        {
            var prev = pag.TemplateNameScope!.Find<DrawingButton>("PART_Previous")!;
            var next = pag.TemplateNameScope!.Find<DrawingButton>("PART_Next")!;
            var prevContainer = prev.TemplateNameScope!.Find<AntDesignInteractionBorder>("PART_Container")!;
            var nextContainer = next.TemplateNameScope!.Find<AntDesignInteractionBorder>("PART_Container")!;
            Assert.IsTrue(IsTransparentOrNull(prevContainer.ShadowBrush), $"PART_Previous ShadowBrush must be transparent, got {prevContainer.ShadowBrush}.");
            Assert.IsTrue(IsTransparentOrNull(nextContainer.ShadowBrush), $"PART_Next ShadowBrush must be transparent, got {nextContainer.ShadowBrush}.");
        }

        // Disabled parity (Page 1 PART_Previous vs disabled baseline button)
        var disabledPrev = pagP1.TemplateNameScope!.Find<DrawingButton>("PART_Previous")!;
        Assert.IsFalse(disabledPrev.IsEnabled);
        Assert.AreEqual(SolidColorOf(refDisabled.Foreground), SolidColorOf(disabledPrev.Foreground), "Disabled foreground must remain unchanged.");
        Assert.AreEqual(SolidColorOf(refDisabled.Background), SolidColorOf(disabledPrev.Background), "Disabled background must remain unchanged.");
        Assert.AreEqual(SolidColorOf(refDisabled.BorderBrush), SolidColorOf(disabledPrev.BorderBrush), "Disabled border must remain unchanged.");

        // Hover parity (Page 3 PART_Previous vs hovered baseline button)
        var hoverPrev = pagP3.TemplateNameScope!.Find<DrawingButton>("PART_Previous")!;
        var hoverPrevBounds = DrawingVisualGeometry.GetBounds(scene, hoverPrev)!.Value;
        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = hoverPrevBounds.Left + hoverPrevBounds.Width * 0.5, Y = hoverPrevBounds.Top + hoverPrevBounds.Height * 0.5 });
        Assert.IsTrue(hoverPrev.IsPointerOver);
        var prevHoverFg = SolidColorOf(hoverPrev.Foreground);
        var prevHoverBg = SolidColorOf(hoverPrev.Background);
        var prevHoverBorder = SolidColorOf(hoverPrev.BorderBrush);

        var refHoverBounds = DrawingVisualGeometry.GetBounds(scene, refHover)!.Value;
        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = refHoverBounds.Left + refHoverBounds.Width * 0.5, Y = refHoverBounds.Top + refHoverBounds.Height * 0.5 });
        Assert.IsTrue(refHover.IsPointerOver);

        Assert.AreEqual(SolidColorOf(refHover.Foreground), prevHoverFg, "Hover foreground must remain unchanged.");
        Assert.AreEqual(SolidColorOf(refHover.Background), prevHoverBg, "Hover background must remain unchanged.");
        Assert.AreEqual(SolidColorOf(refHover.BorderBrush), prevHoverBorder, "Hover border must remain unchanged.");
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void ArrowLeavesRoomForSelectionAndPassesClicksToTrigger(bool cascader, bool dark)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        scene.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        using var picker = CreatePicker(cascader);
        picker.Width = 200;
        picker.PlaceholderText = "Choose a node";
        var node = new DrawingTreeViewItem { Header = new string('W', 60) };
        picker.Items.Add(node);
        scene.Content = new DrawingStack { Children = { picker } };
        Layout(scene);

        var button = picker.TemplateNameScope!.Find<DrawingButton>("PART_DropDownButton")!;
        var arrow = picker.TemplateNameScope.Find<AntDesignInputGlyph>("PART_Arrow")!;
        Assert.IsNotNull(arrow);
        Assert.AreEqual(InputActionGlyph.Decrease, arrow.Kind);
        Assert.IsFalse(arrow.IsHitTestVisible);
        Assert.AreEqual(ResourceColor(picker, "antd.placeholder"), SolidColorOf(arrow.Foreground));
        Assert.AreEqual(ResourceColor(picker, "antd.text-disabled"), SolidColorOf(button.Foreground));

        picker.SelectedItem = node;
        Layout(scene);
        Assert.AreEqual(ResourceColor(picker, "antd.text"), SolidColorOf(button.Foreground));
        var presenter = button.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")!;
        var label = (DrawingTextBlock)presenter.PresentedContent!;
        var bounds = DrawingVisualGeometry.GetBounds(scene, arrow)!.Value;
        var owner = DrawingVisualGeometry.GetBounds(scene, picker)!.Value;
        Assert.AreEqual(12d, bounds.Width, 0.01);
        Assert.AreEqual(11d, owner.Right - bounds.Right, 0.01);
        Assert.IsTrue(DrawingVisualGeometry.GetBounds(scene, label)!.Value.Right <= bounds.Left);
        Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, label.EffectiveTrimming);

        picker.SelectedItem = null;
        Layout(scene);
        Assert.AreEqual(ResourceColor(picker, "antd.text-disabled"), SolidColorOf(button.Foreground));
        var x = bounds.Left + bounds.Width / 2;
        var y = bounds.Top + bounds.Height / 2;
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left });
        scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left });
        Assert.IsTrue(picker.IsDropDownOpen);
    }
}
