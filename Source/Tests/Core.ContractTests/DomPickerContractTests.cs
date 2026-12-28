using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomPickerContractTests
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
        private DateTime? _date = new(2026, 11, 16); private TimeSpan? _time = new(13, 30, 0); private bool _open;
        public DateTime? Date { get => _date; set => SetProperty(ref _date, value); }
        public TimeSpan? Time { get => _time; set => SetProperty(ref _time, value); }
        public bool Open { get => _open; set => SetProperty(ref _open, value); }
    }
    private static DrawingDatePicker DateBox() => new() { Width = 320, CultureName = "en-US", DisplayDateStart = new(2026, 1, 1), DisplayDateEnd = new(2027, 12, 31), DisabledDate = static d => d.Day == 18 };
    private static DrawingTimePicker TimeBox() => new() { Width = 320, CultureName = "en-US", UseSeconds = true, MinuteIncrement = 5, SecondIncrement = 10, DisabledHours = static h => h == 14 };
    private static void Bind(DrawingPickerBase picker, Model model)
    {
        if (picker is DrawingDatePicker date) date.SetBinding(DrawingDatePicker.SelectedDateProperty, new TypedBinding<Model, DateTime?>(model, static m => m.Date, nameof(Model.Date), BindingMode.TwoWay, static (m, v) => m.Date = v));
        if (picker is DrawingTimePicker time) time.SetBinding(DrawingTimePicker.SelectedTimeProperty, new TypedBinding<Model, TimeSpan?>(model, static m => m.Time, nameof(Model.Time), BindingMode.TwoWay, static (m, v) => m.Time = v));
        picker.SetBinding(DrawingPickerBase.IsDropDownOpenProperty, new TypedBinding<Model, bool>(model, static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, v) => m.Open = v));
    }
    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        if (root is not IDrawingContainer container) yield break;
        foreach (var child in container.Children) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private sealed class CustomDate : DrawingDatePicker { }
    private sealed class CustomTime : DrawingTimePicker { }

    [TestMethod]
    public void StandardCompositesHaveDistinctStablePopupIdentitiesAndConservativeTemplateQualification()
    {
        var date = DateBox(); var calendar = new DrawingCalendarDatePicker { Width = 320 }; var time = TimeBox();
        using var f = new Fixture(date, calendar, time);
        foreach (var picker in new DrawingPickerBase[] { date, calendar, time }) Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker));
        var id = DomNativeControlPolicy.ComboPopupId(date); Assert.AreEqual(id, DomNativeControlPolicy.ComboPopupId(date));
        Assert.AreNotEqual(id, DomNativeControlPolicy.ComboPopupId(time)); Assert.AreNotEqual(id, DomNativeControlPolicy.ComboPopupId(calendar));
        using var customDate = new CustomDate(); using var customTime = new CustomTime();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(customDate)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(customTime));
        PickerAssist.SetPrefix(date, new DrawingTextBox { Text = "Independent editor" }); f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(date));
        time.Template = new DrawingControlTemplate(_ => new DrawingTextBox { IsPassword = true }, c => c.RegisterName("PART_TextBox", c.Root)); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(time));
    }
    [TestMethod]
    public void DateTextValueAndPopupBindingsRoundTripWithValidationAndEditorFocus()
    {
        var model = new Model(); var picker = DateBox(); Bind(picker, model); using var f = new Fixture(picker);
        var editor = (DrawingTextBox)picker.EditorPart!; Assert.IsTrue(picker.Focus()); Assert.AreSame(editor, f.Scene.FocusedElement); Assert.IsFalse(picker.IsTabStop);
        Assert.IsTrue(editor.SetSemanticText("2026-11-17")); f.Key(Key.Return); Assert.AreEqual(new DateTime(2026, 11, 17), model.Date);
        editor.SetSemanticText("2026-11-18"); f.Key(Key.Return); Assert.IsTrue(picker.HasInvalidText); Assert.AreEqual(new DateTime(2026, 11, 17), model.Date);
        f.Key(Key.Escape); Assert.AreEqual("2026-11-17", editor.Text);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); f.Key(Key.F4); Assert.IsTrue(model.Open); Assert.AreSame(picker.Calendar, f.Scene.FocusedElement);
        Assert.AreSame(picker, DomNativeControlPolicy.NativePickerPanelOwner(picker.Calendar));
        f.Key(Key.Right); Assert.AreEqual(new DateTime(2026, 11, 19), picker.PendingDate); Assert.AreEqual(new DateTime(2026, 11, 17), model.Date);
        f.Key(Key.Return); Assert.AreEqual(new DateTime(2026, 11, 19), model.Date); Assert.IsFalse(model.Open); Assert.AreSame(editor, f.Scene.FocusedElement);
        Assert.IsNull(DomNativeControlPolicy.NativePickerPanelOwner(picker.Calendar));
        model.Date = new(2026, 12, 5); f.Layout(); Assert.AreEqual("2026-12-05", editor.Text); model.Date = null; f.Layout(); Assert.AreEqual("", editor.Text);
    }
    [TestMethod]
    public void NativePickerErrorFollowsTheRegisteredEditorAcrossTemplateReplacement()
    {
        var picker = DateBox();
        using var f = new Fixture(picker);
        var previous = (DrawingTextBox)picker.EditorPart!;
        var source = new object();
        picker.SetValidationErrors(DrawingDatePicker.SelectedDateProperty, source, [new("The date was rejected.")]);
        Assert.AreEqual("The date was rejected.", DomNativeControlPolicy.EditorValidationMessage(previous));

        picker.Template = new DrawingControlTemplate(_ => new DrawingTextBox(), c => c.RegisterName("PART_TextBox", c.Root));
        f.Layout();
        var editor = (DrawingTextBox)picker.EditorPart!;
        Assert.AreNotSame(previous, editor);
        Assert.IsNull(DomNativeControlPolicy.EditorValidationMessage(previous));
        Assert.AreEqual("The date was rejected.", DomNativeControlPolicy.EditorValidationMessage(editor));
        picker.ClearValidationErrors(DrawingDatePicker.SelectedDateProperty, source);
        Assert.IsNull(DomNativeControlPolicy.EditorValidationMessage(editor));

        picker.Text = "not a date";
        Assert.IsFalse(picker.CommitText());
        Assert.AreEqual(DrawingControlText.Get(picker, "Property.InvalidDate"), DomNativeControlPolicy.EditorValidationMessage(editor));
        picker.Text = "2026-11-17";
        Assert.IsTrue(picker.CommitText());
        Assert.IsNull(DomNativeControlPolicy.EditorValidationMessage(editor));
    }

    [TestMethod]
    public void TabOrderVisitsEachCompositeEditorOnceInBothDirections()
    {
        var before = new DrawingButton { Content = "Before" }; var date = DateBox(); var time = TimeBox(); var after = new DrawingButton { Content = "After" };
        using var f = new Fixture(before, date, time, after); before.Focus();
        f.Key(Key.Tab); Assert.AreSame(date.EditorPart, f.Scene.FocusedElement);
        f.Key(Key.Tab); Assert.AreSame(time.EditorPart, f.Scene.FocusedElement);
        f.Key(Key.Tab); Assert.AreSame(after, f.Scene.FocusedElement);
        f.Key(Key.Tab, ModifierKeys.Shift); Assert.AreSame(time.EditorPart, f.Scene.FocusedElement);
        f.Key(Key.Tab, ModifierKeys.Shift); Assert.AreSame(date.EditorPart, f.Scene.FocusedElement);
        f.Key(Key.Tab, ModifierKeys.Shift); Assert.AreSame(before, f.Scene.FocusedElement);
    }
    [TestMethod]
    public void CalendarMapsOnlyItsRegisteredRetainedCellsAndWithdrawsInteractiveOrClosedRows()
    {
        var picker = DateBox(); picker.SelectedDate = new(2026, 11, 16); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); picker.IsDropDownOpen = true; f.Layout();
        var presenter = (DrawingCalendarPresenter)picker.Calendar.TemplateNameScope!.Find<IDrawingCalendarPresenter>("PART_Days")!;
        var cells = Descendants(presenter).OfType<DrawingCalendarDayButton>().ToArray(); Assert.HasCount(42, cells);
        var blocked = cells.Single(d => d.Date == new DateTime(2026, 11, 18)); Assert.IsFalse(blocked.IsInputEnabled); Assert.IsTrue(DomNativeControlPolicy.IsSupported(blocked));
        using var foreign = new DrawingCalendarDayButton(); Assert.IsFalse(presenter.OwnsCell(foreign)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(foreign));
        picker.Calendar.CellTemplate = new DrawingDataTemplate(_ => new DrawingTextBox { Text = "Interactive" }); f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(cells[15]));
        picker.Calendar.CellTemplate = null; picker.Calendar.DisplayMode = CalendarMode.Year; f.Layout();
        var period = Descendants(presenter).OfType<DrawingCalendarPeriodButton>().First(); Assert.IsTrue(presenter.OwnsCell(period)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(period));
        picker.IsDropDownOpen = false; Assert.IsFalse(DomNativeControlPolicy.IsSupported(period));
    }
    [TestMethod]
    public void TimeColumnsKeepPendingAndCommittedValuesSeparateAndReturnToTheRealEditor()
    {
        var model = new Model(); var picker = TimeBox(); Bind(picker, model); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); var editor = (DrawingTextBox)picker.EditorPart!; picker.Focus();
        editor.SetSemanticText("09:45:20"); f.Key(Key.Return); Assert.AreEqual(new TimeSpan(9, 45, 20), model.Time);
        model.Time = new(13, 30, 0); f.Key(Key.Down, ModifierKeys.Alt); Assert.IsTrue(model.Open);
        var body = (DrawingTimePickerPresenter)picker.DropDownContent!; Assert.AreSame(picker, DomNativeControlPolicy.NativePickerPanelOwner(body));
        var hour = body.TemplateNameScope!.Find<DrawingListBox>("PART_Hour")!; Assert.AreSame(hour, f.Scene.FocusedElement);
        Assert.AreSame(picker, DomNativeControlPolicy.NativeTimeColumnOwner(hour)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(hour));
        var row = (DrawingListBoxItem)hour.GetSemanticItem(hour.SelectedIndex)!; Assert.IsTrue(DomNativeControlPolicy.IsSupported(row));
        f.Key(Key.Down); Assert.AreEqual(new TimeSpan(15, 30, 0), picker.PendingTime); Assert.AreEqual(new TimeSpan(13, 30, 0), model.Time);
        f.Key(Key.Return); Assert.AreEqual(new TimeSpan(15, 30, 0), model.Time); Assert.IsFalse(model.Open); Assert.AreSame(editor, f.Scene.FocusedElement);
        Assert.IsNull(DomNativeControlPolicy.NativeTimeColumnOwner(hour)); model.Time = null; f.Layout(); Assert.AreEqual("", editor.Text);
    }
    [TestMethod, DataRow("24HourClock"), DataRow("12HourClock")]
    public void TimeColumnsExposeMatchingRealizedAndVirtualNamesIncludingDisabledOptions(string clock)
    {
        var picker = TimeBox(); picker.ClockIdentifier = clock; picker.SelectedTime = new(13, 30, 0);
        using var f = new Fixture(picker); picker.Focus(); f.Key(Key.F4);
        var body = (DrawingTimePickerPresenter)picker.DropDownContent!;
        foreach (var part in new[] { "PART_Hour", "PART_Minute", "PART_Second", "PART_PeriodList" })
        {
            var list = body.TemplateNameScope!.Find<DrawingListBox>(part)!;
            if (part == "PART_PeriodList" && clock == "24HourClock") continue;
            var realizedBefore = Descendants(list).OfType<DrawingListBoxItem>().Count();
            for (var index = 0; index < list.SemanticItemCount; index++)
            {
                Assert.IsTrue(list.TryGetSemanticVirtualItem(index, out var item));
                Assert.IsFalse(string.IsNullOrEmpty(item.Name));
            }
            Assert.AreEqual(realizedBefore, Descendants(list).OfType<DrawingListBoxItem>().Count());
            var row = (DrawingListBoxItem)list.GetSemanticItem(list.SelectedIndex)!;
            Assert.IsTrue(list.TryGetSemanticVirtualItem(list.SelectedIndex, out var selected));
            Assert.AreEqual(selected.Name, row.SemanticName);
            Assert.AreEqual(part switch { "PART_Hour" => clock == "12HourClock" ? "01" : "13", "PART_Minute" => "30", "PART_Second" => "00", _ => "PM" }, row.SemanticName);
        }
        if (clock == "24HourClock")
        {
            var hours = body.TemplateNameScope!.Find<DrawingListBox>("PART_Hour")!;
            Assert.IsTrue(hours.TryGetSemanticVirtualItem(14, out var disabled));
            Assert.AreEqual("14", disabled.Name); Assert.IsFalse(disabled.IsEnabled);
        }
    }
    [TestMethod, DataRow("24HourClock"), DataRow("12HourClock")]
    public void ImmediateTimeColumnsSupportBothClocksAndHideTheUnusedParts(string clock)
    {
        var picker = new DrawingTimePicker { Width = 320, ClockIdentifier = clock, UseSeconds = false, NeedConfirm = false, SelectedTime = new(13, 30, 0) };
        using var f = new Fixture(picker); Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); picker.Focus(); f.Key(Key.F4);
        var body = (DrawingTimePickerPresenter)picker.DropDownContent!;
        Assert.IsNull(DomNativeControlPolicy.NativeTimeColumnOwner(body.TemplateNameScope!.Find<DrawingListBox>("PART_Second")!));
        Assert.AreEqual(clock == "12HourClock", DomNativeControlPolicy.NativeTimeColumnOwner(body.TemplateNameScope.Find<DrawingListBox>("PART_PeriodList")!) is not null);
        f.Key(Key.Down); Assert.AreEqual(new TimeSpan(14, 30, 0), picker.SelectedTime); Assert.IsTrue(picker.IsDropDownOpen);
        f.Key(Key.Escape); Assert.IsFalse(picker.IsDropDownOpen); Assert.AreSame(picker.EditorPart, f.Scene.FocusedElement);
    }
    [TestMethod, DataRow(false), DataRow(true)]
    public void DisabledReadOnlyDetachedAndModifiedKeysCannotOpenOrKeepAnInteractivePanel(bool time)
    {
        DrawingPickerBase picker = time ? TimeBox() : DateBox(); using var f = new Fixture(picker);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(picker)); picker.IsEnabled = false;
        Assert.IsFalse(picker.SetSemanticExpanded(true)); Assert.IsFalse(((DrawingTextBox)picker.EditorPart!).SetSemanticText("blocked"));
        picker.IsEnabled = true; picker.IsReadOnly = true; Assert.IsFalse(picker.SetSemanticExpanded(true));
        Assert.IsFalse(((DrawingTextBox)picker.EditorPart).SetSemanticText("blocked")); picker.IsReadOnly = false; picker.Focus();
        foreach (var modifier in new[] { ModifierKeys.Alt, ModifierKeys.Ctrl, ModifierKeys.Shift })
        { var key = new KeyEventArgs(Key.F4, modifier); picker.OnKeyDown(key); Assert.IsFalse(key.Handled); Assert.IsFalse(picker.IsDropDownOpen); }
        f.Key(Key.F4); Assert.IsTrue(picker.IsDropDownOpen); f.Content.Children.Remove(picker); Assert.IsFalse(picker.IsDropDownOpen); Assert.IsFalse(picker.DropDownPopup.IsOpen);
        Assert.IsNull(DomNativeControlPolicy.NativePickerPanelOwner(picker.DropDownContent!));
    }
    [TestMethod]
    public void RetainedDateCellsAndVirtualTimeColumnsStayBoundedAcrossReopenCycles()
    {
        var date = DateBox(); date.SelectedDate = new(2026, 11, 16); var time = TimeBox(); time.SelectedTime = new(13, 30, 0);
        using var f = new Fixture(date, time); DomNativeControlPolicy.IsSupported(date); DomNativeControlPolicy.IsSupported(time);
        date.IsDropDownOpen = true; f.Layout(); var cells = Descendants(date.Calendar).OfType<DrawingCalendarDayButton>().ToArray(); date.IsDropDownOpen = false;
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 12; i++) { date.IsDropDownOpen = true; f.Layout(); date.IsDropDownOpen = false; time.IsDropDownOpen = true; f.Layout(); time.IsDropDownOpen = false; }
        watch.Stop(); var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        CollectionAssert.AreEqual(cells, Descendants(date.Calendar).OfType<DrawingCalendarDayButton>().ToArray());
        var rows = Descendants(time.DropDownContent!).OfType<DrawingListBoxItem>().Count(); Assert.IsLessThan(80, rows);
        Console.WriteLine($"Picker managed fixture: 12 date/time open-layout-close pairs {watch.Elapsed.TotalMilliseconds:F2} ms / {allocated} B; 42 retained date cells, {rows} realized time rows. Not browser/P95.");
    }
}
