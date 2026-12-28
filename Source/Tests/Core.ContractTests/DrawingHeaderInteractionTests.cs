using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingHeaderInteractionTests
{
    [TestMethod]
    public void PassiveButtonContentKeepsCaptureAndTheButtonActivatesAcrossDecorations()
    {
        using var scene = new DrawingScene(null);
        DrawingTextBlock? label = null;
        using var button = new DrawingButton { Theme = null, Template = new DrawingControlTemplate(_ =>
            new DrawingBorder { Padding = new Thickness(20), Child = label = new DrawingTextBlock { Width = 70, Height = 20, Text = "header" } }) };
        scene.Children.Add(button); Layout(scene, button, 180, 70);
        var clicks = 0;
        var presses = 0;
        button.Click += (_, _) => clicks++;
        button.PointerPressed += (_, _) => presses++;
        var text = Center(label!);
        Assert.AreSame(label, scene.HitTest(text), "Physical hit testing still describes the actual visual.");
        Press(scene, text);
        Assert.AreSame(label, scene.CapturedElement, "Implicit capture stays on the deepest input hit.");
        Assert.AreEqual(1, presses, "The button receives its default press exactly once.");
        Release(scene, new Point(4, 4));
        Assert.AreEqual(1, clicks, "Moving from text to padding inside the same button must still activate once.");
        Press(scene, new Point(4, 4)); Release(scene, text); Assert.AreEqual(2, clicks);
        Press(scene, text); Release(scene, new Point(250, 150)); Assert.AreEqual(2, clicks);
        Assert.AreEqual(0, scene.CaptureCount);
    }

    [TestMethod]
    public void NestedButtonsAndEditorsKeepIndependentInputAndClippedReleaseCancels()
    {
        using var scene = new DrawingScene(null);
        DrawingButton? nested = null; DrawingTextBox? editor = null;
        using var outer = new DrawingButton { Theme = null, Template = new DrawingControlTemplate(_ =>
        {
            var stack = new DrawingStack { Orientation = Orientation.Horizontal };
            stack.Children.Add(nested = new DrawingButton { Content = "action", Width = 60, Height = 40, Theme = null });
            stack.Children.Add(editor = new DrawingTextBox { Text = "edit", Width = 80, Height = 40, Theme = null });
            return stack;
        }) };
        scene.Children.Add(outer); Layout(scene, outer, 180, 50);
        var outerClicks = 0; var nestedClicks = 0;
        outer.Click += (_, _) => outerClicks++; nested!.Click += (_, _) => nestedClicks++;
        Click(scene, Center(nested)); Assert.AreEqual(1, nestedClicks); Assert.AreEqual(0, outerClicks);
        Press(scene, Center(editor!)); Assert.AreSame(editor, scene.CapturedElement);
        scene.OnPointerCancelled(); Assert.AreEqual(0, outerClicks);
        outer.ClipToBounds = true;
        Press(scene, Center(nested)); Release(scene, new Point(220, 20)); Assert.AreEqual(1, nestedClicks);
        Assert.AreEqual(0, scene.CaptureCount);
    }

    [TestMethod]
    public void DefaultExpanderHeaderTextPaddingAndMarkerToggleExactlyOnce()
    {
        using var scene = new DrawingScene(null);
        using var expander = new DrawingExpander { Header = "title", Content = "body" };
        scene.Children.Add(expander); using var styles = AntDesignStyles.Attach(scene);
        Layout(scene, expander, 300, 200);
        var header = expander.TemplateNameScope!.Get<DrawingBorder>("PART_Header");
        var marker = expander.TemplateNameScope.Get<IDrawingElement>("PART_ExpandIcon");
        var expanded = 0; var collapsed = 0;
        expander.Expanded += (_, _) => expanded++; expander.Collapsed += (_, _) => collapsed++;
        // Hit actual header padding, not the rounded outline's clipped corner.
        var headerCenter = Center(header);
        var padding = new Point(headerCenter.X - header.LayoutRect.Width / 2 + header.Padding.Left / 2, headerCenter.Y);
        Assert.IsTrue(DrawingVisualGeometry.ContainsPoint(scene, header, padding));
        Assert.IsTrue(DrawingInputOwnership.IsWithin(scene.HitTest(padding), expander));
        Click(scene, padding); Assert.IsTrue(expander.IsExpanded);
        Click(scene, Center(marker)); Assert.IsFalse(expander.IsExpanded);
        Click(scene, Center(header)); Assert.IsTrue(expander.IsExpanded);
        Assert.AreEqual(2, expanded); Assert.AreEqual(1, collapsed);
        expander.IsExpanded = false;
        Assert.IsTrue(expander.Focus());
        scene.OnKeyDown(new KeyEventArgs(Key.Space)); scene.OnKeyUp(new KeyEventArgs(Key.Space));
        Assert.IsTrue(expander.IsExpanded);
        expander.IsEnabled = false; Click(scene, padding); Assert.IsTrue(expander.IsExpanded);
    }

    [TestMethod]
    [DataRow(DisclosureTrigger.Header)]
    [DataRow(DisclosureTrigger.Icon)]
    public void CustomExpanderHeaderFallbackHonorsAncestorInputGates(DisclosureTrigger trigger)
    {
        using var scene = new DrawingScene(null);
        DrawingGrid? wrapper = null;
        DrawingBorder? header = null, icon = null;
        using var expander = new DrawingExpander { Theme = null, Trigger = trigger,
            Template = new DrawingControlTemplate(_ =>
            {
                icon = new DrawingBorder { Width = 20, Height = 20, IsEnabled = true };
                header = new DrawingBorder { Padding = new Thickness(20), Child = icon, IsEnabled = true };
                wrapper = new DrawingGrid(); wrapper.Children.Add(header);
                return wrapper;
            }, context =>
            {
                context.RegisterName("PART_Header", header!);
                context.RegisterName("PART_ExpandIcon", icon!);
            }) };
        scene.Children.Add(expander); Layout(scene, expander, 300, 80);
        var point = Center(trigger == DisclosureTrigger.Icon ? icon! : header!);
        Assert.AreSame(expander, scene.HitTest(point), "Empty passive parts use the owner-hit fallback.");
        Click(scene, point); Assert.IsTrue(expander.IsExpanded);
        expander.IsExpanded = false;

        wrapper!.IsHitTestVisible = false;
        Assert.AreSame(expander, scene.HitTest(point));
        Click(scene, point); Assert.IsFalse(expander.IsExpanded, "An inert template ancestor blocks fallback interaction.");
        wrapper.IsHitTestVisible = true;
        wrapper.IsEnabled = false;
        Click(scene, point); Assert.IsFalse(expander.IsExpanded, "A locally enabled part cannot bypass its disabled ancestor.");
        wrapper.IsEnabled = true;
        wrapper.IsVisible = false;
        Click(scene, point); Assert.IsFalse(expander.IsExpanded, "Retained geometry under a hidden ancestor is not interactive.");

        wrapper.IsVisible = true; Layout(scene, expander, 300, 80);
        Click(scene, point); Assert.IsTrue(expander.IsExpanded, "Restoring the ancestor restores header interaction.");
    }

    [TestMethod]
    public void CustomHeaderToggleBindsExpansionWithoutParentDoubleToggleAndIsRetiredWithTemplate()
    {
        using var scene = new DrawingScene(null);
        DrawingToggleButton? toggle = null;
        using var expander = new DrawingExpander { Header = "custom", Content = "body",
            HeaderTemplate = new DrawingDataTemplate(_ =>
            {
                toggle = new DrawingToggleButton { Content = "custom toggle", Width = 160, Height = 40 };
                toggle.SetBinding(DrawingToggleButton.IsCheckedProperty, new DrawingSourceBinding(
                    DrawingSourceReference.Ancestor<DrawingExpander>(1, DrawingAncestorTree.Visual),
                    source => ((DrawingExpander)source).IsExpanded, nameof(DrawingExpander.IsExpanded),
                    new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay),
                    (source, value) => ((DrawingExpander)source).IsExpanded = value is true));
                return toggle;
            }) };
        scene.Children.Add(expander); using var styles = AntDesignStyles.Attach(scene);
        Layout(scene, expander, 300, 200);
        var changes = 0; expander.Expanded += (_, _) => changes++; expander.Collapsed += (_, _) => changes++;
        Click(scene, Center(toggle!)); Assert.IsTrue(expander.IsExpanded); Assert.AreEqual(1, changes);
        Click(scene, Center(toggle!)); Assert.IsFalse(expander.IsExpanded); Assert.AreEqual(2, changes);
        expander.IsExpanded = true; Assert.AreEqual(true, toggle!.IsChecked);
        var retired = toggle; expander.HeaderTemplate = null;
        Assert.IsTrue(retired.IsDisposed);
        retired.OnClick(); Assert.IsTrue(expander.IsExpanded);
    }

    [TestMethod]
    public void HeaderElementsKeepTheirExpanderLogicalOwnerAcrossTemplateReplacement()
    {
        using var scene = new DrawingScene(null);
        using var header = new DrawingTextBlock { Text = "borrowed title", Width = 100, Height = 24 };
        using var content = new DrawingTextBox { Text = "borrowed body" };
        using var expander = new DrawingExpander { Header = header, Content = content, IsExpanded = true };
        scene.Children.Add(expander); using var styles = AntDesignStyles.Attach(scene);
        Layout(scene, expander, 300, 200);
        Assert.AreSame(expander, header.LogicalParent); Assert.IsNotNull(header.VisualParent);
        var original = expander.Template; expander.Template = null;
        Assert.IsFalse(header.IsDisposed); Assert.IsNull(header.VisualParent);
        expander.Template = original; Layout(scene, expander, 300, 200);
        Assert.AreSame(expander, header.LogicalParent); Assert.IsNotNull(header.VisualParent);
        Click(scene, Center(header)); Assert.IsFalse(expander.IsExpanded);
        expander.Dispose(); Assert.IsFalse(header.IsDisposed); Assert.IsFalse(content.IsDisposed);
        Assert.IsNull(header.VisualParent); Assert.IsNull(content.VisualParent);
    }

    [TestMethod]
    public void TabHeaderTemplatePrecedenceRefreshAndTextClicksSelectWithoutClosing()
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingTabItem { Header = "first", Content = "page one" };
        using var second = new DrawingTabItem { Header = "second", Content = "page two",
            HeaderTemplate = new DrawingDataTemplate(data => Label($"item:{data}")) };
        var source = new ObservableCollection<DrawingTabItem> { first, second };
        using var tabs = new DrawingTabControl { IsTabCloseEnabled = true,
            ItemsSource = source,
            ItemTemplate = new DrawingDataTemplate(_ => Label("whole item")),
            HeaderTemplate = new DrawingDataTemplate(data => Label($"shared:{data}")) };
        scene.Children.Add(tabs);
        using var styles = AntDesignStyles.Attach(scene); Layout(scene, tabs, 420, 150);
        var strip = tabs.TemplateNameScope!.Find<DrawingTabStripPresenter>("PART_TabStrip")!;
        var headers = strip.Children.OfType<DrawingTabHeader>().ToArray();
        var firstLabel = Visuals(headers[0]).OfType<DrawingTextBlock>().Single(label => label.Text == "shared:first");
        var secondLabel = Visuals(headers[1]).OfType<DrawingTextBlock>().Single(label => label.Text == "item:second");
        var selection = 0; tabs.SelectionChanged += (_, _) => selection++;
        Click(scene, Center(secondLabel)); Assert.AreEqual(1, tabs.SelectedIndex); Assert.AreEqual("page two", tabs.SelectedContent);
        Assert.AreEqual(1, selection); Assert.AreEqual(2, source.Count);
        Click(scene, Center(firstLabel)); Assert.AreEqual(0, tabs.SelectedIndex);
        tabs.HeaderTemplate = new DrawingDataTemplate(data => Label($"changed:{data}"));
        Layout(scene, tabs, 420, 150);
        Assert.AreSame(headers[0], strip.Children[0]); Assert.AreSame(headers[1], strip.Children[1]);
        Assert.IsTrue(firstLabel.IsDisposed);
        Assert.IsTrue(Visuals(headers[0]).OfType<DrawingTextBlock>().Any(label => label.Text == "changed:first"));
        Assert.IsTrue(Visuals(headers[1]).OfType<DrawingTextBlock>().Any(label => label.Text == "item:second"));
        var close = headers[1].TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        Click(scene, Center(close)); Assert.AreEqual(1, source.Count); Assert.AreSame(first, tabs.SelectedItem);
        Assert.IsFalse(second.IsDisposed);
    }

    private static DrawingTextBlock Label(string text) => new() { Text = text, Width = 85, Height = 20 };
    private static IEnumerable<IDrawingElement> Visuals(IDrawingElement root)
    {
        yield return root;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var node in Visuals(child)) yield return node;
    }
    private static void Layout(DrawingScene scene, DrawingElement control, double width, double height)
    {
        scene.Measure(600, 400); scene.Arrange(new Rect(0, 0, 600, 400));
        control.Measure(width, height); control.Arrange(new Rect(0, 0, width, height)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
    }
    private static Point Center(IDrawingElement element)
    {
        var x = element.LayoutRect.Width / 2; var y = element.LayoutRect.Height / 2;
        for (var current = element; current.VisualParent is not null; current = current.VisualParent)
        { x += current.LayoutRect.X; y += current.LayoutRect.Y; }
        return new Point(x, y);
    }
    private static void Press(DrawingScene scene, Point point) => scene.OnPointerPressed(Pointer(PointerPhase.Pressed, point));
    private static void Release(DrawingScene scene, Point point) => scene.OnPointerReleased(Pointer(PointerPhase.Released, point));
    private static void Click(DrawingScene scene, Point point) { Press(scene, point); Release(scene, point); }
    private static PointerEventArgs Pointer(PointerPhase phase, Point point)
        => new(phase, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, Button = MouseButton.Left, PointerId = 1 };
}
