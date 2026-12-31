using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextMenuTests
{
    [TestMethod]
    public void MenuLookupIsLazyAndSelectionEndIsInclusive()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "abcdefghij", Height = 60 };
        Mount(scene, editor);
        Assert.IsNull(editor.ContextMenuTemplate);
        var point = new Point(40, 30);
        editor.PrepareContextMenu(point);
        int end = editor.CaretIndex;
        Assert.IsTrue(end > 0);
        editor.Selection = new(0, end);
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(editor.Bounds.X + point.X, editor.Bounds.Y + point.Y)));
        Assert.AreEqual(end, editor.Selection.Length);
    }

    [TestMethod]
    [DataRow("button")]
    [DataRow("blank")]
    [DataRow("escape")]
    [DataRow("deactivate")]
    public void ClosingMenuRespectsEditorFocus(string path)
    {
        var row = new DrawingDataGridContractTests.Row { Name = "old" };
        using var mounted = new DrawingDataGridContractTests.Mounted(new[] { row }, 1);
        using var number = new DrawingNumericUpDown { Value = 2 };
        using var button = new DrawingButton { Content = "Next" };
        var scene = mounted.Scene;
        using var canvas = PlaceEditors(number, button);
        scene.Children.Remove(mounted.Grid);
        canvas.Children.Add(mounted.Grid);
        Mount(scene, canvas);

        int clicks = 0;
        button.Click += (_, _) => clicks++;

        void Dismiss(DrawingTextBox editor)
        {
            var menu = Open(scene, editor);
            if (path == "escape")
            {
                scene.OnKeyDown(new(Key.Escape));
                scene.OnKeyUp(new(Key.Escape));
                Assert.AreSame(editor, scene.FocusedElement);
            }
            else if (path == "deactivate") scene.OnLostFocus(EventArgs.Empty);
            else
            {
                ClickAt(scene, path == "button" ? 550 : 670);
                Assert.AreEqual(0, clicks);
                Assert.AreSame(editor, scene.FocusedElement);
            }
            Assert.IsFalse(menu.IsOpen);
        }

        mounted.Grid.SelectedIndex = 0;
        Assert.IsTrue(mounted.Grid.BeginEdit());
        var cell = (DrawingTextBox)mounted.Part.FindCell(0, 0)!.Content!;
        cell.Text = "new";
        Dismiss(cell);
        Assert.IsTrue(mounted.Grid.IsEditing);
        Assert.AreEqual("old", row.Name);
        if (path is "button" or "blank")
        {
            scene.OnTextInput(new("X"));
            Assert.AreEqual("X", cell.Text);
            Assert.IsTrue(mounted.Grid.IsEditing);
        }
        if (path == "deactivate") scene.OnGotFocus(EventArgs.Empty);
        var input = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        input.Focus();
        input.Text = "007";
        Dismiss(input);
        Assert.AreEqual(path == "deactivate" ? 7m : 2m, number.Value, "number");
        if (path is "button" or "blank")
        {
            scene.OnTextInput(new("9"));
            Assert.AreEqual("9", input.Text);
            Assert.AreEqual(2m, number.Value);
            ClickAt(scene, 550);
            Assert.AreEqual(1, clicks);
            Assert.AreEqual(9m, number.Value);
        }
    }

    private static DrawingCanvas PlaceEditors(DrawingNumericUpDown number, DrawingButton button)
    {
        var canvas = new DrawingCanvas();
        number.Width = 180;
        number.Height = 40;
        DrawingCanvas.SetTop(number, 280);
        button.Width = 110;
        button.Height = 40;
        DrawingCanvas.SetLeft(button, 510);
        DrawingCanvas.SetTop(button, 385);
        canvas.Children.Add(number);
        canvas.Children.Add(button);
        return canvas;
    }

    private static void ClickAt(DrawingScene scene, double x)
    {
        PointerEventArgs Mouse(PointerPhase phase) => new(phase, PointerDeviceType.Mouse)
        { X = x, Y = 400, Button = MouseButton.Left, PointerId = 1 };
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed));
        scene.OnPointerReleased(Mouse(PointerPhase.Released));
    }

    [TestMethod]
    public void PassThroughCommitsNumericDraftOnFirstClick()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var number = new DrawingNumericUpDown { Value = 2 };
        using var button = new DrawingButton { Content = "Next" };
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        using var canvas = PlaceEditors(number, button);
        Mount(scene, canvas);
        var input = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        input.Focus();
        input.Text = "007";
        var menu = Open(scene, input);
        menu.OverlayDismissEventPassThrough = true;
        ClickAt(scene, 550);
        Assert.IsFalse(menu.IsOpen);
        Assert.AreEqual(1, clicks);
        Assert.AreSame(button, scene.FocusedElement);
        Assert.AreEqual(7m, number.Value);
    }

    [TestMethod]
    public void SeparatorLineLeavesRoomAtBothEnds()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var separator = new DrawingSeparator();
        Mount(scene, separator);
        separator.Arrange(new Rect(0, 0, 120, 9));
        Assert.IsNull(separator.Background);
        var line = separator.TemplateRoot!;
        Assert.AreEqual(new Rect(8, 4, 104, 1), line.LayoutRect);
    }

    private static void Mount(DrawingScene scene, DrawingElement child)
    {
        scene.Content = child;
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded(); scene.UpdateLayout();
        scene.OnGotFocus(EventArgs.Empty);
    }

    private static DrawingContextMenu Open(DrawingScene scene, DrawingTextBox editor, bool shift = false)
    {
        editor.Focus();
        editor.Selection = new TextSelection(0, editor.Text?.Length ?? 0);
        scene.OnKeyDown(shift ? new KeyEventArgs(Key.F10, ModifierKeys.Shift) : new KeyEventArgs(Key.Apps));
        return editor.LogicalChildren.OfType<DrawingContextMenu>().Single(m => m.IsOpen);
    }

    [TestMethod]
    public void KeyboardAndPointerPreferInnerEditorAndPreserveSelection()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var outer = new DrawingContextMenu();
        using var panel = new DrawingStack { ContextMenu = outer };
        using var editor = new DrawingTextBox { Text = "abcdefghij", Height = 60 };
        panel.Children.Add(editor);
        Mount(scene, panel);
        Assert.IsFalse(editor.LogicalChildren.OfType<DrawingContextMenu>().Any());
        var menu = Open(scene, editor);
        Assert.AreEqual(5, menu.Items.Count);
        menu.Close();
        Assert.AreSame(menu, Open(scene, editor, true));
        menu.Close();
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(25, 30)));
        Assert.IsTrue(menu.IsOpen);
        Assert.AreEqual(editor.Text, editor.SelectedText);
        menu.Close();
        editor.Selection = new(0, 1);
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(190, 30)));
        menu.Close();
        Assert.AreEqual(0, editor.Selection.Length);
        Assert.IsTrue(editor.CaretIndex > 1);
        Assert.IsFalse(outer.IsOpen);
        Assert.AreSame(editor, scene.FocusedElement);
    }

    [TestMethod]
    public void CellRemainsEditing()
    {
        using var mounted = new DrawingDataGridContractTests.Mounted(new[] { new DrawingDataGridContractTests.Row { Name = "test" } }, 1);
        mounted.Scene.OnGotFocus(EventArgs.Empty);
        mounted.Grid.SelectedIndex = 0;
        Assert.IsTrue(mounted.Grid.BeginEdit());
        var editor = (DrawingTextBox)mounted.Part.FindCell(0, 0)!.Content!;
        Open(mounted.Scene, editor).Close();
        Assert.IsTrue(mounted.Grid.IsEditing);
        Assert.AreSame(editor, mounted.Scene.FocusedElement);
        Assert.AreEqual("test", editor.SelectedText);
    }

    [TestMethod]
    [DataRow("number")]
    [DataRow("combo")]
    [DataRow("auto")]
    [DataRow("date")]
    public void NestedEditorKeepsDraftAndDropDown(string kind)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using DrawingTemplatedControl owner = kind switch
        {
            "combo" => new DrawingComboBox { IsEditable = true, ItemsSource = new[] { "abc", "abc2" } },
            "auto" => new DrawingAutoCompleteBox { ItemsSource = new[] { "abc", "abc2" } },
            "date" => new DrawingDatePicker(),
            _ => new DrawingNumericUpDown()
        };
        owner.Height = 48;
        Mount(scene, owner);
        var editor = owner.TemplateNameScope!.Get<DrawingTextBox>(owner is DrawingComboBox ? "PART_EditableTextBox" : "PART_TextBox");
        editor.Focus();
        editor.Text = kind == "number" ? "007" : "abc";
        if (owner is DrawingComboBox combo) combo.IsDropDownOpen = true;
        if (owner is DrawingDatePicker date) date.IsDropDownOpen = true;
        var text = editor.Text;
        var menu = Open(scene, editor);
        Assert.AreEqual(text, editor.SelectedText);
        menu.Close();
        Assert.AreEqual(text, editor.Text);
        Assert.AreSame(editor, scene.FocusedElement);
        if (owner is DrawingComboBox c) Assert.IsTrue(c.IsDropDownOpen);
        if (owner is DrawingDatePicker d) Assert.IsTrue(d.IsDropDownOpen);
    }

    [TestMethod]
    public void CompositionEndsWithoutClosingPopup()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "a" };
        using var popup = new DrawingPopup { Content = editor, Width = 280, Height = 60 };
        using var anchor = new DrawingButton();
        Mount(scene, anchor);
        popup.PlacementTarget = anchor;
        popup.IsOpen = true;
        editor.Focus();
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        Assert.AreEqual("拼", editor.CompositionText);
        scene.UpdateLayout();
        var bounds = editor.Bounds;
        for (var parent = editor.VisualParent; parent is not null && parent != scene; parent = parent.VisualParent)
            bounds = bounds.Offset(parent.LayoutRect.X, parent.LayoutRect.Y);
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(bounds.X + 10, bounds.Y + 10)), bounds.ToString());
        Assert.IsTrue(string.IsNullOrEmpty(editor.CompositionText));
        editor.LogicalChildren.OfType<DrawingContextMenu>().Single(m => m.IsOpen).Close();
        Assert.IsTrue(popup.IsOpen);
        Assert.AreSame(editor, scene.FocusedElement);
    }

    [TestMethod]
    public void TemplateIsLazyAndOwnedByTheControl()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox();
        Mount(scene, editor);
        var count = 0;
        editor.ContextMenuTemplate = new DrawingDataTemplate(_ => { count++; return new DrawingContextMenu(); });
        Assert.AreEqual(0, count);
        var menu = Open(scene, editor);
        menu.Close();
        Assert.AreSame(menu, Open(scene, editor));
        Assert.AreEqual(1, count);
        editor.ContextMenuTemplate = new DrawingDataTemplate(_ => new DrawingContextMenu());
        Assert.IsTrue(menu.IsDisposed);
        var replacement = Open(scene, editor);
        editor.Dispose();
        Assert.IsTrue(replacement.IsDisposed);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("explicitNull")]
    [DataRow("templateNull")]
    [DataRow("handled")]
    [DataRow("flyout")]
    [DataRow("menu")]
    public void ApplicationOverrides(string kind)
    {
        using var scene = new DrawingScene();
        using var styles = kind == "none" ? null : AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox();
        using var menu = new DrawingContextMenu();
        using var flyout = new DrawingFlyout { Content = new DrawingButton() };
        if (kind == "explicitNull") editor.ContextMenu = null;
        if (kind == "templateNull") editor.ContextMenuTemplate = null;
        if (kind == "handled") editor.ContextRequested += (_, e) => e.Handled = true;
        if (kind is "flyout" or "menu") editor.ContextFlyout = flyout;
        if (kind == "menu") editor.ContextMenu = menu;
        Mount(scene, editor);
        editor.Focus();
        var key = new KeyEventArgs(Key.Apps);
        scene.OnKeyDown(key);
        Assert.AreEqual(kind is "handled" or "flyout" or "menu", key.Handled);
        Assert.AreEqual(kind == "menu", menu.IsOpen);
        Assert.AreEqual(kind == "flyout", flyout.IsOpen);
        Assert.IsFalse(editor.LogicalChildren.OfType<DrawingContextMenu>().Any(m => m != menu));
    }

    [TestMethod]
    public void SelectableTextOnly()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var block = new DrawingTextBlock { Text = "hello", Height = 40 };
        Mount(scene, block);
        Assert.IsFalse(scene.TryOpenContextMenu(new Point(15, 15)));
        block.IsSelectable = true;
        block.Focus();
        scene.OnKeyDown(new KeyEventArgs(Key.Apps));
        var menu = block.LogicalChildren.OfType<DrawingContextMenu>().Single(m => m.IsOpen);
        Assert.AreEqual(2, menu.Items.Count);
        Assert.AreSame(ApplicationCommands.Copy, ((DrawingMenuItem)menu.Items[0]).Command);
        Assert.AreSame(ApplicationCommands.SelectAll, ((DrawingMenuItem)menu.Items[1]).Command);
    }

    [TestMethod]
    [DataRow(PointerDeviceType.Touch)]
    [DataRow(PointerDeviceType.Pen)]
    public void ContactPressSkipsTemplateButKeepsExplicitMenu(PointerDeviceType device)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "word", Height = 48, VerticalAlignment = VerticalAlignment.Top };
        Mount(scene, editor);
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, device) { X = editor.Bounds.X + 18, Y = editor.Bounds.Y + 20, PointerId = 2 });
        Assert.IsFalse(scene.TryOpenContextMenu(new Point(editor.Bounds.X + 18, editor.Bounds.Y + 20)));
        using var menu = new DrawingContextMenu();
        editor.ContextMenu = menu;
        Assert.IsTrue(scene.TryOpenContextMenu(new Point(editor.Bounds.X + 18, editor.Bounds.Y + 20)));
        Assert.IsTrue(menu.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RightClickRespectsReadOnlyAndPassword(bool password)
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "abcdef", Height = 48, VerticalAlignment = VerticalAlignment.Top, IsReadOnly = !password, IsPassword = password };
        Mount(scene, editor);
        editor.Selection = new(0, 6);
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = editor.Bounds.X + 18, Y = editor.Bounds.Y + 20, Button = MouseButton.Right });
        var menu = editor.LogicalChildren.OfType<DrawingContextMenu>().Single(m => m.IsOpen);
        Assert.IsFalse(((DrawingMenuItem)menu.Items[0]).IsEnabledEffective);
        Assert.IsFalse(((DrawingMenuItem)menu.Items[password ? 1 : 2]).IsEnabledEffective);
        menu.Close();
        Assert.AreSame(editor, scene.FocusedElement);
    }

    [TestMethod]
    public void ModalOwnerStaysOpen()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "value" };
        using var popup = new DrawingOverlayPopup { Content = editor, IsModal = true };
        Mount(scene, popup);
        popup.IsOpen = true;
        Open(scene, editor).Close();
        Assert.IsTrue(popup.IsOpen);
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("value", editor.SelectedText);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SelectionStaysPaintedWhileOwnMenuHasFocus(bool custom)
    {
        TestSnapshots.RequireBackend();
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "highlight", SelectionBrush = Colors.Red, Height = 50, VerticalAlignment = VerticalAlignment.Top };
        if (custom)
        {
            editor.ContextMenu = new DrawingContextMenu();
            editor.ContextMenu.Items.Add(new DrawingMenuItem { Header = "action" });
        }
        scene.Content = editor;
        using var host = new Headless.HeadlessSceneHost(scene, new Size(400, 320));
        scene.OnGotFocus(EventArgs.Empty);
        host.RunFrame();
        var menu = Open(scene, editor);
        Assert.IsFalse(editor.IsFocused);
        var pixels = host.CaptureFrame(TestSnapshots.Create()).CopyRgba32Pixels();
        Assert.IsTrue(Enumerable.Range(0, 400 * 50).Any(i => pixels[4*i] == 255 && pixels[4*i+1] == 0 && pixels[4*i+2] == 0));
        menu.Close();
    }

    [TestMethod]
    public void MenuAndTouchActionsUseTheSameFallbackLanguage()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox { Text = "word" };
        using var toolbar = new DrawingTextSelectionToolbar();
        scene.Children.Add(toolbar);
        Mount(scene, editor);
        var menu = Open(scene, editor);
        CollectionAssert.AreEqual(new[] { toolbar.CutText, toolbar.CopyText, toolbar.PasteText, toolbar.SelectAllText },
            menu.Items.OfType<DrawingMenuItem>().Select(item => item.Header).ToArray());
    }
}
