using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawerModalFocusTests
{
    [TestMethod, DataRow(false), DataRow(true)]
    public void StandardScenePopupHonorsFocusOnOpenAndRestoresTheOpener(bool takesFocus)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); using var editor = new DrawingTextBox();
        using var popup = new DrawingPopup { PlacementTarget = anchor, Content = editor,
            TakesFocusFromNativeControl = takesFocus, PresentationMode = DrawingPopupPresentationMode.Scene };
        scene.Children.Add(anchor); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        popup.IsOpen = true;
        Assert.AreSame(takesFocus ? (IDrawingElement)editor : anchor, scene.FocusedElement);
        popup.Close();
        Assert.AreSame(anchor, scene.FocusedElement);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void BindingCloseRestoresFocusAndNestedEscapeClosesOnlyTopLayer(bool modal)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var anchor = new DrawingButton { Content = "Open" };
        using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(anchor); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using DrawingOverlayPopup outer = modal ? new DrawingOverlayMessageBox() : new DrawingDrawer();
        using var innerAnchor = new DrawingButton { Content = "Inner" }; outer.Content = innerAnchor;
        Assert.IsTrue(outer.Show(anchor)); innerAnchor.Focus();
        using var inner = new DrawingOverlayMessageBox { Content = "Nested" };
        Assert.IsTrue(inner.Show(innerAnchor)); Assert.IsTrue(DrawingFocus.IsFocusWithin(inner));
        scene.OnKeyDown(new(Key.Escape) { IsComposing = true }); Assert.IsTrue(inner.IsOpen);
        scene.OnKeyDown(new(Key.Escape, ModifierKeys.Ctrl)); Assert.IsTrue(inner.IsOpen);
        scene.OnKeyDown(new(Key.Escape) { Handled = true }); Assert.IsTrue(inner.IsOpen);
        scene.OnKeyDown(new(Key.Escape));
        Assert.IsFalse(inner.IsOpen); Assert.IsTrue(outer.IsOpen); Assert.AreSame(innerAnchor, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Escape, isRepeat: true)); Assert.IsTrue(outer.IsOpen);
        scene.OnKeyDown(new(Key.Escape)); Assert.IsTrue(outer.IsOpen, "Platforms without repeat metadata still need a release before the next dismissal.");
        scene.OnKeyUp(new(Key.Escape));
        outer.SetValue(DrawingPopup.IsOpenProperty, false); Assert.AreSame(anchor, scene.FocusedElement);
        Assert.IsTrue(outer.Show(anchor)); outer.Close(false); Assert.AreNotSame(anchor, scene.FocusedElement);
    }

    [TestMethod]
    public void FocusedContentOwnsEscapeAndClosingAnUnfocusedOverlayDoesNotStealFocus()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); using var other = new DrawingButton();
        scene.Children.Add(anchor); scene.Children.Add(other); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var body = new DrawingButton(); using var drawer = new DrawingDrawer { Content = body };
        Assert.IsTrue(drawer.Show(anchor)); body.Focus();
        using var handler = DrawingTree.AddHandler(body, DrawingInputRoutedEvents.KeyDown, (_, args) => { if (args.Key.Key == Key.Escape) args.Handled = true; });
        scene.OnKeyDown(new(Key.Escape)); Assert.IsTrue(drawer.IsOpen);
        scene.OnKeyUp(new(Key.Escape)); other.Focus(); drawer.Close(); Assert.AreSame(other, scene.FocusedElement);
        anchor.Focus(); Assert.IsTrue(drawer.Show(anchor)); body.Focus(); anchor.IsEnabled = false;
        drawer.SetValue(DrawingPopup.IsOpenProperty, false); Assert.IsFalse(anchor.IsFocused);
    }

    [TestMethod]
    public void DefaultMotionCloseRestoresOnceAndDoesNotStealNewDialogFocus()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var drawer = new DrawingDrawer { Content = new DrawingButton() };
        Assert.IsTrue(drawer.Show(anchor)); drawer.SetValue(DrawingPopup.IsOpenProperty, false); Assert.AreSame(anchor, scene.FocusedElement);
        using var next = new DrawingOverlayMessageBox(); Assert.IsTrue(next.Show(anchor));
        scene.Animations.Tick(TimeSpan.FromSeconds(1)); Assert.IsTrue(DrawingFocus.IsFocusWithin(next));
    }

    [TestMethod]
    public void TabAfterNestedPopupCloseStaysInsideModal()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var trigger = new DrawingButton(); using var drawer = new DrawingDrawer { Content = trigger };
        Assert.IsTrue(drawer.Show(anchor)); trigger.Focus();
        using var option = new DrawingButton(); using var popup = new DrawingPopup { PlacementTarget = trigger, Content = option };
        popup.IsOpen = true; option.Focus(); scene.OnKeyDown(new(Key.Tab));
        Assert.IsFalse(popup.IsOpen); Assert.IsTrue(drawer.IsOpen); Assert.IsTrue(DrawingFocus.IsFocusWithin(drawer));
    }

    [TestMethod]
    public void ClosingParentClosesAnchoredChildAndReturnsToOriginalTrigger()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var trigger = new DrawingButton(); using var drawer = new DrawingDrawer { Content = trigger };
        Assert.IsTrue(drawer.Show(anchor)); trigger.Focus();
        using var child = new DrawingOverlayMessageBox(); Assert.IsTrue(child.Show(trigger));
        drawer.SetValue(DrawingPopup.IsOpenProperty, false);
        Assert.IsFalse(child.IsOpen); Assert.AreSame(anchor, scene.FocusedElement);
        drawer.Opened += (_, _) => drawer.Close(false);
        drawer.Show(anchor); Assert.IsFalse(drawer.IsOpen); Assert.AreNotSame(anchor, scene.FocusedElement);
    }

    [TestMethod]
    public void FoldedNestedModalKeepsTheDrawersPaneAndRestoresFocusAcrossKeyboardAndMask()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
        using var scene = new DrawingScene { Window = window, NativeContentOrigin = Point.Zero };
        using var styles = AntDesignStyles.Attach(scene);
        var viewport = new Rect(0, 0, 820, 760);
        var full = new WindowEnvironmentSnapshot(viewport, viewport, visibleBounds: viewport);
        var vertical = new WindowLayoutFeature(new Rect(400, 0, 20, 760), WindowDivisionAxis.Vertical, true);
        var horizontal = new WindowLayoutFeature(new Rect(0, 360, 820, 20), WindowDivisionAxis.Horizontal, true, WindowFoldPosture.HalfOpened);
        var page = new DrawingCanvas();
        var opener = new DrawingButton { Width = 100, Height = 42, Content = "Open" };
        var scrolledContent = new DrawingCanvas();
        var openerViewport = new DrawingBorder { Width = 270, Height = 230, ClipToBounds = true, Child = scrolledContent };
        DrawingCanvas.SetLeft(openerViewport, 520); page.Children.Add(openerViewport);
        DrawingCanvas.SetLeft(opener, 30); DrawingCanvas.SetTop(opener, 140); scrolledContent.Children.Add(opener);
        scene.Content = page;
        void Layout(WindowEnvironmentSnapshot snapshot)
        {
            environment.Publish(snapshot);
            scene.Measure(viewport.Width, viewport.Height); scene.Arrange(viewport);
            scene.UpdateLayout(); scene.HitTest(Point.Zero);
        }
        Layout(full.WithLayoutFeatures([vertical]));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); opener.Focus();

        using var trigger = new DrawingButton { Content = "Confirm" };
        using var drawer = new DrawingDrawer { Edge = DrawerEdge.Left, Extent = 270, Content = trigger };
        Assert.IsTrue(drawer.Show(opener));
        Assert.AreEqual(new Rect(420, 0, 270, 760), drawer.LayoutRect);
        var panel = (AntDesignOverlayBorder)drawer.TemplateRoot!;
        var mask = scene.FindPopupBackdrop(drawer)!;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(40));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(75));
        Assert.IsTrue(panel.RenderTransform.OffsetX < 0 && mask.MaskOpacity is > 0 and < 1);
        Assert.IsTrue(DrawingVisualGeometry.GetBounds(scene, panel) is { Left: >= 420 },
            "The moving chrome must remain clipped to the physical pane.");
        Assert.IsFalse(DrawingInputOwnership.IsWithin(scene.HitTest(new Point(402, 28)), drawer));

        using var editor = new DrawingTextBox { Text = "draft" };
        using var modal = new DrawingOverlayMessageBox { IsCentered = true, IsLightDismissEnabled = true, Width = 250, Content = editor };
        trigger.Focus();
        Assert.IsTrue(modal.Show(trigger));
        Assert.IsTrue(modal.LayoutRect is { Left: >= 420, Right: <= 820 });
        scene.Animations.Tick(TimeSpan.FromMilliseconds(350));
        editor.Focus(); editor.SelectionStart = 1; editor.SelectionEnd = 4;
        var keyboard = new Rect(0, 300, 820, 460);
        var withKeyboard = new WindowEnvironmentSnapshot(viewport, viewport, visibleBounds: viewport,
            inputPaneOcclusion: keyboard, isInputPaneVisible: true);
        DrawingCanvas.SetTop(opener, 500);
        Layout(withKeyboard.WithLayoutFeatures([horizontal]));
        Assert.AreEqual(300d, drawer.LayoutRect.Bottom);
        Assert.IsTrue(modal.LayoutRect.Bottom <= 300);
        Layout(withKeyboard);
        Assert.AreEqual(300d, drawer.LayoutRect.Bottom);
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("raf", editor.SelectedText);
        DrawingCanvas.SetTop(opener, 140);
        Layout(full.WithLayoutFeatures([vertical]));
        Assert.IsTrue(modal.LayoutRect is { Left: >= 420, Right: <= 820 });

        scene.OnKeyDown(new KeyEventArgs(Key.Escape)); scene.OnKeyUp(new KeyEventArgs(Key.Escape));
        Assert.IsFalse(modal.IsOpen); Assert.AreSame(trigger, scene.FocusedElement);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(400));
        Assert.IsTrue(modal.Show(trigger));
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 40, Y = 600, Button = MouseButton.Left });
        Assert.IsFalse(modal.IsOpen); Assert.IsTrue(drawer.IsOpen); Assert.AreSame(trigger, scene.FocusedElement);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(400));
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 40, Y = 600, Button = MouseButton.Left });
        Assert.IsFalse(drawer.IsOpen); Assert.AreSame(opener, scene.FocusedElement);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void PopupViewportFollowsSplitAndFloatingKeyboardAndRevealsTheFocusedEditor(bool modal)
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
        using var scene = new DrawingScene { Window = window, AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var viewport = new Rect(0, 0, 820, 760);
        var fold = new WindowLayoutFeature(new Rect(400, 0, 20, 760), WindowDivisionAxis.Vertical, true);
        using var opener = new DrawingButton { Width = 100, Height = 36 };
        var canvas = new DrawingCanvas();
        DrawingCanvas.SetLeft(opener, 620);
        DrawingCanvas.SetTop(opener, 100);
        canvas.Children.Add(opener);
        scene.Content = canvas;
        using var editor = new DrawingTextBox { Text = "Keep this draft" };
        var content = new DrawingStack();
        content.Children.Add(new DrawingBorder { Height = 360 });
        content.Children.Add(editor);
        content.Children.Add(new DrawingBorder { Height = 80 });
        using DrawingOverlayPopup overlay = modal
            ? new DrawingOverlayMessageBox { Content = content, Width = 360 }
            : new DrawingDrawer { Content = content, Edge = DrawerEdge.Right, Extent = 360 };

        void Layout(params Rect[] panes)
        {
            environment.Publish(new WindowEnvironmentSnapshot(viewport, viewport, visibleBounds: viewport,
                isInputPaneVisible: panes.Length != 0).WithLayoutFeatures([fold]).WithInputPaneOcclusions(panes));
            scene.HitTest(Point.Zero);
        }

        Layout();
        scene.Measure(viewport.Width, viewport.Height);
        scene.Arrange(viewport);
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        opener.Focus();
        Assert.IsTrue(overlay.Show(opener));
        editor.Focus();
        editor.SelectionStart = 5;
        editor.SelectionEnd = 9;
        var original = overlay.LayoutRect;
        var scroll = editor.VisualParent;
        while (scroll is not null && scroll is not DrawingScrollViewer) scroll = scroll.VisualParent;
        Assert.IsInstanceOfType<DrawingScrollViewer>(scroll);
        var viewer = (DrawingScrollViewer)scroll!;
        Assert.AreEqual(0d, viewer.VerticalOffset);

        Layout(new Rect(420, 250, 155, 510), new Rect(675, 250, 145, 510));
        Assert.IsTrue(overlay.LayoutRect is { Left: >= 420, Right: <= 820, Bottom: <= 250 });
        Assert.IsGreaterThan(0d, viewer.VerticalOffset);
        var visibleEditor = DrawingVisualGeometry.GetBounds(scene, editor);
        Assert.IsTrue(visibleEditor is { IsEmpty: false, Bottom: <= 250 }, $"Visible editor: {visibleEditor}");
        Assert.AreEqual(editor.LayoutRect.Height, visibleEditor!.Value.Height, 0.1);
        var split = overlay.LayoutRect;

        Layout(new Rect(430, 360, 380, 260));
        Assert.IsTrue(overlay.LayoutRect is { Left: >= 420, Right: <= 820, Bottom: <= 360 });
        Assert.IsGreaterThan(split.Height, overlay.LayoutRect.Height);
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("this", editor.SelectedText);

        var offsetBeforeHide = viewer.VerticalOffset;
        Layout();
        Assert.AreEqual(original, overlay.LayoutRect);
        Assert.IsLessThanOrEqualTo(offsetBeforeHide, viewer.VerticalOffset);
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("this", editor.SelectedText);
        overlay.Close();
        Assert.AreSame(opener, scene.FocusedElement);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void NestedCloseQueryPerformance()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); anchor.Focus();
        using var drawer = new DrawingDrawer { Content = new DrawingButton() };
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++) { Assert.IsTrue(drawer.Show(anchor)); drawer.SetValue(DrawingPopup.IsOpenProperty, false); Assert.AreSame(anchor, scene.FocusedElement); }
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"30 drawer open/binding-close cycles, 800x600 arranged scene, no drawing, motion disabled: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
