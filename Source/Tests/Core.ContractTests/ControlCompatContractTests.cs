using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML control properties and pseudo-classes on self-drawn controls (see the compatibility docs).</summary>
[TestClass]
public class ControlCompatContractTests
{
    private static PointerEventArgs Pointer(PointerPhase phase) => new(phase, PointerDeviceType.Mouse)
        { X = 10, Y = 10, Button = phase is PointerPhase.Pressed or PointerPhase.Released ? MouseButton.Left : MouseButton.None };

    private static (DrawingScene Scene, DrawingStack Root) Scene()
    {
        var scene = new DrawingScene(null);
        var root = new DrawingStack();
        scene.Children.Add(root);
        scene.Arrange(new Rect(0, 0, 400, 300)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        return (scene, root);
    }

    private static DrawingButton Button(DrawingStack root, Action<DrawingButton>? configure = null)
    {
        var button = new DrawingButton { Theme = null, Width = 100, Height = 40 };
        configure?.Invoke(button);
        root.Children.Add(button); button.Arrange(new Rect(0, 0, 100, 40));
        return button;
    }

    [TestMethod]
    public void TagStoresArbitraryData()
    {
        using var button = new DrawingButton { Tag = 42 };
        Assert.AreEqual(42, button.Tag);
        button.Tag = null;
        Assert.IsNull(button.Tag);
    }

    [TestMethod]
    public void ClickModeChoosesPressOrRelease()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var clicks = 0;
            var release = Button(root); release.Click += (_, _) => clicks++;
            release.OnPointerPressed(Pointer(PointerPhase.Pressed));
            Assert.AreEqual(0, clicks, "Release mode waits for the release.");
            Assert.IsTrue(release.IsPressed); Assert.IsTrue(release.GetValue(DrawingButton.IsPressedProperty), "IsPressed is bindable.");
            release.OnPointerReleased(Pointer(PointerPhase.Released));
            Assert.AreEqual(1, clicks);
            Assert.IsFalse(release.GetValue(DrawingButton.IsPressedProperty));

            var pressClicks = 0;
            var press = Button(root, b => b.ClickMode = ClickMode.Press); press.Click += (_, _) => pressClicks++;
            press.OnPointerPressed(Pointer(PointerPhase.Pressed));
            Assert.AreEqual(1, pressClicks, "Press mode clicks on pointer down.");
            press.OnPointerReleased(Pointer(PointerPhase.Released));
            Assert.AreEqual(1, pressClicks, "Press mode does not click again on release.");

            press.Focus();
            press.OnKeyDown(new KeyEventArgs(Key.Space));
            Assert.AreEqual(2, pressClicks, "Space clicks on key down in Press mode.");
            press.OnKeyUp(new KeyEventArgs(Key.Space));
            Assert.AreEqual(2, pressClicks);
        }
    }

    [TestMethod]
    public void IsDefaultAndIsCancelHandleUnhandledEnterAndEscape()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            int ok = 0, cancel = 0;
            var input = new DrawingTextBox { Width = 200, Height = 30 };
            root.Children.Add(input);
            var okButton = Button(root, b => b.IsDefault = true); okButton.Click += (_, _) => ok++;
            var cancelButton = Button(root, b => b.IsCancel = true); cancelButton.Click += (_, _) => cancel++;
            input.Focus();
            scene.OnKeyDown(new KeyEventArgs(Key.Return));
            Assert.AreEqual(1, ok, "Enter not handled by a single-line editor reaches the default button.");
            scene.OnKeyDown(new KeyEventArgs(Key.Escape));
            Assert.AreEqual(1, cancel);

            okButton.IsEnabled = false;
            scene.OnKeyDown(new KeyEventArgs(Key.Return));
            Assert.AreEqual(1, ok, "A disabled default button does not click.");
            okButton.IsEnabled = true; okButton.IsDefault = false;
            scene.OnKeyDown(new KeyEventArgs(Key.Return));
            Assert.AreEqual(1, ok, "Clearing IsDefault unregisters the button.");
            okButton.IsDefault = true; root.Children.Remove(okButton);
            scene.OnKeyDown(new KeyEventArgs(Key.Return));
            Assert.AreEqual(1, ok, "A removed button no longer handles Enter.");
            okButton.Dispose();
        }
    }

    [TestMethod]
    public void TabIndexOrdersSiblingsAndDefaultKeepsTreeOrder()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var a = Button(root); var b = Button(root); var c = Button(root);
            a.Focus();
            scene.OnKeyDown(new KeyEventArgs(Key.Tab));
            Assert.AreSame(b, scene.FocusedElement, "Without TabIndex, Tab follows tree order.");
            a.TabIndex = 3; b.TabIndex = 2; c.TabIndex = 1;
            c.Focus();
            scene.OnKeyDown(new KeyEventArgs(Key.Tab));
            Assert.AreSame(b, scene.FocusedElement, "Lower TabIndex comes first.");
            scene.OnKeyDown(new KeyEventArgs(Key.Tab));
            Assert.AreSame(a, scene.FocusedElement);
        }
    }

    /// <summary>Styles re-match only when StyleChanged fires; property and collection changes must notify,
    /// without an explicit InvalidateVisual, and the live states must then be correct.</summary>
    [TestMethod]
    public void PseudoClassChangesReachTheStyleCascade()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            void Expect(DrawingControl control, Action change, string state, bool present)
            {
                root.Children.Add(control); control.Arrange(new Rect(0, 0, 120, 30));
                var published = new List<IReadOnlyCollection<string>>();
                EventHandler handler = (_, _) => published.Add(control.StyleStates);
                control.StyleChanged += handler;
                try
                {
                    change();
                    Assert.IsTrue(published.Count > 0, $"{control.GetType().Name}: StyleChanged for :{state}");
                    Assert.AreEqual(present, published[^1].Contains(state), $"{control.GetType().Name} :{state}");
                }
                finally { control.StyleChanged -= handler; root.Children.Remove(control); }
            }
            var content = new DrawingContentControl(); Expect(content, () => content.Content = "x", "empty", false);
            var text = new DrawingTextBox(); Expect(text, () => text.Text = "a", "empty", false);
            var items = new DrawingItemsControl(); Expect(items, () => items.ItemsSource = new[] { "one" }, "singleitem", true);
            var source = new ObservableCollection<string>();
            var observed = new DrawingItemsControl { ItemsSource = source }; Expect(observed, () => source.Add("one"), "empty", false);
            var date = new DrawingDatePicker(); Expect(date, () => date.SelectedDate = new DateTime(2026, 11, 3), "hasnodate", false);
            var time = new DrawingTimePicker(); Expect(time, () => time.SelectedTime = TimeSpan.FromHours(9), "hasnotime", false);
            foreach (var control in new IDisposable[] { content, text, items, observed, date, time }) control.Dispose();
        }
    }

    [TestMethod]
    public void ItemVisualsAndPickersExposeStandardPressedSelectedAndFlyoutStates()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            void PressCycle(DrawingControl control, string name)
            {
                root.Children.Add(control); control.Arrange(new Rect(0, 0, 200, 30));
                DrawingInputRoutedEvents.RaisePointer(control, DrawingInputRoutedEvents.PointerPressed, Pointer(PointerPhase.Pressed));
                CollectionAssert.Contains(control.StyleStates.ToList(), "pressed", name + " is :pressed while held.");
                DrawingInputRoutedEvents.RaisePointer(control, DrawingInputRoutedEvents.PointerReleased, Pointer(PointerPhase.Released));
                CollectionAssert.DoesNotContain(control.StyleStates.ToList(), "pressed", name + " releases :pressed.");
                DrawingInputRoutedEvents.RaisePointer(control, DrawingInputRoutedEvents.PointerPressed, Pointer(PointerPhase.Pressed));
                DrawingInputRoutedEvents.RaisePointer(control, DrawingInputRoutedEvents.PointerCancelled, Pointer(PointerPhase.Cancelled));
                CollectionAssert.DoesNotContain(control.StyleStates.ToList(), "pressed", name + ": cancellation clears :pressed.");
                var right = new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 10, Y = 10, Button = MouseButton.Right };
                DrawingInputRoutedEvents.RaisePointer(control, DrawingInputRoutedEvents.PointerPressed, right);
                CollectionAssert.DoesNotContain(control.StyleStates.ToList(), "pressed", name + ": only the primary button presses.");
            }
            PressCycle(new DrawingTreeViewRow { Width = 200, Height = 30 }, "TreeViewRow");
            PressCycle(new DrawingComboBox { Width = 200, Height = 30 }, "ComboBox");
            var picker = new DrawingCalendarDatePicker { Width = 200, Height = 30 };
            PressCycle(picker, "CalendarDatePicker");

            picker.IsDropDownOpen = true;
            CollectionAssert.Contains(picker.StyleStates.ToList(), "flyout-open", "CalendarDatePicker :flyout-open follows the drop-down.");
            CollectionAssert.Contains(picker.StyleStates.ToList(), "dropdown-open");
            picker.IsDropDownOpen = false;
            CollectionAssert.DoesNotContain(picker.StyleStates.ToList(), "flyout-open");

            var header = new DrawingTabHeader { Width = 80, Height = 30 };
            root.Children.Add(header);
            CollectionAssert.DoesNotContain(header.StyleStates.ToList(), "selected");
            header.IsChecked = true;
            CollectionAssert.Contains(header.StyleStates.ToList(), "selected", "A tab header's :selected mirrors :checked.");
            CollectionAssert.Contains(header.StyleStates.ToList(), "checked");
        }
    }

    [TestMethod]
    public void TextBoxIsInTouchModeWhileTheCurrentInteractionIsTouch()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var box = new DrawingTextBox { Width = 200, Height = 32, Text = "touch me" };
            root.Children.Add(box); box.Arrange(new Rect(0, 0, 200, 32));
            var touch = new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 20, Y = 10, PointerId = 7 };
            DrawingInputRoutedEvents.RaisePointer(box, DrawingInputRoutedEvents.PointerPressed, touch);
            CollectionAssert.Contains(box.StyleStates.ToList(), "touch-mode", "A touch press puts the editor in touch mode.");
            DrawingInputRoutedEvents.RaisePointer(box, DrawingInputRoutedEvents.PointerReleased, new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Touch) { X = 20, Y = 10, PointerId = 7 });
            DrawingInputRoutedEvents.RaisePointer(box, DrawingInputRoutedEvents.PointerPressed, Pointer(PointerPhase.Pressed));
            CollectionAssert.DoesNotContain(box.StyleStates.ToList(), "touch-mode", "A mouse press leaves touch mode.");
        }
    }

    [TestMethod]
    public void ListBoxItemIsPressedUntilReleaseOrCancel()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var item = new DrawingListBoxItem { Width = 200, Height = 30 };
            root.Children.Add(item); item.Arrange(new Rect(0, 0, 200, 30));
            var notified = 0; item.StyleChanged += (_, _) => notified++;
            DrawingInputRoutedEvents.RaisePointer(item, DrawingInputRoutedEvents.PointerPressed, Pointer(PointerPhase.Pressed));
            CollectionAssert.Contains(item.StyleStates.ToList(), "pressed");
            Assert.IsTrue(notified > 0);
            DrawingInputRoutedEvents.RaisePointer(item, DrawingInputRoutedEvents.PointerReleased, Pointer(PointerPhase.Released));
            CollectionAssert.DoesNotContain(item.StyleStates.ToList(), "pressed");
            DrawingInputRoutedEvents.RaisePointer(item, DrawingInputRoutedEvents.PointerPressed, Pointer(PointerPhase.Pressed));
            DrawingInputRoutedEvents.RaisePointer(item, DrawingInputRoutedEvents.PointerCancelled, Pointer(PointerPhase.Cancelled));
            CollectionAssert.DoesNotContain(item.StyleStates.ToList(), "pressed", "Cancellation clears :pressed.");
            var right = new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 10, Y = 10, Button = MouseButton.Right };
            DrawingInputRoutedEvents.RaisePointer(item, DrawingInputRoutedEvents.PointerPressed, right);
            CollectionAssert.DoesNotContain(item.StyleStates.ToList(), "pressed", "Only the primary button presses.");
        }
    }

    [TestMethod]
    public void ExpanderDirectionAndMenuItemKindPseudoClassesFollowProperties()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var expander = new DrawingExpander();
            root.Children.Add(expander);
            CollectionAssert.Contains(expander.StyleStates.ToList(), "down");
            var notified = 0; expander.StyleChanged += (_, _) => notified++;
            expander.ExpandDirection = ExpandDirection.Left;
            Assert.IsTrue(notified > 0, "ExpandDirection re-matches styles.");
            CollectionAssert.Contains(expander.StyleStates.ToList(), "left");
            CollectionAssert.DoesNotContain(expander.StyleStates.ToList(), "down");

            var item = new DrawingMenuItem { Header = "Item" };
            root.Children.Add(item);
            CollectionAssert.DoesNotContain(item.StyleStates.ToList(), "icon");
            notified = 0; item.StyleChanged += (_, _) => notified++;
            item.Icon = "★"; item.ToggleType = MenuItemToggleType.Radio;
            Assert.IsTrue(notified >= 2);
            CollectionAssert.Contains(item.StyleStates.ToList(), "icon");
            CollectionAssert.Contains(item.StyleStates.ToList(), "radio");
            item.ToggleType = MenuItemToggleType.CheckBox;
            CollectionAssert.Contains(item.StyleStates.ToList(), "toggle");
            CollectionAssert.DoesNotContain(item.StyleStates.ToList(), "radio");
        }
    }

    [TestMethod]
    public void StandardPseudoClassesArePublished()
    {
        var (scene, root) = Scene();
        using (scene)
        {
            var button = Button(root);
            button.Focus();
            CollectionAssert.Contains(button.StyleStates.ToList(), "focus");
            CollectionAssert.Contains(button.StyleStates.ToList(), "focused", "The Mxui name is kept.");

            using var content = new DrawingContentControl();
            CollectionAssert.Contains(content.StyleStates.ToList(), "empty");
            content.Content = "x"; content.InvalidateVisual();
            CollectionAssert.DoesNotContain(content.StyleStates.ToList(), "empty");

            using var text = new DrawingTextBox();
            CollectionAssert.Contains(text.StyleStates.ToList(), "empty");
            text.Text = "a";
            CollectionAssert.DoesNotContain(text.StyleStates.ToList(), "empty");

            using var items = new DrawingItemsControl { ItemsSource = new ObservableCollection<string>() };
            CollectionAssert.Contains(items.StyleStates.ToList(), "empty");
            items.ItemsSource = new[] { "one" };
            CollectionAssert.Contains(items.StyleStates.ToList(), "singleitem");
            items.ItemsSource = new[] { "one", "two" };
            CollectionAssert.DoesNotContain(items.StyleStates.ToList(), "singleitem");

            using var date = new DrawingDatePicker();
            CollectionAssert.Contains(date.StyleStates.ToList(), "hasnodate");
            date.SelectedDate = new DateTime(2026, 11, 3);
            CollectionAssert.DoesNotContain(date.StyleStates.ToList(), "hasnodate");
            using var time = new DrawingTimePicker();
            CollectionAssert.Contains(time.StyleStates.ToList(), "hasnotime");

            using var combo = new DrawingComboBox { ItemsSource = new[] { "a", "b" } };
            root.Children.Add(combo); combo.Arrange(new Rect(0, 0, 120, 30));
            combo.IsDropDownOpen = true;
            CollectionAssert.Contains(combo.StyleStates.ToList(), "dropdownopen");
            CollectionAssert.Contains(combo.StyleStates.ToList(), "dropdown-open", "The Mxui name is kept.");
            combo.IsDropDownOpen = false;
            root.Children.Remove(combo);

            var flyout = new DrawingFlyout { Content = new DrawingButton { Theme = null, Height = 20 } };
            button.Flyout = flyout;
            CollectionAssert.DoesNotContain(button.StyleStates.ToList(), "flyout-open");
            flyout.ShowAt(button);
            CollectionAssert.Contains(button.StyleStates.ToList(), "flyout-open");
            flyout.Close(false);
            CollectionAssert.DoesNotContain(button.StyleStates.ToList(), "flyout-open");
        }
    }
}
