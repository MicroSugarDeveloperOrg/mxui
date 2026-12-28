using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomDateRangeContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new() { Spacing = 8 };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(params DrawingElement[] controls)
        {
            foreach (var control in controls) Content.Children.Add(control);
            Scene.Content = Content; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key, ModifierKeys modifiers = ModifierKeys.None)
        { Scene.OnKeyDown(new(key, modifiers)); Scene.OnKeyUp(new(key, modifiers)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private sealed class Model : BindableObject
    {
        private DateTime? _start = new(2026, 11, 16), _end = new(2026, 11, 17);
        private DateRange? _range; private bool _open;
        public DateTime? Start { get => _start; set => SetProperty(ref _start, value); }
        public DateTime? End { get => _end; set => SetProperty(ref _end, value); }
        public DateRange? Range { get => _range; set => SetProperty(ref _range, value); }
        public bool Open { get => _open; set => SetProperty(ref _open, value); }
    }
    private static DrawingDateRangePicker Box() => new() { Width = 460, CultureName = "en-US", DisplayDateStart = new(2026, 1, 1), DisplayDateEnd = new(2027, 12, 31) };
    private static void Bind(DrawingDateRangePicker picker, Model model)
    {
        picker.SetBinding(DrawingDateRangePicker.StartDateProperty, new TypedBinding<Model, DateTime?>(model, static m => m.Start, nameof(Model.Start), BindingMode.TwoWay, static (m, v) => m.Start = v));
        picker.SetBinding(DrawingDateRangePicker.EndDateProperty, new TypedBinding<Model, DateTime?>(model, static m => m.End, nameof(Model.End), BindingMode.TwoWay, static (m, v) => m.End = v));
        picker.SetBinding(DrawingPickerBase.IsDropDownOpenProperty, new TypedBinding<Model, bool>(model, static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, v) => m.Open = v));
    }
    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        if (root is not IDrawingContainer container) yield break;
        foreach (var child in container.Children) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    [TestMethod]
    public void EndpointBindingsPreservePartialDatesAndSynchronizeTheAggregateInBothDirections()
    {
        var model = new Model(); var picker = Box(); Bind(picker, model); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker));
        Assert.AreEqual(new DateRange(model.Start!.Value, model.End!.Value), picker.SelectedRange);
        Assert.AreEqual("2026-11-16", picker.EditorPart!.Text); Assert.AreEqual("2026-11-17", picker.EndEditorPart!.Text);
        model.Start = null; f.Layout(); Assert.IsNull(picker.SelectedRange); Assert.AreEqual("", picker.EditorPart.Text); Assert.AreEqual("2026-11-17", picker.EndEditorPart.Text);
        model.End = null; f.Layout(); Assert.AreEqual("", picker.Text);
        model.Start = new(2026, 12, 5); model.End = new(2026, 12, 9); f.Layout();
        Assert.AreEqual(new DateRange(new(2026, 12, 5), new(2026, 12, 9)), picker.SelectedRange);
        picker.SelectedRange = new(new(2026, 11, 20), new(2026, 11, 22)); f.Layout();
        Assert.AreEqual(new DateTime(2026, 11, 20), model.Start); Assert.AreEqual(new DateTime(2026, 11, 22), model.End);
        picker.SelectedRange = null; f.Layout(); Assert.IsNull(model.Start); Assert.IsNull(model.End); Assert.AreEqual("", picker.Text);
    }
    [TestMethod]
    public void BothTextsCommitAtomicallyRejectReversedAndBlackoutRangesAndEscapeRestoresThem()
    {
        var model = new Model(); var picker = Box(); Bind(picker, model); picker.BlackoutDates.Add(new(new(2026, 11, 18), new(2026, 11, 18)));
        using var f = new Fixture(picker); var start = (DrawingTextBox)picker.EditorPart!; var end = (DrawingTextBox)picker.EndEditorPart!;
        start.Focus(); start.SetSemanticText("2026-11-21"); f.Key(Key.Return);
        Assert.IsTrue(picker.HasInvalidText); Assert.AreEqual(new DateTime(2026, 11, 16), model.Start);
        end.Focus(); end.SetSemanticText("2026-11-23"); f.Key(Key.Return);
        Assert.IsFalse(picker.HasInvalidText); Assert.AreEqual(new DateTime(2026, 11, 21), model.Start); Assert.AreEqual(new DateTime(2026, 11, 23), model.End);
        start.Focus(); start.SetSemanticText("2026-11-17"); f.Key(Key.Return); Assert.IsTrue(picker.HasInvalidText);
        f.Key(Key.Escape); Assert.AreEqual("2026-11-21", start.Text); Assert.AreEqual("2026-11-23", end.Text);
        start.SetSemanticText("invalid .. date"); f.Key(Key.Return); Assert.IsTrue(picker.HasInvalidText);
        Assert.AreEqual("invalid .. date", start.Text); Assert.AreEqual("2026-11-23", end.Text);
        f.Key(Key.Escape); Assert.AreEqual("2026-11-21", start.Text); Assert.AreEqual("2026-11-23", end.Text);
        end.Focus(); end.SetSemanticText(""); f.Key(Key.Return); Assert.IsNull(model.End); Assert.IsNull(picker.SelectedRange); Assert.AreEqual(new DateTime(2026, 11, 21), model.Start);
    }
    [TestMethod]
    public void TabVisitsBothEditorsExactlyOnceAndDoesNotCommitBetweenThem()
    {
        var before = new DrawingButton { Content = "Before" }; var picker = Box(); var after = new DrawingButton { Content = "After" };
        picker.SelectedRange = new(new(2026, 11, 16), new(2026, 11, 17)); using var f = new Fixture(before, picker, after);
        before.Focus(); f.Key(Key.Tab); Assert.AreSame(picker.EditorPart, f.Scene.FocusedElement);
        ((DrawingTextBox)picker.EditorPart!).SetSemanticText("2026-12-05");
        f.Key(Key.Tab); Assert.AreSame(picker.EndEditorPart, f.Scene.FocusedElement); Assert.IsFalse(picker.HasInvalidText); Assert.AreEqual(new DateTime(2026, 11, 16), picker.StartDate);
        ((DrawingTextBox)picker.EndEditorPart!).SetSemanticText("2026-12-09");
        f.Key(Key.Tab); Assert.AreSame(after, f.Scene.FocusedElement); Assert.AreEqual(new DateTime(2026, 12, 5), picker.StartDate);
        f.Key(Key.Tab, ModifierKeys.Shift); Assert.AreSame(picker.EndEditorPart, f.Scene.FocusedElement);
        f.Key(Key.Tab, ModifierKeys.Shift); Assert.AreSame(picker.EditorPart, f.Scene.FocusedElement);
        f.Key(Key.Tab, ModifierKeys.Shift); Assert.AreSame(before, f.Scene.FocusedElement);
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void CalendarCommitsTwoClicksAndReturnsToTheOpeningEditor(bool fromEnd)
    {
        var model = new Model(); var picker = Box(); Bind(picker, model); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker));
        var origin = fromEnd ? picker.EndEditorPart! : picker.EditorPart!; origin.Focus(); f.Key(Key.F4); Assert.IsTrue(model.Open);
        Assert.AreSame(picker.Calendar, f.Scene.FocusedElement); Assert.AreSame(picker, DomNativeControlPolicy.NativePickerPanelOwner(picker.Calendar));
        var cells = Descendants(picker.Calendar).OfType<DrawingCalendarDayButton>().ToArray(); Assert.HasCount(42, cells);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(cells.First()));
        cells.Single(cell => cell.Date == new DateTime(2026, 11, 19)).OnClick(); Assert.AreEqual(new DateTime(2026, 11, 16), model.Start); Assert.IsTrue(model.Open);
        cells.Single(cell => cell.Date == new DateTime(2026, 11, 21)).OnClick(); f.Layout();
        Assert.AreEqual(new DateTime(2026, 11, 19), model.Start); Assert.AreEqual(new DateTime(2026, 11, 21), model.End); Assert.IsFalse(model.Open);
        Assert.AreSame(origin, f.Scene.FocusedElement); Assert.HasCount(3, picker.Calendar.SelectedDates);
        f.Key(Key.Down, ModifierKeys.Alt); cells.Single(cell => cell.Date == new DateTime(2026, 11, 24)).OnClick(); f.Key(Key.Escape);
        Assert.AreSame(origin, f.Scene.FocusedElement); Assert.AreEqual(new DateTime(2026, 11, 19), picker.StartDate);
        f.Key(Key.F4); cells.Single(cell => cell.Date == new DateTime(2026, 11, 25)).OnClick(); Assert.IsTrue(model.Open, "Cancelled anchor cannot complete a subsequent range.");
    }
    [TestMethod]
    public void CalendarKeyboardSkipsDisabledDateAndCannotCommitAcrossBlackout()
    {
        var picker = Box(); picker.SelectedRange = new(new(2026, 11, 16), new(2026, 11, 17)); picker.BlackoutDates.Add(new(new(2026, 11, 18), new(2026, 11, 18)));
        using var f = new Fixture(picker); picker.EndEditorPart!.Focus(); f.Key(Key.F4);
        picker.Calendar.SelectDate(new(2026, 11, 17)); f.Key(Key.Right); Assert.AreEqual(new DateTime(2026, 11, 19), picker.Calendar.DisplayDate);
        f.Key(Key.Return); Assert.IsTrue(picker.IsDropDownOpen); Assert.AreEqual(new DateTime(2026, 11, 16), picker.StartDate);
        f.Key(Key.Escape); f.Key(Key.F4); picker.Calendar.SelectDate(new(2026, 11, 19)); f.Key(Key.Right); f.Key(Key.Return);
        Assert.IsFalse(picker.IsDropDownOpen); Assert.AreEqual(new DateRange(new(2026, 11, 19), new(2026, 11, 20)), picker.SelectedRange);
        Assert.AreSame(picker.EndEditorPart, f.Scene.FocusedElement);
    }
    [TestMethod]
    public void AggregateBindingStillWorksAndDisabledReadOnlyDetachAndTemplateRetirementWithdrawBothEditors()
    {
        var model = new Model { Range = new(new(2026, 11, 16), new(2026, 11, 17)) }; var picker = Box();
        picker.SetBinding(DrawingDateRangePicker.SelectedRangeProperty, new TypedBinding<Model, DateRange?>(model, static m => m.Range, nameof(Model.Range), BindingMode.TwoWay, static (m, v) => m.Range = v));
        using var f = new Fixture(picker); var oldEnd = (DrawingTextBox)picker.EndEditorPart!;
        picker.IsEnabled = false; Assert.IsFalse(oldEnd.SetSemanticText("2026-11-23")); Assert.IsFalse(picker.SetSemanticExpanded(true)); Assert.IsFalse(picker.ClearCommand.CanExecute(null));
        picker.IsEnabled = true; picker.IsReadOnly = true; Assert.IsTrue(oldEnd.IsReadOnly); Assert.IsFalse(picker.SetSemanticExpanded(true));
        picker.IsReadOnly = false; oldEnd.Focus(); f.Key(Key.F4); picker.IsReadOnly = true; Assert.IsFalse(picker.IsDropDownOpen);
        picker.IsReadOnly = false; Assert.IsTrue(picker.Clear()); Assert.IsNull(model.Range);
        picker.Template = new DrawingControlTemplate(_ => new DrawingTextBox(), c => c.RegisterName("PART_TextBox", c.Root)); f.Layout();
        Assert.IsNull(picker.EndEditorPart); Assert.IsFalse(DomNativeControlPolicy.IsSupported(picker));
        var retained = picker.Text; oldEnd.Text = "retired"; Assert.AreEqual(retained, picker.Text);
        ((DrawingTextBox)picker.EditorPart!).SetSemanticText("2026-11-20 .. 2026-11-22"); Assert.IsTrue(picker.CommitText()); Assert.AreEqual(new DateTime(2026, 11, 20), model.Range!.Value.Start);
        picker.IsDropDownOpen = true; f.Content.Children.Remove(picker); Assert.IsFalse(picker.IsDropDownOpen); Assert.IsFalse(picker.DropDownPopup.IsOpen);
    }
    private sealed class CustomRange : DrawingDateRangePicker { }
    [TestMethod]
    public void QualificationRejectsCustomInteractiveAndPasswordPartsAndFormatChangesReachBothInputs()
    {
        var picker = Box(); picker.SelectedRange = new(new(2026, 11, 16), new(2026, 11, 17)); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); picker.FormatString = "dd/MM/yyyy"; f.Layout();
        Assert.AreEqual("16/11/2026", picker.EditorPart!.Text); Assert.AreEqual("17/11/2026", picker.EndEditorPart!.Text);
        ((DrawingTextBox)picker.EndEditorPart).IsPassword = true; Assert.IsFalse(DomNativeControlPolicy.IsSupported(picker));
        ((DrawingTextBox)picker.EndEditorPart).IsPassword = false; PickerAssist.SetPrefix(picker, new DrawingTextBox()); f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(picker));
        using var custom = new CustomRange(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom));
    }
    [TestMethod]
    public void ReopeningKeepsTheSameBoundedCalendarCells()
    {
        var picker = Box(); picker.SelectedRange = new(new(2026, 11, 16), new(2026, 11, 17)); using var f = new Fixture(picker);
        DomNativeControlPolicy.IsSupported(picker); picker.IsDropDownOpen = true; f.Layout(); var cells = Descendants(picker.Calendar).OfType<DrawingCalendarDayButton>().ToArray(); picker.IsDropDownOpen = false;
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = System.Diagnostics.Stopwatch.StartNew();
        for (var index = 0; index < 12; index++) { picker.IsDropDownOpen = true; f.Layout(); picker.IsDropDownOpen = false; }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        CollectionAssert.AreEqual(cells, Descendants(picker.Calendar).OfType<DrawingCalendarDayButton>().ToArray());
        Console.WriteLine($"Range managed fixture: 12 open-layout-close cycles {timer.Elapsed.TotalMilliseconds:F2} ms / {bytes} B; same 42 date cells. Not browser/P95.");
    }
}
