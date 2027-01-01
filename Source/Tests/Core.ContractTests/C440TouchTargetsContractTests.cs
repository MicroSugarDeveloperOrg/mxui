using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class C440TouchTargetsContractTests
{
    private sealed class TreeNode { public string Name { get; set; } = ""; public List<TreeNode> Children { get; set; } = new(); public override string ToString() => Name; }

    private static IEnumerable<IDrawingElement> VisualChildren(IDrawingElement root)
    {
        if (root is DrawingTemplatedControl { TemplateRoot: { } tr }) yield return tr;
        else if (root is IDrawingContainer c)
            foreach (var ch in c.Children) yield return ch;
    }

    private static IEnumerable<T> FindAll<T>(IDrawingElement? root) where T : class
    {
        if (root is null) yield break;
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

    private static (double Width, double Height, double FirstX, double LastX, double FirstY, double LastY) MeasureHitBounds(DrawingScene scene, DrawingElement target, double margin = 8)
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
        return (fx < 0 ? 0 : lx - fx + 0.5, fy < 0 ? 0 : ly - fy + 0.5, fx, lx, fy, ly);
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    [DataRow(AdaptivePlatform.Android, 48d)]
    public void ToggleButtonTreeSelectCascaderSliderAndMenuMeetMobileTouchFloor(AdaptivePlatform platform, double expectedFloor)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var tbS = new DrawingToggleButton { Content = "S" }; tbS.StyleClasses.Add("small");
        var tbM = new DrawingToggleButton { Content = "M" };
        var tbL = new DrawingToggleButton { Content = "L" }; tbL.StyleClasses.Add("large");
        var ts = new DrawingTreeSelect { Width = 180 };
        var cas = new DrawingCascader { Width = 180 };
        var slH = new DrawingSlider { Width = 180, Minimum = 0, Maximum = 100, Value = 40 };
        var slV = new DrawingSlider { Orientation = Orientation.Vertical, Height = 120, Minimum = 0, Maximum = 100, Value = 40 };
        var menuV = new DrawingMenu { Width = 180, Mode = DrawingMenuMode.Vertical };
        menuV.Items.Add(new DrawingMenuItem { Header = "V1" });
        var menuI = new DrawingMenu { Width = 180, Mode = DrawingMenuMode.Inline };
        menuI.Items.Add(new DrawingMenuItem { Header = "I1" });
        var menuH = new DrawingMenu { Width = 200, Mode = DrawingMenuMode.Horizontal };
        menuH.Items.Add(new DrawingMenuItem { Header = "H1" });

        scene.Content = new DrawingStack
        {
            Spacing = 10,
            Margin = new Thickness(16),
            Children = { tbS, tbM, tbL, ts, cas, slH, slV, menuV, menuI, menuH }
        };
        scene.OnLoaded();
        scene.Measure(600, 900);
        scene.Arrange(new Rect(0, 0, 600, 900));

        foreach (var el in new DrawingElement[] { tbS, tbM, tbL, ts, cas, slH })
        {
            Assert.AreEqual(expectedFloor, el.LayoutRect.Height, 0.01, $"{el.GetType().Name} height on {platform}");
            Assert.AreEqual(expectedFloor, MeasureHitBounds(scene, el).Height, 0.5, $"{el.GetType().Name} hit height on {platform}");
        }

        Assert.AreEqual(expectedFloor, slV.LayoutRect.Width, 0.01, $"Vertical slider width on {platform}");
        Assert.AreEqual(expectedFloor, MeasureHitBounds(scene, slV).Width, 0.5, $"Vertical slider hit width on {platform}");

        var vItem = FindAll<DrawingMenuItem>(menuV).First();
        var iItem = FindAll<DrawingMenuItem>(menuI).First();
        var hItem = FindAll<DrawingMenuItem>(menuH).First();
        Assert.AreEqual(expectedFloor, vItem.LayoutRect.Height, 0.01, $"Vertical menu item height on {platform}");
        Assert.AreEqual(expectedFloor, MeasureHitBounds(scene, vItem).Height, 0.5, $"Vertical menu item hit height on {platform}");
        Assert.AreEqual(expectedFloor, iItem.LayoutRect.Height, 0.01, $"Inline menu item height on {platform}");
        Assert.AreEqual(46d, hItem.LayoutRect.Height, 0.01, "Horizontal menu item remains 46 on mobile.");
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS, 44d, 40d)]
    [DataRow(AdaptivePlatform.Android, 48d, 44d)]
    public void SegmentedFrameAndItemsMatchTouchFloorWithInsetIndicator(AdaptivePlatform platform, double expectedFloor, double expectedIndicatorHeight)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var segS = new DrawingSegmented { Size = SegmentedSize.Small, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var segM = new DrawingSegmented { Size = SegmentedSize.Medium, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var segL = new DrawingSegmented { Size = SegmentedSize.Large, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };

        scene.Content = new DrawingStack { Spacing = 10, Margin = new Thickness(16), Children = { segS, segM, segL } };
        scene.OnLoaded();
        scene.Measure(500, 500);
        scene.Arrange(new Rect(0, 0, 500, 500));

        foreach (var seg in new[] { segS, segM, segL })
        {
            Assert.AreEqual(expectedFloor, seg.LayoutRect.Height, 0.01, $"Segmented outer height ({seg.Size}) on {platform}");
            var items = FindAll<DrawingSegmentedItem>(seg).ToArray();
            Assert.AreEqual(expectedFloor, items[0].LayoutRect.Height, 0.01, $"Segmented item height ({seg.Size}) on {platform}");
            Assert.AreEqual(expectedFloor, MeasureHitBounds(scene, items[0]).Height, 0.5, $"Segmented item hit height ({seg.Size}) on {platform}");
            var ind = seg.TemplateNameScope!.Find<DrawingElement>("PART_SelectionIndicator")!;
            Assert.AreEqual(expectedIndicatorHeight, ind.LayoutRect.Height, 0.01, $"Segmented indicator visual height ({seg.Size}) on {platform}");
        }
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS, 44d, 21d)]
    [DataRow(AdaptivePlatform.Android, 48d, 23d)]
    public void ButtonSpinnerMeetsTouchFloorAndExpandsStackedButtonsWithoutOverlap(AdaptivePlatform platform, double expectedFloor, double expectedButtonHeight)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var spin = new DrawingButtonSpinner { Width = 180, Content = "42" };
        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { spin } };
        scene.OnLoaded();
        scene.Measure(400, 200);
        scene.Arrange(new Rect(0, 0, 400, 200));

        Assert.AreEqual(expectedFloor, spin.LayoutRect.Height, 0.01);
        var inc = spin.TemplateNameScope!.Find<DrawingRepeatButton>("PART_IncreaseButton")!;
        var dec = spin.TemplateNameScope!.Find<DrawingRepeatButton>("PART_DecreaseButton")!;
        var incHit = MeasureHitBounds(scene, inc);
        var decHit = MeasureHitBounds(scene, dec);

        Assert.AreEqual(36d, incHit.Width, 0.5, $"Increase button hit width on {platform}");
        Assert.AreEqual(expectedButtonHeight, incHit.Height, 0.5, $"Increase button hit height on {platform}");
        Assert.AreEqual(36d, decHit.Width, 0.5, $"Decrease button hit width on {platform}");
        Assert.AreEqual(expectedButtonHeight, decHit.Height, 0.5, $"Decrease button hit height on {platform}");
        Assert.IsTrue(decHit.FirstY >= incHit.LastY, $"Stacked spin buttons must not overlap (inc.LastY={incHit.LastY}, dec.FirstY={decHit.FirstY}).");
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    [DataRow(AdaptivePlatform.Android, 48d)]
    public void PaginationExpandsHitTargetsWithoutChangingVisualBoxOrOverlapping(AdaptivePlatform platform, double expectedHeight)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var pagDef = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 2 };
        var pagSm = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 2 };
        pagSm.StyleClasses.Add("small");

        scene.Content = new DrawingStack { Spacing = 16, Margin = new Thickness(16), Children = { pagDef, pagSm } };
        scene.OnLoaded();
        scene.Measure(800, 400);
        scene.Arrange(new Rect(0, 0, 800, 400));

        void Check(DrawingPagination pag, double visualExtent, double expectedHitWidth)
        {
            var prev = pag.TemplateNameScope!.Find<DrawingButton>("PART_Previous")!;
            var pages = FindAll<DrawingPaginationPageButton>(pag).ToArray();
            var next = pag.TemplateNameScope!.Find<DrawingButton>("PART_Next")!;

            var prevHit = MeasureHitBounds(scene, prev);
            var p0Hit = MeasureHitBounds(scene, pages[0]);
            var p1Hit = MeasureHitBounds(scene, pages[1]);
            var nextHit = MeasureHitBounds(scene, next);

            Assert.AreEqual(expectedHitWidth, prevHit.Width, 0.5);
            Assert.AreEqual(expectedHeight, prevHit.Height, 0.5);
            Assert.AreEqual(expectedHitWidth, p0Hit.Width, 0.5);
            Assert.AreEqual(expectedHeight, p0Hit.Height, 0.5);
            Assert.AreEqual(expectedHitWidth, nextHit.Width, 0.5);
            Assert.AreEqual(expectedHeight, nextHit.Height, 0.5);

            // Visual boxes remain 32x32 / 24x24 with 8px visual spacing
            var c0 = pages[0].TemplateNameScope!.Find<DrawingElement>("PART_Container")!;
            var c1 = pages[1].TemplateNameScope!.Find<DrawingElement>("PART_Container")!;
            Assert.AreEqual(visualExtent, c0.LayoutRect.Width, 0.01);
            Assert.AreEqual(visualExtent, c0.LayoutRect.Height, 0.01);
            var visualGap = OriginInScene(c1, scene).X - (OriginInScene(c0, scene).X + c0.LayoutRect.Width);
            Assert.AreEqual(8d, visualGap, 0.5, "Visual gap between pagination buttons must stay 8px.");

            // Zero overlap between adjacent hit targets
            Assert.IsTrue(p0Hit.FirstX >= prevHit.LastX, "Previous and page 1 must not overlap.");
            Assert.IsTrue(p1Hit.FirstX >= p0Hit.LastX, "Adjacent page buttons must not overlap.");
        }

        Check(pagDef, 32d, 40d);
        Check(pagSm, 24d, 32d);
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS)]
    [DataRow(AdaptivePlatform.Android)]
    public void TagUsesB1PreservingRowHeight22AndExpandingCloseAndCheckableHitAreas(AdaptivePlatform platform)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var tagClose = new DrawingTag { Content = "TagA", IsClosable = true };
        var tagCheck = new DrawingTag { Content = "TagB", IsCheckable = true };
        var tagStatic = new DrawingTag { Content = "TagC" };
        var row = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 8, Children = { tagClose, tagCheck, tagStatic } };

        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { row } };
        scene.OnLoaded();
        scene.Measure(500, 200);
        scene.Arrange(new Rect(0, 0, 500, 200));

        // B1: all tags keep 22px layout row height
        Assert.AreEqual(22d, tagClose.LayoutRect.Height, 0.01);
        Assert.AreEqual(22d, tagCheck.LayoutRect.Height, 0.01);
        Assert.AreEqual(22d, tagStatic.LayoutRect.Height, 0.01);

        var closeBtn = tagClose.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        var closeHit = MeasureHitBounds(scene, closeBtn, 8);
        Assert.AreEqual(24d, closeHit.Width, 0.5, "Touch Tag close button hit width must be 24.");
        Assert.AreEqual(30d, closeHit.Height, 0.5, "Touch Tag close button hit height must be 30.");

        var checkHit = MeasureHitBounds(scene, tagCheck, 8);
        Assert.AreEqual(30d, checkHit.Height, 0.5, "Touch checkable Tag hit height must be 30 (4px above and below).");

        // Adjacent tags must not overlap horizontally
        Assert.IsTrue(checkHit.FirstX >= closeHit.LastX, "Closable tag close button must not overlap adjacent tag.");
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.IOS)]
    [DataRow(AdaptivePlatform.Android)]
    public void WideTreeViewExpandButtonRemainsCompact22x24OnMobile(AdaptivePlatform platform)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

        var tv = new DrawingTreeView { Width = 240, Height = 120, ChildrenSelector = o => ((TreeNode)o!).Children };
        tv.ItemsSource = new[] { new TreeNode { Name = "Root", Children = { new TreeNode { Name = "Child" } } } };

        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { tv } };
        scene.OnLoaded();
        scene.Measure(1024, 768);
        scene.Arrange(new Rect(0, 0, 1024, 768));

        var expand = FindAll<DrawingTreeViewRow>(tv).First().TemplateNameScope!.Find<DrawingToggleButton>("PART_Expand")!;
        Assert.AreEqual(22d, expand.Width, 0.01, "Wide-screen TreeView expand button Width must remain 22.");
        Assert.AreEqual(24d, expand.Height, 0.01, "Wide-screen TreeView expand button Height must remain 24.");
        Assert.AreEqual(22d, expand.LayoutRect.Width, 0.01, "Wide-screen TreeView expand button arranged width must remain 22.");
        Assert.IsTrue(expand.LayoutRect.Height <= 24d, $"Wide-screen TreeView expand button arranged height must remain compact (<=24, actual={expand.LayoutRect.Height}).");
    }

    [TestMethod]
    public void ExplicitHeightRestoresPreChangeMinHeightFloorOnDesktopAndBeatsTouchFloorOnMobile()
    {
        // Desktop: explicit Height below pre-change MinHeight retains pre-change floor
        using (var scene = new DrawingScene())
        {
            using var styles = AntDesignStyles.Attach(scene);
            Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
            Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

            var spin = new DrawingButtonSpinner { Width = 160, Height = 26, Content = "1" };
            var menu = new DrawingMenu { Width = 180, Mode = DrawingMenuMode.Vertical };
            var item = new DrawingMenuItem { Header = "M", Height = 30 };
            menu.Items.Add(item);
            var seg = new DrawingSegmented { Size = SegmentedSize.Medium, Height = 24, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
            var tb = new DrawingToggleButton { Content = "T", Height = 20 };
            var ts = new DrawingTreeSelect { Width = 160, Height = 26 };

            scene.Content = new DrawingStack { Spacing = 8, Margin = new Thickness(16), Children = { spin, menu, seg, tb, ts } };
            scene.OnLoaded();
            scene.Measure(400, 400);
            scene.Arrange(new Rect(0, 0, 400, 400));

            Assert.AreEqual(32d, spin.LayoutRect.Height, 0.01, "Desktop ButtonSpinner with Height=26 retains MinHeight=32.");
            Assert.AreEqual(40d, item.LayoutRect.Height, 0.01, "Desktop Vertical MenuItem with Height=30 retains MinHeight=40.");
            Assert.AreEqual(28d, FindAll<DrawingSegmentedItem>(seg).First().LayoutRect.Height, 0.01, "Desktop Medium SegmentedItem retains MinHeight=28.");
            Assert.AreEqual(20d, tb.LayoutRect.Height, 0.01, "Desktop ToggleButton explicit Height=20 wins.");
            Assert.AreEqual(26d, ts.LayoutRect.Height, 0.01, "Desktop TreeSelect explicit Height=26 wins.");
        }

        // Touch: explicit Height wins over 44/48 while respecting pre-change floor
        using (var scene = new DrawingScene())
        {
            using var styles = AntDesignStyles.Attach(scene);
            Adaptive.SetPlatform(scene, AdaptivePlatform.IOS);
            Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);

            var spin = new DrawingButtonSpinner { Width = 160, Height = 36, Content = "1" };
            var menu = new DrawingMenu { Width = 180, Mode = DrawingMenuMode.Vertical };
            var item = new DrawingMenuItem { Header = "M", Height = 41 };
            menu.Items.Add(item);
            var seg = new DrawingSegmented { Size = SegmentedSize.Small, Height = 28, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
            var tb = new DrawingToggleButton { Content = "T", Height = 30 };
            var ts = new DrawingTreeSelect { Width = 160, Height = 34 };
            var sl = new DrawingSlider { Width = 160, Height = 34 };

            scene.Content = new DrawingStack { Spacing = 8, Margin = new Thickness(16), Children = { spin, menu, seg, tb, ts, sl } };
            scene.OnLoaded();
            scene.Measure(400, 400);
            scene.Arrange(new Rect(0, 0, 400, 400));

            Assert.AreEqual(36d, spin.LayoutRect.Height, 0.01);
            Assert.AreEqual(41d, item.LayoutRect.Height, 0.01);
            Assert.AreEqual(28d, seg.LayoutRect.Height, 0.01);
            Assert.AreEqual(30d, tb.LayoutRect.Height, 0.01);
            Assert.AreEqual(34d, ts.LayoutRect.Height, 0.01);
            Assert.AreEqual(34d, sl.LayoutRect.Height, 0.01);
        }
    }

    [TestMethod]
    public void DesktopSizesAndHitTargetsRemainUnchangedForAllC440Controls()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

        var tbS = new DrawingToggleButton { Content = "S" }; tbS.StyleClasses.Add("small");
        var tbM = new DrawingToggleButton { Content = "M" };
        var tbL = new DrawingToggleButton { Content = "L" }; tbL.StyleClasses.Add("large");
        var segS = new DrawingSegmented { Size = SegmentedSize.Small, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var segM = new DrawingSegmented { Size = SegmentedSize.Medium, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var segL = new DrawingSegmented { Size = SegmentedSize.Large, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var ts = new DrawingTreeSelect { Width = 180 };
        var cas = new DrawingCascader { Width = 180 };
        var slH = new DrawingSlider { Width = 180 };
        var slV = new DrawingSlider { Orientation = Orientation.Vertical, Height = 100 };
        var spin = new DrawingButtonSpinner { Width = 160, Content = "1" };
        var tagClose = new DrawingTag { Content = "T", IsClosable = true };
        var tagCheck = new DrawingTag { Content = "C", IsCheckable = true };
        var pagDef = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 2 };
        var pagSm = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 2 }; pagSm.StyleClasses.Add("small");
        var menuV = new DrawingMenu { Width = 180, Mode = DrawingMenuMode.Vertical };
        menuV.Items.Add(new DrawingMenuItem { Header = "V" });

        scene.Content = new DrawingStack
        {
            Spacing = 8,
            Margin = new Thickness(16),
            Children = { tbS, tbM, tbL, segS, segM, segL, ts, cas, slH, slV, spin, tagClose, tagCheck, pagDef, pagSm, menuV }
        };
        scene.OnLoaded();
        scene.Measure(600, 1200);
        scene.Arrange(new Rect(0, 0, 600, 1200));

        Assert.AreEqual(24d, tbS.LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, tbM.LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, tbL.LayoutRect.Height, 0.01);
        Assert.AreEqual(24d, segS.LayoutRect.Height, 0.01);
        Assert.AreEqual(20d, FindAll<DrawingSegmentedItem>(segS).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, segM.LayoutRect.Height, 0.01);
        Assert.AreEqual(28d, FindAll<DrawingSegmentedItem>(segM).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, segL.LayoutRect.Height, 0.01);
        Assert.AreEqual(36d, FindAll<DrawingSegmentedItem>(segL).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, ts.LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, cas.LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, slH.LayoutRect.Height, 0.01);
        Assert.AreEqual(32d, slV.LayoutRect.Width, 0.01);
        Assert.AreEqual(32d, spin.LayoutRect.Height, 0.01);
        Assert.AreEqual(22d, spin.TemplateNameScope!.Find<DrawingElement>("PART_Spinner")!.LayoutRect.Width, 0.01);
        Assert.AreEqual(22d, tagClose.LayoutRect.Height, 0.01);
        Assert.AreEqual(12d, MeasureHitBounds(scene, tagClose.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!).Height, 0.5);
        Assert.AreEqual(22d, MeasureHitBounds(scene, tagCheck).Height, 0.5);
        Assert.AreEqual(32d, FindAll<DrawingPaginationPageButton>(pagDef).First().LayoutRect.Width, 0.01);
        Assert.AreEqual(32d, FindAll<DrawingPaginationPageButton>(pagDef).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(24d, FindAll<DrawingPaginationPageButton>(pagSm).First().LayoutRect.Width, 0.01);
        Assert.AreEqual(24d, FindAll<DrawingPaginationPageButton>(pagSm).First().LayoutRect.Height, 0.01);
        Assert.AreEqual(40d, FindAll<DrawingMenuItem>(menuV).First().LayoutRect.Height, 0.01);
    }

    [TestMethod]
    [DataRow(AdaptivePlatform.MacOS, AdaptiveInteraction.Pointer, 52d)]
    [DataRow(AdaptivePlatform.IOS, AdaptiveInteraction.Touch, 36d)]
    [DataRow(AdaptivePlatform.IOS, AdaptiveInteraction.Touch, 54d)]
    [DataRow(AdaptivePlatform.Android, AdaptiveInteraction.Touch, 36d)]
    public void ApplicationStyleMinHeightWinsOnDesktopAndTouch(AdaptivePlatform platform, AdaptiveInteraction interaction, double styleMinHeight)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, interaction);

        using var appStyles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButtonSpinner>(), [new DrawingStyleSetter(DrawingElement.MinHeightProperty, styleMinHeight)]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingSegmentedItem>(), [new DrawingStyleSetter(DrawingElement.MinHeightProperty, styleMinHeight)]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingMenuItem>(), [new DrawingStyleSetter(DrawingElement.MinHeightProperty, styleMinHeight)]),
        ]).AttachScope(scene);

        var spin = new DrawingButtonSpinner { Width = 160, Content = "1" };
        var segS = new DrawingSegmented { Size = SegmentedSize.Small, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var segM = new DrawingSegmented { Size = SegmentedSize.Medium, ItemsSource = new[] { "A", "B" }, SelectedItem = "A" };
        var menuV = new DrawingMenu { Width = 180, Mode = DrawingMenuMode.Vertical };
        var menuItem = new DrawingMenuItem { Header = "V" };
        menuV.Items.Add(menuItem);

        scene.Content = new DrawingStack { Spacing = 8, Margin = new Thickness(16), Children = { spin, segS, segM, menuV } };
        scene.OnLoaded();
        scene.Measure(500, 600);
        scene.Arrange(new Rect(0, 0, 500, 600));

        Assert.AreEqual(styleMinHeight, spin.LayoutRect.Height, 0.01, $"App Style MinHeight={styleMinHeight} must win on DrawingButtonSpinner ({platform}).");
        Assert.AreEqual(styleMinHeight, FindAll<DrawingSegmentedItem>(segS).First().LayoutRect.Height, 0.01, $"App Style MinHeight={styleMinHeight} must win on Small DrawingSegmentedItem ({platform}).");
        Assert.AreEqual(styleMinHeight, FindAll<DrawingSegmentedItem>(segM).First().LayoutRect.Height, 0.01, $"App Style MinHeight={styleMinHeight} must win on Medium DrawingSegmentedItem ({platform}).");
        Assert.AreEqual(styleMinHeight, menuItem.LayoutRect.Height, 0.01, $"App Style MinHeight={styleMinHeight} must win on Vertical DrawingMenuItem ({platform}).");
    }

    [TestMethod]
    public void PaginationPreservesDesktopPagesSpacingAndRestoresAfterLeavingTouch()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);

        var pag = new DrawingPagination { TotalItems = 50, PageSize = 10, CurrentPage = 2 };
        scene.Content = new DrawingStack { Margin = new Thickness(16), Children = { pag } };
        scene.OnLoaded();
        scene.Measure(600, 200);
        scene.Arrange(new Rect(0, 0, 600, 200));

        var pages = pag.TemplateNameScope!.Find<DrawingPaginationPresenter>("PART_Pages")!;
        pages.Spacing = 12d;
        scene.Measure(600, 200);
        scene.Arrange(new Rect(0, 0, 600, 200));
        Assert.AreEqual(12d, pages.Spacing, 0.01, "Desktop pagination must not overwrite PART_Pages.Spacing.");

        Adaptive.SetPlatform(scene, AdaptivePlatform.IOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Touch);
        scene.Measure(600, 200);
        scene.Arrange(new Rect(0, 0, 600, 200));
        Assert.AreEqual(0d, pages.Spacing, 0.01, "Touch pagination sets PART_Pages.Spacing to 0.");

        Adaptive.SetPlatform(scene, AdaptivePlatform.MacOS);
        Adaptive.SetInteraction(scene, AdaptiveInteraction.Pointer);
        scene.Measure(600, 200);
        scene.Arrange(new Rect(0, 0, 600, 200));
        Assert.AreEqual(12d, pages.Spacing, 0.01, "Leaving touch must restore original PART_Pages.Spacing.");
    }
}
