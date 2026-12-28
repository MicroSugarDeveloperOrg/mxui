using System.Reflection;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTemplateResponsibilityFixTests
{
    private static DrawingControlTemplate Parts(params (string Name, DrawingElement Element)[] parts) =>
        new(_ => { var root = new DrawingStack { Theme = null }; foreach (var part in parts) root.Children.Add(part.Element); return root; },
            context => { foreach (var part in parts) context.RegisterName(part.Name, part.Element); });
    private static void Layout(DrawingScene scene)
    { DrawingTree.SetRootMounted(scene, true); scene.Measure(800, 600); scene.Arrange(new Rect(0, 0, 800, 600)); }

    [TestMethod]
    public void EditableModeDoesNotOverwriteCustomEditorOrSelectionVisibility()
    {
        using var box = new DrawingComboBox { Theme = null, IsEditable = true };
        var editor = new DrawingTextBox { Theme = null, IsVisible = false };
        var selection = new DrawingDataContentPresenter { Theme = null, IsVisible = false };
        box.Template = Parts(("PART_EditableTextBox", editor), ("PART_SelectionBox", selection));
        box.IsEditable = false; box.IsEditable = true;
        Assert.IsFalse(editor.IsVisible); Assert.IsFalse(selection.IsVisible);
        Assert.AreEqual(ValueSource.Local, editor.GetValueSource(DrawingElement.IsVisibleProperty));
        box.IsEditable = false; editor.Text = "ignored";
        Assert.AreEqual("", box.Text, "Inactive editors cannot change the owner even when the template keeps them visible.");
    }

    [TestMethod]
    public void NumericPartsRetainLocalDisabledAndReadOnlyChoicesWhileOwnerGuardsEditing()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5, Minimum = 0, Maximum = 10 };
        var editor = new DrawingTextBox { Theme = null, IsReadOnly = true };
        var up = new DrawingButton { Theme = null, IsEnabled = false };
        var down = new DrawingButton { Theme = null, IsEnabled = false };
        number.Template = Parts(("PART_TextBox", editor), ("PART_IncreaseButton", up), ("PART_DecreaseButton", down));
        number.Value = 6; number.IsReadOnly = true; number.IsReadOnly = false;
        Assert.IsFalse(up.IsEnabled); Assert.IsFalse(down.IsEnabled); Assert.IsTrue(editor.IsReadOnly);
        Assert.IsTrue(number.CanIncrease); Assert.IsTrue(number.CanDecrease);
        number.Value = 10; Assert.IsFalse(number.CanIncrease);
        number.IsReadOnly = true; var text = number.Text;
        editor.Text = "2"; up.IsEnabled = true; down.IsEnabled = true; down.OnClick(); number.Spin(-1);
        Assert.AreEqual(text, number.Text); Assert.AreEqual(10m, number.Value);
        Assert.IsFalse(number.CanDecrease); Assert.IsFalse(number.CommitText());
    }

    [TestMethod]
    public void PickerDoesNotEnableCustomToggleOrUnlockCustomEditor()
    {
        using var picker = new ProbePicker { Theme = null };
        var editor = new DrawingTextBox { Theme = null, IsReadOnly = true };
        var toggle = new DrawingButton { Theme = null, IsEnabled = false };
        picker.Template = Parts(("PART_TextBox", editor), ("PART_DropDownButton", toggle));
        picker.IsReadOnly = true; picker.IsReadOnly = false;
        Assert.IsFalse(toggle.IsEnabled); Assert.IsTrue(editor.IsReadOnly); Assert.IsTrue(picker.CanOpenDropDown);
        picker.IsReadOnly = true; editor.Text = "unexpected"; toggle.IsEnabled = true; toggle.OnClick();
        Assert.AreEqual("", picker.Text); Assert.IsFalse(picker.IsDropDownOpen); Assert.IsFalse(picker.CommitText());
    }

    [TestMethod]
    public void PaginationRetainsCustomPartVisibilityAndNavigationDisables()
    {
        using var pager = new DrawingPagination { Theme = null, TotalItems = 100, CurrentPage = 2 };
        var previous = new DrawingButton { Theme = null, IsEnabled = false };
        var next = new DrawingButton { Theme = null, IsEnabled = false };
        var pages = new DrawingStack { Theme = null, IsVisible = false };
        var summary = new DrawingTextBlock { Theme = null, IsVisible = false };
        var sizes = new DrawingComboBox { Theme = null, IsVisible = false };
        var jump = new DrawingNumericUpDown { Theme = null, IsVisible = false };
        var go = new DrawingButton { Theme = null, IsVisible = false };
        pager.Template = Parts(("PART_Previous", previous), ("PART_Next", next), ("PART_Pages", pages),
            ("PART_Summary", summary), ("PART_PageSize", sizes), ("PART_Jump", jump), ("PART_Go", go));
        pager.ShowSizeChanger = true; pager.ShowQuickJumper = true; pager.IsSimple = true; pager.IsSimple = false;
        Assert.IsTrue(pager.CanGoPrevious); Assert.IsTrue(pager.CanGoNext);
        Assert.IsFalse(previous.IsEnabled); Assert.IsFalse(next.IsEnabled);
        foreach (var part in new DrawingElement[] { pages, summary, sizes, jump, go }) Assert.IsFalse(part.IsVisible);
        pager.CurrentPage = 1; Assert.IsFalse(pager.CanGoPrevious);
        previous.IsEnabled = true; previous.OnClick(); Assert.AreEqual(1, pager.CurrentPage);
    }

    [TestMethod]
    public void TimeAndHeaderPartsDoNotOverwriteTemplateVisibility()
    {
        using var picker = new DrawingTimePicker { Theme = null, UseSeconds = true, ClockIdentifier = "12HourClock" };
        using var presenter = new DrawingTimePickerPresenter { Theme = null, Owner = picker };
        var seconds = new DrawingNumericUpDown { Theme = null, IsVisible = false };
        var period = new DrawingToggleButton { Theme = null, IsVisible = false };
        presenter.Template = Parts(("PART_Hour", new DrawingNumericUpDown { Theme = null }),
            ("PART_Minute", new DrawingNumericUpDown { Theme = null }), ("PART_Second", seconds), ("PART_Period", period));
        presenter.Synchronize(picker); Assert.IsTrue(presenter.UseSeconds); Assert.IsTrue(presenter.IsTwelveHourClock);
        Assert.IsFalse(seconds.IsVisible); Assert.IsFalse(period.IsVisible);
        picker.UseSeconds = false; picker.ClockIdentifier = "24HourClock"; presenter.Synchronize(picker);
        Assert.IsFalse(presenter.UseSeconds); Assert.IsFalse(presenter.IsTwelveHourClock);
        using var grid = new DrawingDataGrid { Theme = null };
        using var header = new DrawingDataGridColumnHeader { Theme = null };
        var thumb = new DrawingThumb { Theme = null, IsVisible = false };
        var column = new DrawingDataGridTextColumn { CanUserResize = true };
        grid.Columns.Add(column);
        header.Template = Parts(("PART_ResizeThumb", thumb));
        header.Bind(grid, column, 0); Assert.IsTrue(header.CanResize); Assert.IsFalse(thumb.IsVisible);
        header.ClearForReuse(); Assert.IsFalse(header.CanResize); Assert.IsFalse(thumb.IsVisible);
    }

    [TestMethod]
    public void DefaultThemesConsumeFunctionalStateWithoutInstallingLocalValues()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingComboBox(); using var number = new DrawingNumericUpDown { Minimum = 0, Maximum = 10, Value = 0 };
        using var picker = new DrawingDatePicker(); using var pager = new DrawingPagination { TotalItems = 100 };
        scene.Children.Add(box); scene.Children.Add(number); scene.Children.Add(picker); scene.Children.Add(pager); Layout(scene);
        var editor = box.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox");
        var selection = box.TemplateNameScope.Get<DrawingDataContentPresenter>("PART_SelectionBox");
        var placeholder = box.TemplateNameScope.Get<DrawingTextBlock>("PART_Placeholder");
        Assert.IsFalse(editor.IsVisible); Assert.IsFalse(selection.IsVisible); Assert.IsTrue(placeholder.IsVisible);
        box.ItemsSource = new[] { "Selected" }; box.SelectedIndex = 0;
        Assert.IsTrue(selection.IsVisible); Assert.IsFalse(placeholder.IsVisible);
        box.IsEditable = true; Assert.IsTrue(editor.IsVisible); Assert.IsFalse(selection.IsVisible);
        box.IsEditable = false; Assert.IsFalse(editor.IsVisible); Assert.IsTrue(selection.IsVisible);
        var up = number.TemplateNameScope!.Get<DrawingButton>("PART_IncreaseButton");
        var down = number.TemplateNameScope.Get<DrawingButton>("PART_DecreaseButton");
        Assert.IsTrue(up.IsEnabled); Assert.IsFalse(down.IsEnabled);
        number.Value = 10; Assert.IsFalse(up.IsEnabled); Assert.IsTrue(down.IsEnabled);
        number.IsReadOnly = true; Assert.IsFalse(down.IsEnabled);
        Assert.IsTrue(number.TemplateNameScope.Get<DrawingTextBox>("PART_TextBox").IsReadOnly);
        picker.IsReadOnly = true; Assert.IsFalse(picker.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton").IsEnabled);
        picker.IsReadOnly = false; Assert.IsTrue(picker.TemplateNameScope.Get<DrawingButton>("PART_DropDownButton").IsEnabled);
        var summary = pager.TemplateNameScope!.Get<DrawingTextBlock>("PART_Summary");
        var pages = pager.TemplateNameScope.Get<DrawingStack>("PART_Pages");
        var previous = pager.TemplateNameScope.Get<DrawingButton>("PART_Previous");
        Assert.IsFalse(summary.IsVisible); Assert.IsTrue(pages.IsVisible); Assert.IsFalse(previous.IsEnabled);
        pager.ShowTotal = true; Assert.IsTrue(summary.IsVisible);
        pager.ShowTotal = false; Assert.IsFalse(summary.IsVisible);
        pager.IsSimple = true; Assert.IsFalse(summary.IsVisible); Assert.IsFalse(pages.IsVisible);
        Assert.IsTrue(pager.TemplateNameScope.Get<DrawingStack>("PART_SimpleInput").IsVisible);
        pager.IsSimple = false; Assert.IsFalse(summary.IsVisible); Assert.IsTrue(pages.IsVisible);
        pager.ShowSizeChanger = true; pager.ShowQuickJumper = true;
        Assert.IsTrue(pager.TemplateNameScope.Get<DrawingComboBox>("PART_PageSize").IsVisible);
        Assert.IsTrue(pager.TemplateNameScope.Get<DrawingNumericUpDown>("PART_Jump").IsVisible);
        Assert.IsTrue(pager.TemplateNameScope.Get<DrawingButton>("PART_Go").IsVisible);
        Assert.AreNotEqual(ValueSource.Local, editor.GetValueSource(DrawingElement.IsVisibleProperty));
        Assert.AreNotEqual(ValueSource.Local, up.GetValueSource(DrawingControl.IsEnabledProperty));
        down.IsEnabled = false; number.IsReadOnly = false; number.Value = 5; Assert.IsFalse(down.IsEnabled);
    }

    [TestMethod]
    public void TemplateBindingsAndTriggersRetainTheirPriorityAcrossOwnerChangesAndRetirement()
    {
        using var box = new DrawingComboBox { Theme = null, IsEditable = true };
        var editor = new DrawingTextBox { Theme = null };
        box.Template = new DrawingControlTemplate(_ => editor, context =>
        { context.RegisterName("PART_EditableTextBox", editor); context.Bind(editor, DrawingElement.IsVisibleProperty, DrawingComboBox.IsEditableProperty); });
        Assert.AreEqual(ValueSource.Template, editor.GetValueSource(DrawingElement.IsVisibleProperty));
        var trigger = new object(); editor.SetValueFromProvider(DrawingElement.IsVisibleProperty, false, BindableValuePriority.StyleTrigger, trigger);
        box.IsEditable = false; box.IsEditable = true;
        Assert.IsFalse(editor.IsVisible); Assert.AreEqual(ValueSource.StyleTrigger, editor.GetValueSource(DrawingElement.IsVisibleProperty));
        editor.ClearValueFromProvider(DrawingElement.IsVisibleProperty, trigger); Assert.IsTrue(editor.IsVisible);
        editor.IsVisible = false; box.IsEditable = false; box.IsEditable = true;
        Assert.IsFalse(editor.IsVisible); editor.ClearValue(DrawingElement.IsVisibleProperty); Assert.IsTrue(editor.IsVisible);
        box.Template = null; Assert.IsTrue(editor.IsDisposed); Assert.IsNull(editor.TemplatedParent);
    }

    private sealed class Lease(Action release) : IDisposable { public void Dispose() => release(); }

    [TestMethod]
    public void DefaultTimeHeaderAndOverflowTemplatesTrackStateAndRespectLocalOverrides()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { UseSeconds = false, ClockIdentifier = "24HourClock" };
        using var header = new DrawingDataGridColumnHeader(); using var grid = new DrawingDataGrid { Theme = null };
        using var bar = new DrawingToolBar(); using var command = new DrawingButton { Width = 90, Height = 40 };
        scene.Children.Add(picker); scene.Children.Add(header); scene.Children.Add(bar); bar.Items.Add(command); Layout(scene);
        picker.IsDropDownOpen = true;
        var time = (DrawingTimePickerPresenter)picker.LogicalChildren.OfType<DrawingPopup>().Single().Content!;
        var seconds = time.TemplateNameScope!.Get<DrawingListBox>("PART_Second");
        var period = time.TemplateNameScope.Get<DrawingListBox>("PART_PeriodList");
        Assert.IsFalse(seconds.IsVisible); Assert.IsFalse(period.IsVisible);
        picker.UseSeconds = true; picker.ClockIdentifier = "12HourClock"; Assert.IsTrue(seconds.IsVisible); Assert.IsTrue(period.IsVisible);
        seconds.IsVisible = false; picker.UseSeconds = false; picker.UseSeconds = true; Assert.IsFalse(seconds.IsVisible);
        picker.IsDropDownOpen = false;
        var column = new DrawingDataGridTextColumn { CanUserResize = true };
        grid.Columns.Add(column);
        var thumb = header.TemplateNameScope!.Get<DrawingThumb>("PART_ResizeThumb");
        header.Bind(grid, column, 0); Assert.IsTrue(thumb.IsVisible);
        grid.CanUserResizeColumns = false; header.Bind(grid, column, 0); Assert.IsFalse(thumb.IsVisible);
        thumb.IsVisible = false; grid.CanUserResizeColumns = true; header.Bind(grid, column, 0); Assert.IsFalse(thumb.IsVisible);
        var overflow = bar.TemplateNameScope!.Get<DrawingButton>("PART_OverflowButton");
        bar.Measure(400, 44); bar.Arrange(new Rect(0, 0, 400, 44)); Assert.IsFalse(overflow.IsVisible);
        DrawingToolBar.SetOverflowMode(command, DrawingToolBarOverflowMode.Always);
        bar.Measure(120, 44); bar.Arrange(new Rect(0, 0, 120, 44)); Assert.IsTrue(bar.HasOverflowItems); Assert.IsTrue(overflow.IsVisible);
        overflow.IsVisible = false; DrawingToolBar.SetOverflowMode(command, DrawingToolBarOverflowMode.Never);
        bar.Measure(400, 44); bar.Arrange(new Rect(0, 0, 400, 44));
        DrawingToolBar.SetOverflowMode(command, DrawingToolBarOverflowMode.Always); bar.Measure(120, 44); bar.Arrange(new Rect(0, 0, 120, 44));
        Assert.IsFalse(overflow.IsVisible);
    }

    [TestMethod]
    public void ToolBarOverflowVisibilityBelongsToTemplateAndBorrowedCommandsSurviveRetirement()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var command = new DrawingButton { Theme = null, Width = 90, Height = 40 };
        DrawingToolBar.SetOverflowMode(command, DrawingToolBarOverflowMode.Always); bar.Items.Add(command);
        var strip = new DrawingToolBarPresenter { Theme = null };
        var button = new DrawingButton { Theme = null, IsVisible = false };
        var overflow = new DrawingToolBarOverflowPresenter { Theme = null };
        var popup = new DrawingFlyout { Theme = null };
        strip.Children.Add(button);
        bar.Template = new DrawingControlTemplate(_ => strip, context =>
        {
            context.OwnGeneratedElement(popup); strip.OverflowPopup = popup;
            context.OwnGeneratedElement(overflow); popup.Content = overflow;
            context.RegisterName("PART_ItemsPresenter", strip); context.RegisterName("PART_OverflowButton", button);
            context.RegisterName("PART_OverflowPresenter", overflow); context.RegisterName("PART_OverflowPopup", popup);
        });
        bar.Measure(120, 44); bar.Arrange(new Rect(0, 0, 120, 44));
        Assert.IsTrue(bar.HasOverflowItems); Assert.IsFalse(button.IsVisible);
        bar.Template = null; Assert.IsFalse(command.IsDisposed); Assert.IsNull(command.VisualParent); Assert.AreSame(bar, command.LogicalParent);
    }

    [TestMethod]
    public void CleanupFailureDoesNotBlockOtherLeasesOrReentrantRetirement()
    {
        using var owner = new DrawingTemplatedControl { Theme = null }; var calls = new List<int>();
        var next = new DrawingPanel { Theme = null }; var old = new DrawingPanel { Theme = null };
        owner.Template = new DrawingControlTemplate(_ => old, context =>
        {
            context.RegisterCleanup(new Lease(() => calls.Add(1)));
            context.RegisterCleanup(new Lease(() =>
            {
                calls.Add(2); context.Dispose(); owner.ApplyTemplate();
                Assert.ThrowsExactly<ObjectDisposedException>(() => context.RegisterCleanup(new Lease(() => calls.Add(99))));
                throw new InvalidOperationException("release");
            }));
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = null);
        CollectionAssert.AreEqual(new[] { 2, 1 }, calls); Assert.IsTrue(old.IsDisposed);
        Assert.IsNull(owner.TemplateRoot);
        owner.Template = new DrawingControlTemplate(_ => next);
        Assert.AreSame(next, owner.TemplateRoot); Assert.IsFalse(next.IsDisposed);
        owner.Template = null; Assert.IsTrue(next.IsDisposed); CollectionAssert.AreEqual(new[] { 2, 1 }, calls);
    }

    [TestMethod]
    public void InitializerCleanupIsPublicReverseOrderedAndRejectsDuplicatesAndDeadContexts()
    {
        Assert.IsTrue(typeof(DrawingTemplateContext).GetMethod(nameof(DrawingTemplateContext.RegisterCleanup))!.IsPublic);
        using var owner = new DrawingTemplatedControl { Theme = null };
        DrawingTemplateContext? saved = null; var calls = new List<int>(); var lease = new Lease(() => calls.Add(1));
        owner.Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }, context =>
        {
            saved = context; context.RegisterCleanup(lease);
            Assert.ThrowsExactly<InvalidOperationException>(() => context.RegisterCleanup(lease));
            context.RegisterCleanup(new Lease(() => calls.Add(2)));
            Assert.ThrowsExactly<ArgumentNullException>(() => context.RegisterCleanup(null!));
        });
        owner.RegisterTemplateCleanup(new Lease(() => calls.Add(3))); owner.Template = null;
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, calls); saved!.Dispose();
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, calls);
        var offered = new Lease(() => calls.Add(4));
        Assert.ThrowsExactly<ObjectDisposedException>(() => saved.RegisterCleanup(offered));
        Assert.AreEqual(3, calls.Count); offered.Dispose(); Assert.AreEqual(4, calls.Count);
    }

    [TestMethod]
    public void InitializerFailureAndThrowingCleanupReleaseAllNewLeasesAndPreserveOldTemplate()
    {
        using var owner = new DrawingTemplatedControl { Theme = null };
        var old = new DrawingPanel { Theme = null }; owner.Template = new DrawingControlTemplate(_ => old);
        var calls = new List<int>(); DrawingPanel? rejected = null;
        Assert.Throws<Exception>(() => owner.Template = new DrawingControlTemplate(_ => rejected = new DrawingPanel { Theme = null }, context =>
        {
            context.RegisterCleanup(new Lease(() => calls.Add(1)));
            context.RegisterCleanup(new Lease(() => { calls.Add(2); throw new InvalidOperationException("release"); }));
            throw new InvalidOperationException("initialize");
        }));
        CollectionAssert.AreEqual(new[] { 2, 1 }, calls);
        Assert.AreSame(old, owner.TemplateRoot); Assert.IsFalse(old.IsDisposed); Assert.IsTrue(rejected!.IsDisposed);
    }

    private sealed class ProbePicker : DrawingDatePicker { public DrawingPopup TestPopup => Popup; }
    // Reflection is test-only: assert retired private fields are not retained even when callbacks throw.
    private static T? Field<T>(object owner, Type type, string name) where T : class =>
        (T?)type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PickerRetirementClearsReferencesEvenWhenClosedThrows(bool replace)
    {
        using var scene = new DrawingScene(null); using var picker = new ProbePicker { Theme = null };
        scene.Children.Add(picker);
        var editor = new DrawingTextBox { Theme = null }; var toggle = new DrawingButton { Theme = null };
        picker.Template = Parts(("PART_TextBox", editor), ("PART_DropDownButton", toggle)); Layout(scene);
        picker.IsDropDownOpen = true; Assert.IsTrue(picker.TestPopup.IsOpen);
        picker.TestPopup.Closed += (_, _) => throw new InvalidOperationException("closed");
        var next = new DrawingTextBox { Theme = null };
        Assert.ThrowsExactly<InvalidOperationException>(() => picker.Template = replace ? Parts(("PART_TextBox", next)) : null);
        Assert.IsTrue(editor.IsDisposed); Assert.IsTrue(toggle.IsDisposed); Assert.IsFalse(picker.TestPopup.IsOpen);
        Assert.AreSame(replace ? next : null, Field<DrawingTextEditorSession>(picker, typeof(DrawingPickerBase), "_editorSession")?.Editor);
        Assert.IsNull(Field<DrawingButton>(picker, typeof(DrawingPickerBase), "_toggle"));
        if (replace) Assert.IsFalse(next.IsDisposed); else next.Dispose();
    }

    [TestMethod]
    public void TreeSelectRetirementClearsToggleWhenClosedThrows()
    {
        using var scene = new DrawingScene(null); using var owner = new DrawingTreeSelect { Theme = null };
        scene.Children.Add(owner); var toggle = new DrawingButton { Theme = null };
        owner.Template = Parts(("PART_DropDownButton", toggle)); Layout(scene);
        owner.IsDropDownOpen = true;
        var popup = Field<DrawingPopup>(owner, typeof(DrawingTreeSelect), "_popup")!;
        Assert.IsTrue(popup.IsOpen); popup.Closed += (_, _) => throw new InvalidOperationException("closed");
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = null);
        Assert.IsTrue(toggle.IsDisposed); Assert.IsNull(Field<DrawingButton>(owner, typeof(DrawingTreeSelect), "_toggle"));
    }

    [TestMethod]
    public void ComboDisposalFinishesTemplateAndListCleanupWhenClosedThrows()
    {
        using var scene = new DrawingScene(null); var owner = new DrawingComboBox { Theme = null, IsEditable = true };
        scene.Children.Add(owner); owner.ItemsSource = new[] { "one", "two" };
        var editor = new DrawingTextBox { Theme = null }; owner.Template = Parts(("PART_EditableTextBox", editor)); Layout(scene);
        owner.IsDropDownOpen = true;
        var popup = Field<DrawingPopup>(owner, typeof(DrawingComboBox), "_popup")!;
        var list = Field<DrawingListBox>(owner, typeof(DrawingComboBox), "_list")!;
        Assert.IsTrue(popup.IsOpen); popup.Closed += (_, _) => throw new InvalidOperationException("closed");
        Assert.Throws<Exception>(owner.Dispose);
        Assert.IsTrue(editor.IsDisposed); Assert.IsTrue(list.IsDisposed); Assert.IsTrue(popup.IsDisposed);
        Assert.IsNull(owner.TemplateRoot); Assert.IsNull(Field<DrawingTextEditorSession>(owner, typeof(DrawingComboBox), "_editorSession"));
        owner.Dispose();
    }

    [TestMethod]
    public void ContextMenuRetirementUnbindsBorrowedItemsWhenClosedThrows()
    {
        using var scene = new DrawingScene(null); using var target = new DrawingButton { Theme = null };
        using var owner = new DrawingContextMenu { Theme = null }; using var item = new DrawingMenuItem { Theme = null, Header = "borrowed" };
        scene.Children.Add(target); owner.Items.Add(item);
        var presenter = new DrawingMenuPresenter { Theme = null };
        owner.Template = Parts(("PART_ItemsPresenter", presenter)); Layout(scene);
        Assert.IsTrue(owner.Open(target)); owner.Closed += (_, _) => throw new InvalidOperationException("closed");
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = null);
        Assert.IsTrue(presenter.IsDisposed); Assert.IsNull(Field<DrawingPresenterAttachment>(owner, typeof(DrawingContextMenu), "_presentation"));
        Assert.IsFalse(item.IsDisposed); Assert.IsNull(item.VisualParent); Assert.AreSame(owner, item.LogicalParent);
    }

    [TestMethod]
    public void MenuRetirementUnbindsBorrowedItemsWhenSubmenuClosedThrows()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu(); using var item = new DrawingMenuItem { Header = "parent" };
        using var child = new DrawingMenuItem { Header = "child" };
        item.Items.Add(child); menu.Items.Add(item); scene.Children.Add(menu); Layout(scene);
        item.IsSubMenuOpen = true;
        var popup = Field<DrawingPopup>(item, typeof(DrawingMenuItem), "_popup")!;
        Assert.IsTrue(popup.IsOpen); popup.Closed += (_, _) => throw new InvalidOperationException("closed");
        var retired = menu.TemplateRoot;
        Assert.Throws<Exception>(() => menu.Template = null);
        Assert.IsTrue(retired!.IsDisposed); Assert.IsNull(Field<DrawingPresenterAttachment>(menu, typeof(DrawingMenu), "_presentation"));
        Assert.IsFalse(item.IsDisposed); Assert.IsNull(item.VisualParent); Assert.AreSame(menu, item.LogicalParent);
    }
}
