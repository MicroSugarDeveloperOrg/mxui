using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TouchHeightContractTests
{
    private static IEnumerable<IDrawingElement> VisualChildren(IDrawingElement root)
    {
        if (root is DrawingTemplatedControl { TemplateRoot: { } tr }) yield return tr;
        else if (root is IDrawingContainer c)
            foreach (var ch in c.Children) yield return ch;
    }

    private static IEnumerable<T> FindAll<T>(IDrawingElement root) where T : class
    {
        if (root is T match) yield return match;
        foreach (var ch in VisualChildren(root))
            foreach (var item in FindAll<T>(ch)) yield return item;
    }

    private static Point OriginInScene(IDrawingElement el, DrawingScene scene)
    {
        double x = 0, y = 0;
        for (IDrawingElement? cur = el; cur is not null && !ReferenceEquals(cur, scene); cur = cur.VisualParent)
        {
            x += cur.LayoutRect.X;
            y += cur.LayoutRect.Y;
        }
        return new Point(x, y);
    }

    private static bool IsSelfOrDescendant(IDrawingElement? hit, IDrawingElement ancestor)
    {
        for (var cur = hit; cur is not null; cur = cur.VisualParent)
            if (ReferenceEquals(cur, ancestor)) return true;
        return false;
    }

    private static (double Width, double Height, double FirstY, double LastY) MeasureHitBounds(DrawingScene scene, DrawingElement target, double margin = 6)
    {
        var origin = OriginInScene(target, scene);
        var cx = origin.X + Math.Max(1, target.LayoutRect.Width / 2);
        var cy = origin.Y + Math.Max(1, target.LayoutRect.Height / 2);
        double fy = -1, ly = -1;
        for (double y = Math.Max(0, origin.Y - margin); y <= Math.Min(scene.LayoutRect.Height - 1, origin.Y + target.LayoutRect.Height + margin); y += 0.5)
        {
            if (IsSelfOrDescendant(scene.HitTest(new Point(cx, y)), target))
            {
                if (fy < 0) fy = y;
                ly = y;
            }
        }
        double fx = -1, lx = -1;
        for (double x = Math.Max(0, origin.X - margin); x <= Math.Min(scene.LayoutRect.Width - 1, origin.X + target.LayoutRect.Width + margin); x += 0.5)
        {
            if (IsSelfOrDescendant(scene.HitTest(new Point(x, cy)), target))
            {
                if (fx < 0) fx = x;
                lx = x;
            }
        }
        return (fx < 0 ? 0 : lx - fx + 0.5, fy < 0 ? 0 : ly - fy + 0.5, fy, ly);
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    [DataRow(AdaptivePlatform.Android, 48d)]
    public void MultiSelectRetainsMobileTouchFloorAndCentersSingleLineContent(AdaptivePlatform platform, double expectedFloor)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var host = new DrawingStack { Orientation = Orientation.Vertical, Spacing = 12, Margin = new Thickness(16) };
        var smallEmpty = new DrawingMultiSelect { Width = 240, ItemsSource = new[] { "A", "B" }, PlaceholderText = "Placeholder" };
        MultiSelectAssist.SetSize(smallEmpty, InputSize.Small);

        var mediumEmpty = new DrawingMultiSelect { Width = 240, ItemsSource = new[] { "A", "B" }, PlaceholderText = "Placeholder" };

        var largeEmpty = new DrawingMultiSelect { Width = 240, ItemsSource = new[] { "A", "B" }, PlaceholderText = "Placeholder" };
        MultiSelectAssist.SetSize(largeEmpty, InputSize.Large);

        var smallSelected = new DrawingMultiSelect
        {
            Width = 260,
            IsSearchEnabled = false,
            ItemsSource = new[] { "Alpha", "Beta", "Gamma" },
            SelectedValues = new object?[] { "Alpha", "Beta", "Gamma" },
            MaxTagCount = 2
        };
        MultiSelectAssist.SetSize(smallSelected, InputSize.Small);
        MultiSelectAssist.SetAllowClear(smallSelected, true);

        foreach (var ms in new[] { smallEmpty, mediumEmpty, largeEmpty, smallSelected })
            host.Children.Add(ms);

        scene.Content = host;
        scene.OnLoaded();
        scene.Measure(400, 600);
        scene.Arrange(new Rect(0, 0, 400, 600));

        // 1. All sizes obey touch floor (44 on iOS, 48 on Android)
        foreach (var ms in new[] { smallEmpty, mediumEmpty, largeEmpty, smallSelected })
        {
            Assert.AreEqual(expectedFloor, ms.LayoutRect.Height, 0.01, $"MultiSelect height must be {expectedFloor} on {platform}.");
            var hit = MeasureHitBounds(scene, ms);
            Assert.AreEqual(expectedFloor, hit.Height, 0.5, $"MultiSelect HitTest height must be {expectedFloor} on {platform}.");
        }

        // 2. Touch Small tag height is at least 24 with 14px font, and "+1" matches tag height
        var tag0 = FindAll<DrawingTag>(smallSelected).First(t => t.IsVisible);
        Assert.AreEqual(24d, tag0.LayoutRect.Height, 0.01, "Touch Small MultiSelect tag height must be 24.");
        Assert.AreEqual(14d, tag0.FontSize, 0.01, "Touch Small MultiSelect tag font size must be 14.");
        var overflow = smallSelected.TemplateNameScope!.Find<DrawingBorder>("PART_Overflow")!;
        Assert.AreEqual(24d, overflow.LayoutRect.Height, 0.01, "Overflow '+1' height must match tag height.");

        // 3. Single-line selection presenter is vertically centered within the touch floor
        var presenter = smallSelected.TemplateNameScope!.Find<DrawingElement>("PART_SelectionPresenter")!;
        var topGap = presenter.LayoutRect.Top;
        var bottomGap = smallSelected.LayoutRect.Height - presenter.LayoutRect.Bottom;
        Assert.AreEqual(topGap, bottomGap, 0.5, $"Single-line content must be vertically centered (top={topGap}, bottom={bottomGap}).");

        // 4. Touch right buttons (drop-down & clear) expand vertically to the full touch floor
        var dropBtn = smallSelected.TemplateNameScope!.Find<DrawingButton>("PART_DropDownButton")!;
        Assert.IsTrue(dropBtn.LayoutRect.Height >= expectedFloor - 0.01, $"DropDown button height {dropBtn.LayoutRect.Height} < {expectedFloor}");
        Assert.IsTrue(dropBtn.LayoutRect.Width >= 28d, $"DropDown button width {dropBtn.LayoutRect.Width} too narrow for touch");
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS)]
    [DataRow(AdaptivePlatform.Android)]
    public void MultiSelectTouchCloseButtonExpandsWithoutOverlappingAdjacentRows(AdaptivePlatform platform)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var ms = new DrawingMultiSelect
        {
            Width = 140,
            IsSearchEnabled = false,
            ItemsSource = new[] { "Tag1", "Tag2", "Tag3", "Tag4", "Tag5", "Tag6" },
            SelectedValues = new object?[] { "Tag1", "Tag2", "Tag3", "Tag4", "Tag5", "Tag6" },
            MaxTagCount = 6
        };
        MultiSelectAssist.SetSize(ms, InputSize.Small);
        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { ms } };
        scene.OnLoaded();
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));

        var visibleTags = FindAll<DrawingTag>(ms).Where(t => t.IsVisible).ToArray();
        Assert.IsTrue(visibleTags.Length >= 3, "Expected wrapped tags across multiple rows.");
        var row0Tag = visibleTags[0];
        var row0Y = OriginInScene(row0Tag, scene).Y;
        var row1Tag = visibleTags.FirstOrDefault(t => OriginInScene(t, scene).Y > row0Y + 10);
        Assert.IsNotNull(row1Tag, "Expected at least two rows of tags.");

        var close0 = row0Tag.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        var close1 = row1Tag.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        var hit0 = MeasureHitBounds(scene, close0, 6);
        var hit1 = MeasureHitBounds(scene, close1, 6);

        Assert.IsTrue(hit0.Width >= 22d, $"Touch close button hit width {hit0.Width} should be expanded >= 22.");
        Assert.IsTrue(hit0.Height >= 26d && hit0.Height <= 28.5d, $"Touch Small close button hit height {hit0.Height} should expand by at most half row spacing (24+4=28).");
        Assert.IsTrue(hit1.FirstY >= hit0.LastY, $"Adjacent rows' close button hit areas must not overlap (row0 lastY={hit0.LastY}, row1 firstY={hit1.FirstY}).");
    }

    [TestMethod]
    public void MultiSelectUserExplicitMinHeightAndHeightWinOnTouch()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.IOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var explicitMin = new DrawingMultiSelect { Width = 200, MinHeight = 36, ItemsSource = new[] { "A" }, PlaceholderText = "P" };
        MultiSelectAssist.SetSize(explicitMin, InputSize.Small);
        var explicitHeight = new DrawingMultiSelect { Width = 200, Height = 30, ItemsSource = new[] { "A" }, PlaceholderText = "P" };
        MultiSelectAssist.SetSize(explicitHeight, InputSize.Small);

        scene.Content = new DrawingStack { Spacing = 8, Margin = new Thickness(16), Children = { explicitMin, explicitHeight } };
        scene.OnLoaded();
        scene.Measure(300, 300);
        scene.Arrange(new Rect(0, 0, 300, 300));

        Assert.AreEqual(36d, explicitMin.LayoutRect.Height, 0.01, "Explicit user MinHeight must win.");
        Assert.AreEqual(30d, explicitHeight.LayoutRect.Height, 0.01, "Explicit user Height must win.");
    }

    [TestMethod]
    public void MultiSelectDesktopExplicitHeightRetainsSizeFloor()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

        var mediumBelowFloor = new DrawingMultiSelect { Width = 200, Height = 28, ItemsSource = new[] { "A" }, PlaceholderText = "P" };
        var mediumAboveFloor = new DrawingMultiSelect { Width = 200, Height = 38, ItemsSource = new[] { "A" }, PlaceholderText = "P" };
        var smallBelowFloor = new DrawingMultiSelect { Width = 200, Height = 20, ItemsSource = new[] { "A" }, PlaceholderText = "P" };
        MultiSelectAssist.SetSize(smallBelowFloor, InputSize.Small);

        scene.Content = new DrawingStack { Spacing = 8, Margin = new Thickness(16), Children = { mediumBelowFloor, mediumAboveFloor, smallBelowFloor } };
        scene.OnLoaded();
        scene.Measure(300, 300);
        scene.Arrange(new Rect(0, 0, 300, 300));

        Assert.AreEqual(32d, mediumBelowFloor.LayoutRect.Height, 0.01, "Desktop Medium with explicit Height=28 must retain MinHeight=32.");
        Assert.AreEqual(38d, mediumAboveFloor.LayoutRect.Height, 0.01, "Desktop Medium with explicit Height=38 must honor Height=38.");
        Assert.AreEqual(24d, smallBelowFloor.LayoutRect.Height, 0.01, "Desktop Small with explicit Height=20 must retain MinHeight=24.");
    }

    [TestMethod]
    public void MultiSelectDesktopCompactScopingRoundTripsCleanly()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

        var ms = new DrawingMultiSelect
        {
            Width = 260,
            IsSearchEnabled = false,
            ItemsSource = new[] { "A", "B", "C" },
            SelectedValues = new object?[] { "A", "B", "C" },
            MaxTagCount = 2,
            PlaceholderText = "P"
        };
        MultiSelectAssist.SetSize(ms, InputSize.Small);
        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { ms } };
        scene.OnLoaded();
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));

        var smallTag = FindAll<DrawingTag>(ms).First(t => t.IsVisible);
        var overflow = ms.TemplateNameScope!.Find<DrawingBorder>("PART_Overflow")!;
        var placeholder = ms.TemplateNameScope!.Find<DrawingTextBlock>("PART_Placeholder")!;
        Assert.IsTrue(smallTag.StyleClasses.Contains("compact"));
        Assert.IsFalse(smallTag.ClipToBounds);
        Assert.IsFalse(overflow.ClipToBounds);
        Assert.IsFalse(placeholder.ClipToBounds);
        Assert.AreEqual(16d, overflow.LayoutRect.Height, 0.01);

        MultiSelectAssist.SetSize(ms, InputSize.Medium);
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));

        var mediumTag = FindAll<DrawingTag>(ms).First(t => t.IsVisible);
        Assert.IsFalse(mediumTag.StyleClasses.Contains("compact"));
        Assert.IsTrue(mediumTag.ClipToBounds);
        Assert.IsTrue(overflow.ClipToBounds);
        Assert.IsTrue(placeholder.ClipToBounds);
        Assert.AreEqual(24d, overflow.LayoutRect.Height, 0.01);
    }

    [TestMethod]
    public void MultiSelectDesktopHeightsUnchangedAndOverflowMatchesTagHeight()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

        var small = new DrawingMultiSelect { Width = 260, IsSearchEnabled = false, ItemsSource = new[] { "A", "B", "C" }, SelectedValues = new object?[] { "A", "B", "C" }, MaxTagCount = 2 };
        MultiSelectAssist.SetSize(small, InputSize.Small);
        var medium = new DrawingMultiSelect { Width = 260, IsSearchEnabled = false, ItemsSource = new[] { "A", "B", "C" }, SelectedValues = new object?[] { "A", "B", "C" }, MaxTagCount = 2 };
        var large = new DrawingMultiSelect { Width = 260, IsSearchEnabled = false, ItemsSource = new[] { "A", "B", "C" }, SelectedValues = new object?[] { "A", "B", "C" }, MaxTagCount = 2 };
        MultiSelectAssist.SetSize(large, InputSize.Large);

        scene.Content = new DrawingStack { Spacing = 8, Margin = new Thickness(16), Children = { small, medium, large } };
        scene.OnLoaded();
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));

        Assert.AreEqual(24d, small.LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, medium.LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, large.LayoutRect.Height, 0.01);

        Assert.AreEqual(16d, small.TemplateNameScope!.Find<DrawingBorder>("PART_Overflow")!.LayoutRect.Height, 0.01);
        Assert.AreEqual(24d, medium.TemplateNameScope!.Find<DrawingBorder>("PART_Overflow")!.LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, large.TemplateNameScope!.Find<DrawingBorder>("PART_Overflow")!.LayoutRect.Height, 0.01);

        var smallTag = FindAll<DrawingTag>(small).First(t => t.IsVisible);
        Assert.AreEqual(16d, smallTag.LayoutRect.Height, 0.01);
        Assert.AreEqual(12d, smallTag.FontSize, 0.01);
        var closeBtn = smallTag.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        Assert.AreEqual(12d, closeBtn.LayoutRect.Width, 0.01);
        Assert.AreEqual(12d, closeBtn.LayoutRect.Height, 0.01);
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    [DataRow(AdaptivePlatform.Android, 48d)]
    public void RadioGroupDefaultAndButtonItemsObeyMobileTouchFloor(AdaptivePlatform platform, double expectedFloor)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var def = new DrawingRadioGroup { ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };
        var btnS = new DrawingRadioGroup { OptionType = DrawingRadioOptionType.Button, Size = DrawingRadioSize.Small, ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };
        var btnM = new DrawingRadioGroup { OptionType = DrawingRadioOptionType.Button, Size = DrawingRadioSize.Medium, ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };
        var btnL = new DrawingRadioGroup { OptionType = DrawingRadioOptionType.Button, Size = DrawingRadioSize.Large, ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };

        scene.Content = new DrawingStack { Spacing = 10, Margin = new Thickness(16), Children = { def, btnS, btnM, btnL } };
        scene.OnLoaded();
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));

        foreach (var rg in new[] { def, btnS, btnM, btnL })
        {
            var item = FindAll<DrawingRadioGroupItem>(rg).First();
            Assert.AreEqual(expectedFloor, item.LayoutRect.Height, 0.01, $"RadioGroupItem height must be {expectedFloor} on {platform}.");
            var hit = MeasureHitBounds(scene, item);
            Assert.AreEqual(expectedFloor, hit.Height, 0.5, $"RadioGroupItem HitTest height must be {expectedFloor} on {platform}.");
        }
    }

    [TestMethod]
    public void RadioGroupDesktopHeightsRemainUnchanged()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

        var def = new DrawingRadioGroup { ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };
        var btnS = new DrawingRadioGroup { OptionType = DrawingRadioOptionType.Button, Size = DrawingRadioSize.Small, ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };
        var btnM = new DrawingRadioGroup { OptionType = DrawingRadioOptionType.Button, Size = DrawingRadioSize.Medium, ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };
        var btnL = new DrawingRadioGroup { OptionType = DrawingRadioOptionType.Button, Size = DrawingRadioSize.Large, ItemsSource = new[] { "A", "B" }, SelectedValue = "A" };

        scene.Content = new DrawingStack { Spacing = 10, Margin = new Thickness(16), Children = { def, btnS, btnM, btnL } };
        scene.OnLoaded();
        scene.Measure(400, 400);
        scene.Arrange(new Rect(0, 0, 400, 400));

        Assert.AreEqual(32d, FindAll<DrawingRadioGroupItem>(def).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(24d, FindAll<DrawingRadioGroupItem>(btnS).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, FindAll<DrawingRadioGroupItem>(btnM).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, FindAll<DrawingRadioGroupItem>(btnL).First().LayoutRect.Height, 0.01);
    }
}
