using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingListTouchSelectionTests
{
    [TestMethod]
    public void TouchPanScrollsWithoutChangingTheSelectedItem()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var list = new DrawingListBox
        {
            Height = 280, ItemExtent = 40,
            ItemsSource = Enumerable.Range(1, 2000).Select(i => $"Item {i}").ToArray()
        };
        scene.Children.Add(list);
        scene.Measure(600, 420);
        scene.Arrange(new Rect(0, 0, 600, 420));
        list.Measure(600, 280);
        list.Arrange(new Rect(0, 0, 600, 280));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        scene.UpdateLayout();
        list.SelectedIndex = 1999;
        list.ScrollIntoView(1999);
        scene.UpdateLayout();
        var viewport = (DrawingScrollViewer)list.Scroll!;
        var initialOffset = viewport.VerticalOffset;

        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch)
            { X = 50, Y = 68, PointerId = 1, Timestamp = 0 });
        var indexOnPress = list.SelectedIndex;
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch)
            { X = 50, Y = 198, PointerId = 1, Timestamp = 1000 });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch)
            { X = 50, Y = 198, PointerId = 1, Timestamp = 2000 });
        scene.UpdateLayout();

        Assert.IsLessThan(initialOffset, viewport.VerticalOffset,
            $"The gesture should scroll toward earlier rows. Selection on press was {indexOnPress}.");
        Assert.AreEqual(1999, list.SelectedIndex, $"Press selected {indexOnPress} before the pan.");
        Assert.AreEqual(1999, indexOnPress);
    }


    [TestMethod]
    [DataRow(PointerDeviceType.Touch)]
    [DataRow(PointerDeviceType.Pen)]
    public void ShortContactSelectsOnlyWhenReleased(PointerDeviceType device)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var list = CreateList();
        Mount(scene, list);
        var second = FindPoint<DrawingListBoxItem>(scene, row => row.ItemIndex == 1);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, second, 10, device));
        Assert.AreEqual(0, list.SelectedIndex);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, second, 30, device));
        Assert.AreEqual(1, list.SelectedIndex);
    }

    [TestMethod]
    public void LongPressAndTravelBackToStartDoNotSelect()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var list = CreateList();
        Mount(scene, list);
        var second = FindPoint<DrawingListBoxItem>(scene, row => row.ItemIndex == 1);

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, second, 0));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, second, 650));
        Assert.AreEqual(0, list.SelectedIndex);

        // A gesture past the threshold at a scroll extent can return to its start
        // without ever moving the viewport. It still is not a selection tap.
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, second, 700));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, new Point(second.X, second.Y + 8), 710));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, second, 715));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, second, 720));
        Assert.AreEqual(0, list.SelectedIndex);

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, second, 750));
        scene.OnPointerCancelled(Pointer(PointerPhase.Cancelled, second, 760));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, second, 770));
        Assert.AreEqual(0, list.SelectedIndex);
    }

    [TestMethod]
    public void FirstTapDuringInertiaOnlyStopsItAndNextTapSelects()
    {
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var list = CreateList();
        Mount(scene, list);
        var viewport = (DrawingScrollViewer)list.Scroll!;
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, new Point(50, 130), 100));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, new Point(50, 55), 120));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, new Point(50, 55), 125));
        Assert.IsTrue(viewport.IsInertiaActive);
        Assert.AreEqual(0, list.SelectedIndex);

        var third = FindPoint<DrawingListBoxItem>(scene, row => row.ItemIndex == 2);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, third, 145));
        Assert.IsFalse(viewport.IsInertiaActive);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, third, 155));
        Assert.AreEqual(0, list.SelectedIndex);

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, third, 170));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, third, 190));
        Assert.AreEqual(2, list.SelectedIndex);
    }

    [TestMethod]
    public void MouseSelectsOnPressWithControlToggleAndShiftRange()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var list = CreateList();
        list.SelectionMode = SelectionMode.Multiple;
        Mount(scene, list);
        MousePress(2, ModifierKeys.Shift, [0, 1, 2]);
        MousePress(1, ModifierKeys.Ctrl, [0, 2]);

        void MousePress(int index, ModifierKeys modifiers, int[] selected)
        {
            var point = FindPoint<DrawingListBoxItem>(scene, row => row.ItemIndex == index);
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, point, 10, PointerDeviceType.Mouse, modifiers));
            CollectionAssert.AreEqual(selected, list.SelectedIndexes.ToArray());
            scene.OnPointerReleased(Pointer(PointerPhase.Released, point, 20, PointerDeviceType.Mouse, modifiers));
        }
    }

    [TestMethod]
    public void ContactOnNestedButtonAndTextBoxDoesNotSelectTheRow()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var list = CreateList();
        var clicks = 0;
        list.ItemTemplate = new DrawingDataTemplate(item =>
        {
            if (Equals(item, "Item 1"))
            {
                var button = new DrawingButton { Content = "Action" };
                button.Click += (_, _) => clicks++;
                return button;
            }
            return new DrawingTextBox { Text = "Edit" };
        });
        Mount(scene, list);
        Tap(FindPoint<DrawingButton>(scene, button => Equals(button.Content, "Action")));
        Assert.AreEqual(1, clicks);
        Assert.AreEqual(0, list.SelectedIndex);

        Tap(FindPoint<DrawingTextBox>(scene, editor => editor.Text == "Edit"));
        Assert.IsInstanceOfType<DrawingTextBox>(scene.FocusedElement);
        Assert.AreEqual(0, list.SelectedIndex);

        void Tap(Point point)
        {
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, point, 10));
            scene.OnPointerReleased(Pointer(PointerPhase.Released, point, 20));
        }
    }

    [TestMethod]
    public void ComboBoxContactPanKeepsPopupOpenAndTapCommitsTheNewRow()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var combo = new DrawingComboBox
        {
            ItemsSource = Enumerable.Range(0, 40).Select(i => $"Item {i}").ToArray(),
            SelectedIndex = 0, MaxDropDownHeight = 160, Height = 36
        };
        Mount(scene, combo);
        combo.IsDropDownOpen = true;
        scene.UpdateLayout();
        Assert.IsTrue(combo.DropDownPopup.IsOpen);
        var second = FindPoint<DrawingListBoxItem>(scene, row => row.ItemIndex == 1);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, second, 0));
        Assert.AreEqual(0, combo.SelectedIndex);
        var moved = new Point(second.X, second.Y - 38);
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, moved, 250));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, moved, 500));
        scene.UpdateLayout();
        Assert.AreEqual(0, combo.SelectedIndex);
        Assert.IsTrue(combo.DropDownPopup.IsOpen);

        var third = FindPoint<DrawingListBoxItem>(scene, row => row.ItemIndex == 2);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, third, 700));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, third, 730));
        Assert.AreEqual(2, combo.SelectedIndex);
        Assert.IsFalse(combo.DropDownPopup.IsOpen);
    }

    [TestMethod]
    public void TreeViewAndTreeSelectActivateOnlyOnContactRelease()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var tree = new DrawingTreeView { Height = 180 };
        var first = new DrawingTreeViewItem { Header = "First" };
        var second = new DrawingTreeViewItem { Header = "Second" };
        tree.Items.Add(first);
        tree.Items.Add(second);
        tree.SelectedItem = first;
        Mount(scene, tree);
        var row = FindPoint<DrawingTreeViewRow>(scene, candidate => ReferenceEquals(candidate.Row?.Item, second));
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, row, 10, PointerDeviceType.Pen));
        Assert.AreSame(first, tree.SelectedItem);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, row, 20, PointerDeviceType.Pen));
        Assert.AreSame(second, tree.SelectedItem);

        scene.Children.Remove(tree);
        using var select = new DrawingTreeSelect { Height = 36, ItemsSource = new[] { "First", "Second" } };
        scene.Children.Add(select);
        select.Measure(600, 36);
        select.Arrange(new Rect(0, 0, 600, 36));
        scene.UpdateLayout();
        select.SelectedItem = "First";
        select.IsDropDownOpen = true;
        scene.UpdateLayout();
        row = FindPoint<DrawingTreeViewRow>(scene, candidate => Equals(candidate.Row?.Item, "Second"));
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, row, 30));
        Assert.AreEqual("First", select.SelectedItem);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, row, 40));
        Assert.AreEqual("Second", select.SelectedItem);
        Assert.IsFalse(select.IsDropDownOpen);
    }

    private static DrawingListBox CreateList()
        => new()
        {
            ItemsSource = Enumerable.Range(0, 40).Select(i => $"Item {i}").ToArray(),
            Height = 200, ItemExtent = 40, SelectedIndex = 0
        };

    private static void Mount(DrawingScene scene, IDrawingElement element)
    {
        scene.Children.Add(element);
        scene.Measure(600, 420);
        scene.Arrange(new Rect(0, 0, 600, 420));
        element.Measure(600, 420);
        element.Arrange(new Rect(0, 0, 600, element.DesiredSize.Height));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        scene.UpdateLayout();
    }

    private static Point FindPoint<T>(DrawingScene scene, Func<T, bool> matches) where T : IDrawingElement
    {
        // Use an actual hit rather than the center of a potentially clipped virtual row.
        foreach (var x in new[] { 50, 20, 90 })
        for (var y = 4; y < 420; y += 4)
        {
            var point = new Point(x, y);
            for (var node = scene.HitTest(point); node is not null; node = node.VisualParent)
                if (node is T element && matches(element))
                {
                    if (DrawingVisualGeometry.GetBounds(scene, element) is { } bounds)
                    {
                        var middle = new Point(point.X, bounds.Y + bounds.Height / 2);
                        for (var check = scene.HitTest(middle); check is not null; check = check.VisualParent)
                            if (ReferenceEquals(check, element)) return middle;
                    }
                    return point;
                }
        }
        throw new AssertFailedException($"No visible hit for {typeof(T).Name}.");
    }

    private static PointerEventArgs Pointer(PointerPhase phase, Point point, double timestamp,
        PointerDeviceType device = PointerDeviceType.Touch, ModifierKeys modifiers = ModifierKeys.None)
        => new(phase, device)
        {
            X = point.X, Y = point.Y, PointerId = 1, Timestamp = timestamp, Modifiers = modifiers,
            Button = device == PointerDeviceType.Mouse ? MouseButton.Left : MouseButton.None
        };
}
