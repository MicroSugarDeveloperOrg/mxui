using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTemplateInteractionAuditTests
{
    [TestMethod]
    public void NamedPartFocusSurvivesReplacementWithoutRepeatingPressedInteraction()
    {
        using var scene = new DrawingScene(null);
        using var owner = new DrawingTemplatedControl { Theme = null, Focusable = true };
        scene.Children.Add(owner);
        DrawingButton? part = null;
        IDrawingTemplate Template() => new DrawingControlTemplate(_ => part = new DrawingButton { Theme = null },
            context => context.RegisterName("action", part!));
        owner.Template = Template(); Layout(scene); part!.Focus();
        scene.OnKeyDown(new KeyEventArgs(Key.Space)); var retired = part;
        owner.Template = Template();
        Assert.AreSame(part, scene.FocusedElement); Assert.IsTrue(part!.IsFocused);
        Assert.IsTrue(retired.IsDisposed); Assert.IsTrue(DrawingFocus.IsFocusVisible(part));
        var clicks = 0; part.Click += (_, _) => clicks++;
        scene.OnKeyUp(new KeyEventArgs(Key.Space)); Assert.AreEqual(0, clicks);
        scene.OnKeyDown(new KeyEventArgs(Key.Space)); scene.OnKeyUp(new KeyEventArgs(Key.Space));
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void StyleIdReplacementAppliesOnlyTheFinalTemplateAndKeepsNamedPartFocus()
    {
        using var scene = new DrawingScene(null);
        using var owner = new DrawingTemplatedControl { Theme = null, Focusable = true, StyleId = "first-editor" };
        scene.Children.Add(owner);
        DrawingTextBox? current = null;
        DrawingControlTemplate Template() => new(_ => current = new DrawingTextBox { Theme = null },
            context => context.RegisterName("PART_Editor", current!));
        var first = Template();
        var second = Template();
        using var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForId("first-editor"), [new(DrawingTemplatedControl.TemplateProperty, first)]),
            new(DrawingStyleSelector.ForId("second-editor"), [new(DrawingTemplatedControl.TemplateProperty, second)])
        ]).Attach(owner);
        Layout(scene);
        var retired = current!;
        Assert.IsTrue(retired.Focus());
        var applied = new List<IDrawingElement?>();
        owner.TemplateApplied += (_, _) => applied.Add(owner.TemplateRoot);

        owner.StyleId = "second-editor";

        Assert.AreSame(second, owner.Template);
        Assert.IsTrue(retired.IsDisposed);
        Assert.AreSame(current, scene.FocusedElement);
        CollectionAssert.AreEqual(new[] { current }, applied);
        owner.StyleId = "no-template";
        Assert.IsNull(owner.TemplateRoot);
        Assert.AreSame(owner, scene.FocusedElement);
    }

    [TestMethod]
    public void TemplateFocusRestorationRespectsCallbackFocusAndRemoval()
    {
        using var scene = new DrawingScene(null);
        using var owner = new DrawingTemplatedControl { Theme = null, Focusable = true };
        using var external = new DrawingButton { Theme = null };
        scene.Children.Add(owner); scene.Children.Add(external);
        DrawingTextBox? editor = null;
        IDrawingTemplate Template() => new DrawingControlTemplate(_ => editor = new DrawingTextBox { Theme = null },
            context => context.RegisterName("editor", editor!));
        owner.Template = Template(); Layout(scene); editor!.Focus();
        owner.TemplateApplied += (_, _) => external.Focus(); owner.Template = Template();
        Assert.AreSame(external, scene.FocusedElement); Assert.IsFalse(editor!.IsFocused);
        owner.Template = null; Assert.AreSame(external, scene.FocusedElement);
        external.IsEnabled = false; Assert.IsNull(scene.FocusedElement);
    }

    [TestMethod]
    public void MissingNamedPartFallsBackToOwnerAndFailedFactoryPreservesOldFocus()
    {
        using var scene = new DrawingScene(null);
        using var owner = new DrawingTemplatedControl { Theme = null, Focusable = true };
        scene.Children.Add(owner);
        var editor = new DrawingTextBox { Theme = null };
        owner.Template = new DrawingControlTemplate(_ => editor, context => context.RegisterName("editor", editor));
        Layout(scene); editor.Focus();
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = new DrawingControlTemplate(_ => throw new InvalidOperationException("factory")));
        Assert.AreSame(editor, scene.FocusedElement); Assert.IsFalse(editor.IsDisposed);
        owner.Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "passive" });
        Assert.AreSame(owner, scene.FocusedElement); Assert.IsTrue(editor.IsDisposed);
    }

    [TestMethod]
    public void TabStopPolicySkipsDuplicateHeaderAndNavigatesFromPointerFocusedNonStop()
    {
        using var scene = new DrawingScene(null);
        using var expander = new DrawingExpander { Header = "Expand" };
        using var after = new DrawingButton { Content = "after" };
        scene.Children.Add(expander); scene.Children.Add(after); using var styles = AntDesignStyles.Attach(scene);
        Layout(scene); expander.Focus();
        var header = expander.TemplateNameScope!.Get<DrawingBorder>("PART_Header");
        Assert.IsFalse(header.Focusable); Assert.IsFalse(header.Focus());
        scene.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.AreSame(after, scene.FocusedElement);
        scene.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.Shift)); Assert.AreSame(expander, scene.FocusedElement);
        Assert.IsTrue(expander.Focus(), "The passive header keeps keyboard/accessibility focus on the owner.");
    }

    [TestMethod]
    public void ExpanderSemanticsStayOnOwnerAcrossArbitraryTemplatesAndNestedInputsRemainVisible()
    {
        using var scene = new DrawingScene(null);
        using var expander = new DrawingExpander { Header = "Expand", Content = "body" };
        scene.Children.Add(expander); using var styles = AntDesignStyles.Attach(scene); Layout(scene);
        Assert.AreSame(expander, DrawingSemanticTree.GetChildren(scene).Single());
        Assert.AreEqual("Expand", expander.SemanticName); Assert.AreEqual(false, expander.SemanticIsChecked);
        Assert.AreEqual(0, DrawingSemanticTree.GetChildren(expander).Count);
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        Assert.IsTrue(expander.Focus());
        Assert.IsTrue(bridge.Snapshot().Single(node => node.Name == "Expand").IsFocused,
            "The passive header leaves semantic focus on its owner.");
        Assert.IsTrue(expander.InvokeSemantic()); Assert.IsTrue(expander.IsExpanded);
        DrawingCheckBox? nested = null;
        expander.HeaderTemplate = new DrawingDataTemplate(_ => nested = new DrawingCheckBox { Content = "independent" });
        Layout(scene);
        Assert.AreSame(nested, DrawingSemanticTree.GetChildren(expander).Single());
        Assert.IsTrue(nested!.Focus());
        Assert.IsTrue(bridge.Snapshot().Single(node => node.Name == "independent").IsFocused);
        Assert.IsFalse(bridge.Snapshot().Single(node => node.Name == "Expand").IsFocused);
        expander.AutomationName = "Details"; Assert.AreEqual("Details", expander.SemanticName);
        expander.Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "custom" });
        Assert.IsTrue(nested!.IsDisposed); Assert.AreEqual("Details", expander.SemanticName);
        expander.IsEnabled = false; Assert.IsFalse(expander.InvokeSemantic()); Assert.IsTrue(expander.IsExpanded);
        expander.IsEnabled = true; expander.IsVisible = false; Assert.IsFalse(expander.InvokeSemantic());
        Assert.AreEqual(0, DrawingSemanticTree.GetChildren(scene).Count);
    }

    [TestMethod]
    public void PassiveDecorationsCaptureWhileDefaultInputStaysWithTheirControl()
    {
        using var scene = new DrawingScene(null);
        foreach (var owner in new DrawingTemplatedControl[] {
            new DrawingSlider { IsMoveToPointEnabled = true }, new DrawingThumb(), new DrawingTextBox() })
        {
            using (owner)
            {
                owner.Theme = null;
                var ownerPresses = 0;
                owner.PointerPressed += (_, _) => ownerPresses++;
                DrawingTextBlock? label = null;
                owner.Template = new DrawingControlTemplate(_ => label = new DrawingTextBlock { Text = "passive" });
                scene.Children.Add(owner); Layout(scene);
                scene.OnPointerPressed(Pointer(PointerPhase.Pressed, new Point(15, 10)));
                Assert.AreSame(label, scene.CapturedElement, owner.GetType().Name);
                Assert.AreEqual(1, ownerPresses, owner.GetType().Name);
                scene.OnPointerCancelled(); Assert.AreEqual(0, scene.CaptureCount);
                var foreign = new IndependentInput();
                owner.Template = new DrawingControlTemplate(_ => foreign); Layout(scene);
                scene.OnPointerPressed(Pointer(PointerPhase.Pressed, new Point(15, 10)));
                Assert.AreSame(foreign, scene.CapturedElement); Assert.AreEqual(1, foreign.Presses);
                Assert.AreEqual(1, ownerPresses, "A foreign focusable element owns its default input.");
                scene.OnPointerCancelled(); scene.Children.Remove(owner);
            }
        }
    }

    [TestMethod]
    public void NumericRegisteredEditorSpinsOnceAndForeignEditorCannotCommitOrSpin()
    {
        using var scene = new DrawingScene(null);
        DrawingTextBox? editor = null; IndependentInput? foreign = null;
        using var number = new DrawingNumericUpDown { Theme = null, Value = 10 };
        number.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack(); root.Children.Add(editor = new DrawingTextBox { Theme = null });
            root.Children.Add(foreign = new IndependentInput()); return root;
        }, context => context.RegisterName("PART_TextBox", editor!));
        scene.Children.Add(number); Layout(scene);
        editor!.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Up)); Assert.AreEqual(11m, number.Value);
        number.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Up)); Assert.AreEqual(12m, number.Value);
        // Losing focus may commit editor text; isolate the foreign key route
        // after that focus change has completed.
        foreign!.Focus(); number.Text = "37"; scene.OnKeyDown(new KeyEventArgs(Key.Up)); scene.OnKeyDown(new KeyEventArgs(Key.Enter));
        Assert.AreEqual(12m, number.Value);
    }

    [TestMethod]
    public void ForeignComboInputDoesNotOpenPopupAndCalendarInputDoesNotNavigateDates()
    {
        using var scene = new DrawingScene(null);
        var comboInput = new IndependentInput();
        using var combo = new DrawingComboBox { Theme = null, Template = new DrawingControlTemplate(_ => comboInput) };
        scene.Children.Add(combo); Layout(scene);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, new Point(15, 10)));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, new Point(15, 10)));
        Assert.IsFalse(combo.IsDropDownOpen); Assert.AreEqual(1, comboInput.Presses);
        scene.Children.Remove(combo);
        IndependentInput? extra = null; DrawingCalendarPresenter? days = null;
        using var calendar = new DrawingCalendar { Theme = null, SelectedDate = new DateTime(2026, 10, 11) };
        calendar.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack(); root.Children.Add(days = new DrawingCalendarPresenter());
            root.Children.Add(extra = new IndependentInput()); return root;
        }, context => context.RegisterName("PART_Days", days!));
        scene.Children.Add(calendar); Layout(scene); extra!.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(new DateTime(2026, 10, 11), calendar.SelectedDate);
        calendar.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual(new DateTime(2026, 10, 12), calendar.SelectedDate);
    }

    [TestMethod]
    public void PickerOnlyCommitsItsRegisteredEditorAndTreeSelectLeavesExtraInputIndependent()
    {
        using var scene = new DrawingScene(null);
        DrawingTextBox? editor = null; IndependentInput? foreign = null;
        using var picker = new DrawingDatePicker { Theme = null, CultureName = "en-US" };
        picker.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack(); root.Children.Add(editor = new DrawingTextBox { Theme = null });
            root.Children.Add(foreign = new IndependentInput()); return root;
        }, context => context.RegisterName("PART_TextBox", editor!));
        scene.Children.Add(picker); Layout(scene); foreign!.Focus(); picker.Text = "2026-10-11";
        foreign!.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Enter)); Assert.IsNull(picker.SelectedDate);
        editor!.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Enter)); Assert.AreEqual(new DateTime(2026, 10, 11), picker.SelectedDate);
        scene.Children.Remove(picker);
        using var tree = new DrawingTreeSelect { Theme = null, Template = new DrawingControlTemplate(_ => new IndependentInput()) };
        scene.Children.Add(tree); Layout(scene);
        tree.TemplateRoot!.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.F4)); Assert.IsFalse(tree.IsDropDownOpen);
        tree.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.F4)); Assert.IsTrue(tree.IsDropDownOpen);
    }

    [TestMethod]
    public void BorrowedContentKeepsFocusAndLogicalOwnerAcrossTemplateReplacement()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingTextBox { Text = "borrowed", Theme = null };
        using var owner = new DrawingContentControl { Content = content, Theme = null };
        DrawingContentPresenter? presenter = null;
        IDrawingTemplate Template() => new DrawingControlTemplate(_ => presenter = new DrawingContentPresenter(),
            context => context.RegisterName("PART_ContentPresenter", presenter!));
        owner.Template = Template(); scene.Children.Add(owner); Layout(scene); Assert.IsTrue(content.Focus());
        owner.Template = Template();
        Assert.AreSame(content, scene.FocusedElement); Assert.AreSame(owner, content.LogicalParent);
        Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public void ComboPopupOnlyAcceptsNavigationKeysFromItsListOwner()
    {
        using var scene = new DrawingScene(null);
        using var combo = new DrawingComboBox { Theme = null };
        combo.ItemsSource = new[] { "one" }; scene.Children.Add(combo); using var styles = AntDesignStyles.Attach(scene); Layout(scene);
        combo.IsDropDownOpen = true;
        var list = combo.DropDownList;
        var foreign = new IndependentInput(); DrawingListBoxPresenter? presenter = null;
        list.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack(); root.Children.Add(presenter = new DrawingListBoxPresenter());
            root.Children.Add(foreign); return root;
        }, context => context.RegisterName("PART_ItemsPresenter", presenter!));
        Layout(scene); foreign.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Return)); Assert.IsTrue(combo.IsDropDownOpen);
        scene.OnKeyDown(new KeyEventArgs(Key.F4)); Assert.IsTrue(combo.IsDropDownOpen);
        list.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Return)); Assert.IsFalse(combo.IsDropDownOpen);
    }

    private sealed class IndependentInput : DrawingControl
    {
        public int Presses;
        public IndependentInput() { Focusable = true; PointerPressed += (_, _) => { Presses++; Focus(); }; }
    }
    private static void Layout(DrawingScene scene)
    {
        scene.Measure(600, 400); scene.Arrange(new Rect(0, 0, 600, 400));
        foreach (var child in scene.Children) { child.Measure(300, 120); child.Arrange(new Rect(0, 0, 300, 120)); }
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
    }
    private static PointerEventArgs Pointer(PointerPhase phase, Point point) => new(phase, PointerDeviceType.Mouse)
        { X = point.X, Y = point.Y, Button = MouseButton.Left, PointerId = 1 };
}
