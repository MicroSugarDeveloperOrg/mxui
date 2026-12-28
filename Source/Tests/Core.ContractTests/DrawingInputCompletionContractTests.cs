using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingInputCompletionContractTests
{
    public TestContext TestContext { get; set; } = null!;
    [TestMethod]
    public void NewInteractiveControlsStayLooklessAndHandlerFree()
    {
        var controls = new DrawingTemplatedControl[] { new DrawingSwitch(), new DrawingRepeatButton(), new DrawingThumb(), new DrawingScrollBar(),
            new DrawingNumericUpDown(), new DrawingCalendar(), new DrawingDatePicker(), new DrawingCalendarDatePicker(), new DrawingTimePicker() };
        try { foreach (var control in controls) { Assert.IsNull(control.Template); Assert.IsNull(control.Background); Assert.IsFalse(control is IVirtualView); } }
        finally { foreach (var control in controls) control.Dispose(); }
    }
    [TestMethod]
    public void SwitchKeepsBindingAndMountedTemplateAcrossInputLoadingAndThemeChanges()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var sample = new RenderSampleSwitch();
        scene.Children.Add(sample); scene.Arrange(new Rect(0, 0, 400, 600));
        var control = sample.PrimarySwitch; var root = control.TemplateRoot; Assert.IsNotNull(root);
        var model = (RenderSampleSwitchModel)sample.DataContext!;
        control.OnClick(); Assert.AreEqual(false, model.Checked); model.Checked = true; Assert.AreEqual(true, control.IsChecked);
        control.IsThreeState = true; control.OnClick(); Assert.AreEqual(false, control.IsChecked); control.OnClick(); Assert.AreEqual(true, control.IsChecked);
        control.IsLoading = true; control.OnClick(); Assert.AreEqual(true, control.IsChecked); Assert.IsFalse(control.InvokeSemantic());
        control.IsLoading = false; sample.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreSame(root, control.TemplateRoot);
        Assert.AreEqual(BindingMode.TwoWay, DrawingToggleButton.IsCheckedProperty.DefaultBindingMode);
    }
    [TestMethod]
    [DataRow(Key.Space)] [DataRow(Key.Enter)]
    public void RepeatKeyboardActivatesOncePerFrameAndNeverAgainOnRelease(Key key)
    {
        using var button = new DrawingRepeatButton { Delay = 100, Interval = 50 }; var count = 0; button.Click += (_, _) => count++;
        button.OnGotFocus(EventArgs.Empty); button.OnKeyDown(new(key)); Assert.AreEqual(1, count);
        button.AdvanceRepeat(TimeSpan.FromMilliseconds(99)); Assert.AreEqual(1, count);
        button.AdvanceRepeat(TimeSpan.FromSeconds(30)); Assert.AreEqual(2, count, "No catch-up click storm.");
        button.OnKeyDown(new(key, isRepeat: true)); Assert.AreEqual(2, count);
        button.OnKeyUp(new(key)); button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(2, count);
    }
    [TestMethod]
    public void RepeatPointerIgnoresForeignReleaseAndStopsOnDisableOrDetach()
    {
        using var scene = new DrawingScene(null); using var button = new DrawingRepeatButton { Delay = 0 }; scene.Children.Add(button);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        button.Arrange(new Rect(0, 0, 80, 40)); var count = 0; button.Click += (_, _) => count++;
        button.OnPointerPressed(Pointer(PointerPhase.Pressed, 2, 10, 10)); Assert.AreEqual(1, count);
        button.OnPointerReleased(Pointer(PointerPhase.Released, 3, 10, 10)); button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(2, count);
        button.IsEnabled = false; button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(2, count);
        button.IsEnabled = true; button.OnPointerPressed(Pointer(PointerPhase.Pressed, 2, 10, 10)); Assert.AreEqual(3, count, "Re-press"); scene.Children.Remove(button);
        Assert.AreEqual(3, count, "Removal must not activate.");
        button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(3, count);
    }
    [TestMethod]
    public void RepeatKeyboardIgnoresAnotherKeysReleaseAndPointerCanReenter()
    {
        using var button = new DrawingRepeatButton { Delay = 0 }; var count = 0; button.Click += (_, _) => count++;
        button.OnGotFocus(EventArgs.Empty); button.OnKeyDown(new(Key.Enter)); button.OnKeyUp(new(Key.Space)); button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(2, count);
        button.OnKeyUp(new(Key.Enter)); button.Arrange(new Rect(0, 0, 80, 40));
        button.OnPointerPressed(Pointer(PointerPhase.Pressed, 2, 10, 10)); Assert.AreEqual(3, count);
        button.OnPointerMoved(Pointer(PointerPhase.Moved, 2, 100, 10)); button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(3, count);
        button.OnPointerMoved(Pointer(PointerPhase.Moved, 2, 10, 10)); button.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(4, count);
        button.OnPointerReleased(Pointer(PointerPhase.Released, 2, 10, 10)); Assert.AreEqual(4, count);
    }
    private static PointerEventArgs Pointer(PointerPhase phase, int id, double x, double y) => new(phase, PointerDeviceType.Touch) { PointerId = id, X = x, Y = y };
    [TestMethod]
    public void ThumbUsesParentCoordinatesWhileMovedAndCancelsExactlyOnce()
    {
        using var thumb = new DrawingThumb(); thumb.Arrange(new Rect(10, 20, 30, 30));
        var deltas = new List<double>(); var completed = new List<DragCompletedEventArgs>();
        thumb.DragDelta += (_, e) => deltas.Add(e.HorizontalChange); thumb.DragCompleted += (_, e) => completed.Add(e);
        thumb.OnPointerPressed(Pointer(PointerPhase.Pressed, 7, 5, 5));
        thumb.OnPointerMoved(Pointer(PointerPhase.Moved, 8, 20, 5)); Assert.AreEqual(0, deltas.Count);
        thumb.OnPointerMoved(Pointer(PointerPhase.Moved, 7, 15, 5)); thumb.Arrange(new Rect(20, 20, 30, 30));
        thumb.OnPointerMoved(Pointer(PointerPhase.Moved, 7, 15, 5)); CollectionAssert.AreEqual(new[] { 10d, 10d }, deltas);
        thumb.IsEnabled = false; thumb.CancelDrag(); Assert.AreEqual(1, completed.Count); Assert.IsTrue(completed[0].Canceled);
        Assert.AreEqual(20d, completed[0].HorizontalChange);
    }
    [TestMethod]
    public void ScrollbarUsesTopToBottomValuesViewportThumbAndDirectionKeys()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingScrollBar { Orientation = Orientation.Vertical, Maximum = 100, ViewportSize = 100, Width = 12, Height = 200, Value = 50 };
        scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 300, 400)); bar.Arrange(new Rect(0, 0, 12, 200));
        var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track"); Assert.AreEqual(track.LayoutRect.Height / 2, track.ThumbDiameter);
        bar.OnGotFocus(EventArgs.Empty); bar.OnKeyDown(new(Key.Down)); Assert.AreEqual(51d, bar.Value);
        bar.OnKeyDown(new(Key.Up)); Assert.AreEqual(50d, bar.Value);
        bar.ViewportSize = 0; Assert.AreEqual(12d, track.ThumbDiameter);
    }
    [TestMethod]
    public void ScrollbarOffCenterGripReachesBothEndsAndPreservesPixelGripAfterResize()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingScrollBar { Width = 400, Height = 12, Maximum = 1000, ViewportSize = 200 };
        scene.Children.Add(bar); bar.Arrange(new Rect(0, 0, 400, 12));
        var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
        foreach (var orientation in new[] { Orientation.Horizontal, Orientation.Vertical })
        {
            bar.Orientation = orientation; bar.Width = orientation == Orientation.Horizontal ? 400 : 12; bar.Height = orientation == Orientation.Horizontal ? 12 : 400;
            bar.Arrange(new Rect(0, 0, bar.Width, bar.Height));
            foreach (var reversed in new[] { false, true })
            foreach (var grip in new[] { -.4, .4 })
            {
                bar.IsDirectionReversed = reversed; bar.Value = 500;
                var center = 200d; var position = center + track.ThumbDiameter * grip;
                PointerEventArgs At(PointerPhase phase, double coordinate) => new(phase, PointerDeviceType.Mouse)
                { PointerId = 83, X = orientation == Orientation.Horizontal ? coordinate : 6, Y = orientation == Orientation.Vertical ? coordinate : 6, Button = MouseButton.Left };
                bar.OnPointerPressed(At(PointerPhase.Pressed, position)); Assert.IsTrue(bar.IsDragging);
                bar.OnPointerMoved(At(PointerPhase.Moved, 400));
                Assert.AreEqual(reversed ? 0d : 1000d, bar.Value, .001, "An off-center grab must not get stuck before the far endpoint.");
                bar.OnPointerMoved(At(PointerPhase.Moved, 0));
                Assert.AreEqual(reversed ? 1000d : 0d, bar.Value, .001);
                bar.OnPointerReleased(At(PointerPhase.Released, 400));
                Assert.AreEqual(reversed ? 0d : 1000d, bar.Value, .001, "Release coordinates complete the final movement.");
            }
            bar.IsDirectionReversed = false; bar.Value = 500; var pixelGrip = track.ThumbDiameter / 4;
            PointerEventArgs AtResize(PointerPhase phase, double coordinate) => new(phase, PointerDeviceType.Mouse)
            { PointerId = 84, X = orientation == Orientation.Horizontal ? coordinate : 6, Y = orientation == Orientation.Vertical ? coordinate : 6, Button = MouseButton.Left };
            bar.OnPointerPressed(AtResize(PointerPhase.Pressed, 200 + pixelGrip));
            bar.Width = orientation == Orientation.Horizontal ? 800 : 12; bar.Height = orientation == Orientation.Vertical ? 800 : 12;
            bar.Arrange(new Rect(0, 0, bar.Width, bar.Height));
            bar.ViewportSize = 400; bar.Arrange(new Rect(0, 0, bar.Width, bar.Height));
            bar.OnPointerMoved(AtResize(PointerPhase.Moved, 400 + pixelGrip)); Assert.AreEqual(500d, bar.Value, .001, "The grip offset is in pixels, not in the old travel fraction.");
            bar.OnPointerReleased(AtResize(PointerPhase.Released, 0)); Assert.AreEqual(0d, bar.Value, .001);
            bar.ViewportSize = 200;
        }
    }
    [TestMethod]
    public void NumericTextPreservesInvalidInputAndClampsDecimalWithoutOverflow()
    {
        using var number = new DrawingNumericUpDown { CultureName = "en-US", Minimum = -10, Maximum = 10, Increment = .25m, Value = 1m, FormatString = "F2" };
        number.Text = "1.75"; Assert.IsTrue(number.CommitText()); Assert.AreEqual(1.75m, number.Value); number.Spin(1); Assert.AreEqual(2m, number.Value);
        number.Text = "not a number"; Assert.IsFalse(number.CommitText()); Assert.IsTrue(number.HasInvalidText); Assert.AreEqual(2m, number.Value);
        number.Text = ""; Assert.IsTrue(number.CommitText()); Assert.IsNull(number.Value);
        number.Text = "100"; Assert.IsTrue(number.CommitText()); Assert.AreEqual(10m, number.Value); Assert.AreEqual("10.00", number.Text);
        number.IsReadOnly = true; number.Spin(-1); Assert.AreEqual(10m, number.Value);
        using var extreme = new DrawingNumericUpDown { Value = decimal.MaxValue }; extreme.Spin(1); Assert.AreEqual(decimal.MaxValue, extreme.Value);
    }
    [TestMethod]
    public void NumericRangeReCoercionPreservesStyleAndRetainedEditor()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var number = new DrawingNumericUpDown();
        var token = new object(); number.SetValueFromProvider(DrawingNumericUpDown.ValueProperty, (decimal?)80m, BindableValuePriority.Style, token);
        number.Maximum = 20; Assert.AreEqual(20m, number.Value); Assert.AreEqual(ValueSource.Style, number.GetValueSource(DrawingNumericUpDown.ValueProperty));
        scene.Children.Add(number); var root = number.TemplateRoot; var editor = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        editor.Text = "12.5"; Assert.IsTrue(number.CommitText()); Assert.AreEqual(12.5m, number.Value); Assert.AreSame(root, number.TemplateRoot);
        var up = number.TemplateNameScope.Get<DrawingRepeatButton>("PART_IncreaseButton"); up.OnClick(); Assert.AreEqual(13.5m, number.Value);
    }
    [TestMethod]
    public void NumericSpinPublishesSettledDigitsOnceAndKeepsPendingValidationAndLimits()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var number = new DrawingNumericUpDown { Value = 10, Minimum = 0, Maximum = 59, FormatString = "00", CultureName = "en-US" };
        scene.Children.Add(number); scene.Arrange(new Rect(0, 0, 300, 200));
        scene.OnLoaded();
        var editor = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox"); var root = number.TemplateRoot;
        var notices = 0; var changes = 0;
        number.ValueChanged += (_, _) => { changes++; Assert.AreEqual(number.Text, editor.Text); };
        scene.Invalidated += (_, _) => { notices++; Assert.AreEqual(number.Text, editor.Text); };
        for (var i = 0; i < 12; i++)
        {
            notices = 0; number.Spin(1);
            Assert.AreEqual((decimal?)(11 + i), number.Value); Assert.AreEqual((11 + i).ToString("00"), editor.Text);
            Assert.IsTrue(notices <= 1, "One spin publishes one settled scene, not each intermediate part update.");
        }
        Assert.AreEqual(12, changes); Assert.AreSame(root, number.TemplateRoot);
        editor.Text = "40"; number.Spin(1); Assert.AreEqual(41m, number.Value);
        editor.Text = "invalid"; number.Spin(1); Assert.AreEqual(41m, number.Value); Assert.AreEqual("invalid", editor.Text); Assert.IsTrue(number.HasInvalidText);
        editor.Text = "58"; number.Spin(1); Assert.AreEqual(59m, number.Value);
        Assert.IsFalse(number.TemplateNameScope.Get<DrawingRepeatButton>("PART_IncreaseButton").IsEnabled);
        number.Spin(1); Assert.AreEqual(59m, number.Value); Assert.AreEqual("59", editor.Text);
        number.Spin(-1); Assert.AreEqual(58m, number.Value); Assert.IsFalse(number.HasInvalidText);
    }
    [TestMethod]
    public void TimeSpinnerHoldStopsAtLimitWithoutDelayedOrReleaseActivation()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { SelectedTime = new TimeSpan(22, 30, 0), Width = 200, Height = 32 };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 500, 400)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        picker.IsDropDownOpen = true;
        var presenter = (DrawingTimePickerPresenter)picker.LogicalChildren.OfType<DrawingPopup>().Single().Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(presenter);
        var hour = presenter.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Hour");
        var up = hour.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton");
        var down = hour.TemplateNameScope.Get<DrawingRepeatButton>("PART_DecreaseButton");
        var editor = hour.TemplateNameScope.Get<DrawingTextBox>("PART_TextBox");
        scene.UpdateLayout();
        up.OnPointerPressed(Pointer(PointerPhase.Pressed, 2, 5, 5));
        Assert.AreEqual(23m, hour.Value); Assert.AreEqual("23", editor.Text); Assert.IsFalse(up.IsEnabled);
        up.AdvanceRepeat(TimeSpan.FromSeconds(10)); up.OnPointerReleased(Pointer(PointerPhase.Released, 2, 5, 5));
        Assert.AreEqual(23m, hour.Value);
        down.Delay = 0; down.OnPointerPressed(Pointer(PointerPhase.Pressed, 2, 5, 5)); Assert.AreEqual("22", editor.Text);
        down.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual("21", editor.Text);
        down.OnPointerReleased(Pointer(PointerPhase.Released, 2, 5, 5)); down.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(21m, hour.Value);
        Assert.AreEqual(new TimeSpan(22, 30, 0), picker.SelectedTime);
        picker.IsDropDownOpen = false;
    }
    [TestMethod]
    public void TimePopupRoutedSpinnerClicksKeepPopupOpenUntilExplicitDismissalOrSceneFocusLoss()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { SelectedTime = new TimeSpan(10, 20, 0), Width = 200, Height = 32 };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 600, 500));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); picker.IsDropDownOpen = true;
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        var presenter = (DrawingTimePickerPresenter)popup.Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(presenter);
        var hour = presenter.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Hour");
        var editor = hour.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox");
        var up = hour.TemplateNameScope.Get<DrawingRepeatButton>("PART_IncreaseButton");
        var down = hour.TemplateNameScope.Get<DrawingRepeatButton>("PART_DecreaseButton");
        Assert.IsTrue(editor.IsFocused);
        void Click(DrawingRepeatButton button)
        {
            scene.OnPointerMoved(Pointer(PointerPhase.Moved, 1, 0, 0));
            scene.UpdateLayout();
            var bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
            var x = bounds.X + bounds.Width / 2; var y = bounds.Y + bounds.Height / 2;
            Assert.IsTrue(DrawingInputOwnership.BelongsTo(scene.HitTest(new Point(x, y)), button), "Hit the projected spinner button, including popup transforms.");
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 1, x, y));
            scene.OnPointerReleased(Pointer(PointerPhase.Released, 1, x, y));
            Assert.IsTrue(scene.IsFocused); Assert.IsTrue(picker.IsDropDownOpen); Assert.IsTrue(popup.IsOpen);
        }
        for (var i = 0; i < 5; i++)
        {
            editor.Focus(); Click(up); Assert.AreEqual(11m, hour.Value); Assert.AreEqual("11", editor.Text);
            editor.Focus(); Click(down); Assert.AreEqual(10m, hour.Value); Assert.AreEqual("10", editor.Text);
        }
        scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(popup.IsOpen);
        picker.IsDropDownOpen = true;
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 1, 550, 450));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 1, 550, 450));
        Assert.IsFalse(popup.IsOpen, "Outside clicks still light-dismiss the popup.");
        picker.IsDropDownOpen = true;
        scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(picker.IsDropDownOpen); Assert.IsFalse(popup.IsOpen);
    }
    [TestMethod]
    public void SceneKeyboardRoutesEachOwnerAndNestedEditorExactlyOnce()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var number = new DrawingNumericUpDown { Value = 1m, Width = 180, Height = 32 };
        using var date = new DrawingDatePicker { Width = 180, Height = 32 };
        scene.Children.Add(number); scene.Children.Add(date); scene.Arrange(new Rect(0, 0, 500, 500));
        number.Arrange(new Rect(0, 0, 180, 32)); date.Arrange(new Rect(0, 80, 180, 32)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(number.Focus()); scene.OnKeyDown(new(Key.Up)); Assert.AreEqual(2m, number.Value);
        Assert.IsTrue(number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox").Focus());
        scene.OnKeyDown(new(Key.Up)); Assert.AreEqual(3m, number.Value);
        Assert.IsTrue(date.Focus()); scene.OnKeyDown(new(Key.F4)); Assert.IsTrue(date.IsDropDownOpen);
        var route = new List<string>();
        void Trace(DrawingRoutedEventDelivery step)
            => route.Add(step.Origin.GetType().Name + " -> " + step.Current.GetType().Name + ": " + step.Handled);
        DrawingDiagnostics.RoutedEventDelivered += Trace;
        try { scene.OnKeyDown(new(Key.F4)); }
        finally { DrawingDiagnostics.RoutedEventDelivered -= Trace; }
        Assert.IsFalse(date.IsDropDownOpen, string.Join("; ", route));
        Assert.IsTrue(date.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox").Focus());
        scene.OnKeyDown(new(Key.F4)); Assert.IsTrue(date.IsDropDownOpen); scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(date.IsDropDownOpen);
    }
    [TestMethod]
    public void CalendarMonthNavigationReusesExactlyFortyTwoCellsAndBoundaryYears()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2024, 2, 1), FirstDayOfWeek = DayOfWeek.Monday };
        scene.Children.Add(calendar); var part = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days");
        var cells = part.Children.OfType<DrawingCalendarDayButton>().ToArray(); Assert.AreEqual(42, cells.Length);
        Assert.AreEqual(new DateTime(2024, 1, 29), cells[0].Date); Assert.AreEqual("29", cells[0].Content);
        var root = calendar.TemplateRoot; var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 24; i++) calendar.MoveMonth(i % 2 == 0 ? 1 : -1);
        watch.Stop(); TestContext.WriteLine($"24 alternating month changes: {watch.Elapsed.TotalMilliseconds:F3} ms; extra day nodes=0.");
        Assert.AreSame(root, calendar.TemplateRoot); CollectionAssert.AreEqual(cells, part.Children.OfType<DrawingCalendarDayButton>().ToArray());
        calendar.FirstDayOfWeek = DayOfWeek.Sunday; calendar.DisplayDate = DateTime.MinValue; Assert.IsNull(cells[0].Date);
        calendar.DisplayDate = DateTime.MaxValue.Date; Assert.IsTrue(cells.Any(c => c.Date is null));
    }
    [TestMethod]
    public void CalendarSelectionKeyboardBlackoutsAndLocalCultureAreBounded()
    {
        using var calendar = new DrawingCalendar { CultureName = "zh-CN", DisplayDateStart = new DateTime(2026, 10, 1), DisplayDateEnd = new DateTime(2026, 10, 31), SelectedDate = new DateTime(2026, 10, 5) };
        calendar.BlackoutDates.Add(DateRange.Parse("2026-10-06..2026-10-08")); calendar.OnKeyDown(new(Key.Right)); Assert.AreEqual(new DateTime(2026, 10, 9), calendar.SelectedDate);
        Assert.IsFalse(calendar.SelectDate(new DateTime(2026, 10, 7))); Assert.IsFalse(calendar.SelectDate(new DateTime(2026, 11, 1)));
        calendar.BlackoutDates.Add(DateRange.Parse("2026-10-09")); Assert.IsNull(calendar.SelectedDate);
        calendar.DisplayDate = new DateTime(2028, 1, 1); Assert.AreEqual(new DateTime(2026, 10, 31), calendar.DisplayDate);
    }
    [TestMethod]
    public void GregorianDatesKeepBoundaryYearsUnderNonGregorianDefaultCultures()
    {
        using var calendar = new DrawingCalendar { CultureName = "ar-SA", DisplayDate = DateTime.MinValue };
        Assert.IsTrue(calendar.MonthText.Length > 0); calendar.DisplayDate = DateTime.MaxValue.Date;
        using var picker = new DrawingDatePicker { CultureName = "ar-SA", SelectedDate = DateTime.MinValue, FormatString = "yyyy-MM-dd" };
        Assert.AreEqual("0001-01-01", picker.Text); Assert.IsTrue(picker.CommitText()); Assert.AreEqual(DateTime.MinValue, picker.SelectedDate);
    }
    [TestMethod]
    public void CalendarSelectionCallbackCanDisposeTheOwnerDuringCellRefresh()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var calendar = new DrawingCalendar();
        scene.Children.Add(calendar); var days = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days");
        var cell = days.Children.OfType<DrawingCalendarDayButton>().First(c => c.Date is not null);
        cell.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingCalendarDayButton.IsSelected)) calendar.Dispose(); };
        calendar.SelectedDate = cell.Date; Assert.IsTrue(calendar.IsDisposed); Assert.IsTrue(days.IsDisposed);
    }
    [TestMethod]
    public void CalendarRelatedWritesRefreshOnceWithoutReplacingLabelsOrTemplate()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2026, 10, 1) };
        scene.Children.Add(calendar); var presenter = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days");
        var cells = presenter.Children.OfType<DrawingCalendarDayButton>().ToArray();
        var refreshes = 0; var savedSink = RenderPerformanceDiagnostics.Sink;
        try
        {
            RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Calendar.Refresh") refreshes++; };
            using (calendar.BeginRefreshUpdate())
            {
                calendar.DisplayDateStart = new DateTime(2026, 10, 1); calendar.DisplayDateEnd = new DateTime(2026, 12, 31);
                calendar.CultureName = "zh-CN"; calendar.SelectedDate = new DateTime(2026, 11, 5); calendar.DisplayDate = calendar.SelectedDate.Value;
            }
            Assert.AreEqual(1, refreshes); Assert.AreEqual("2026年11月", calendar.MonthText);
            var content = cells.Select(d => d.Content).ToArray(); var names = cells.Select(d => d.AutomationName).ToArray();
            calendar.SelectedDate = new DateTime(2026, 11, 6);
            for (var i = 0; i < cells.Length; i++) { Assert.AreSame(content[i], cells[i].Content); Assert.AreSame(names[i], cells[i].AutomationName); }
            refreshes = 0; Assert.IsTrue(calendar.SelectDate(new DateTime(2026, 12, 5))); Assert.AreEqual(1, refreshes);
            Assert.IsTrue(cells.Any(d => d.Date == new DateTime(2026, 12, 5) && d.IsSelected));
            calendar.CultureName = "en-US"; Assert.AreNotEqual("2026年12月", calendar.MonthText);
            Assert.IsTrue(cells.Any(d => d.AutomationName?.Contains("December", StringComparison.Ordinal) == true));
        }
        finally { RenderPerformanceDiagnostics.Sink = savedSink; }
    }
    [TestMethod]
    public void LightweightCalendarCellAppearanceRetainsSelectionDisabledHoverAndLocalTheme()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2026, 10, 5), SelectedDate = new DateTime(2026, 10, 5) };
        CalendarAssist.SetIsFullscreen(calendar, false);
        scene.Children.Add(calendar); scene.Arrange(new Rect(0, 0, 500, 500));
        var presenter = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days");
        var day = presenter.Children.OfType<DrawingCalendarDayButton>().Single(d => d.Date == calendar.SelectedDate);
        Assert.IsInstanceOfType<DrawingGrid>(day.TemplateRoot,
            $"root={day.TemplateRoot?.GetType().Name ?? "null"}, template={day.Template is not null}, themeSource={day.GetValueSource(DrawingControl.ThemeProperty)}, " +
            $"templateSource={day.GetValueSource(DrawingTemplatedControl.TemplateProperty)}, logical={day.LogicalParent?.GetType().Name}, templated={day.TemplatedParent?.GetType().Name}");
        var root = day.TemplateRoot;
        var content = day.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        Assert.IsFalse(content.RecognizesAccessKey);
        Assert.AreSame(day, DrawingTree.GetTemplateOwner(content));
        Assert.IsInstanceOfType<DrawingTextBlock>(content.PresentedContent);
        Assert.AreEqual("5", ((DrawingTextBlock)content.PresentedContent!).Text);
        Assert.AreEqual("5", day.Content);
        Assert.IsTrue(calendar.TryFindResource("antd.primary", out var primary)); Assert.AreSame(primary, day.Background);
        day.Arrange(new Rect(0, 0, 38, 32)); day.OnPointerEntered(Pointer(PointerPhase.Moved, 1, 10, 10));
        Assert.IsTrue(calendar.TryFindResource("antd.primary-hover", out var hover)); Assert.AreSame(hover, day.Background);
        day.IsEnabled = false;
        Assert.IsTrue(calendar.TryFindResource("antd.text-disabled", out var disabled)); Assert.AreSame(disabled, day.Foreground);
        var selection = calendar.SelectedDate; day.OnClick(); Assert.AreEqual(selection, calendar.SelectedDate);
        calendar.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreSame(root, day.TemplateRoot);
        Assert.AreSame(content, day.TemplateNameScope.Get<DrawingContentPresenter>("PART_ContentPresenter"));
        Assert.IsTrue(calendar.TryFindResource("antd.text-disabled", out var darkDisabled)); Assert.AreSame(darkDisabled, day.Foreground);
        calendar.Resources[typeof(DrawingCalendarDayButton)] = new DrawingControlTheme(typeof(DrawingCalendarDayButton),
            template: new DrawingControlTemplate(_ => new DrawingBorder()));
        Assert.IsInstanceOfType<DrawingBorder>(day.TemplateRoot, "Published runtime children must observe later ancestor theme replacements.");
        var customTemplate = new DrawingControlTemplate(_ => new DrawingPanel());
        day.Template = customTemplate; Assert.IsInstanceOfType<DrawingPanel>(day.TemplateRoot);
    }
    [TestMethod]
    public void DatePickerTextBoundsBlackoutsPopupCloseAndDisposalStayConsistent()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var picker = new DrawingCalendarDatePicker();
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 600, 500)); picker.Arrange(new Rect(0, 0, 200, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        picker.Text = "2024-02-29"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual(new DateTime(2024, 2, 29), picker.SelectedDate);
        picker.Text = "2023-02-29"; Assert.IsFalse(picker.CommitText()); Assert.IsTrue(picker.HasInvalidText);
        picker.BlackoutDates.Add(DateRange.Parse("2024-02-29")); Assert.IsNull(picker.SelectedDate);
        Assert.IsNull(picker.PendingDate); Assert.AreEqual("", picker.Text);
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); Assert.IsNull(popup.Content, "Closed pickers do not mount/style calendar cells at page startup.");
        picker.IsDropDownOpen = true; Assert.IsTrue(popup.IsOpen);
        var calendar = picker.Calendar; calendar.SelectDate(new DateTime(2024, 3, 1)); Assert.AreEqual(new DateTime(2024, 3, 1), picker.SelectedDate); Assert.IsFalse(picker.IsDropDownOpen);
        picker.IsDropDownOpen = true; picker.IsReadOnly = true; Assert.IsFalse(picker.IsDropDownOpen); Assert.IsFalse(popup.IsOpen);
        picker.Dispose(); Assert.IsTrue(popup.IsDisposed); Assert.IsTrue(calendar.IsDisposed);
    }
    [TestMethod]
    public void TimePickerValidatesTimeOfDayAndAcceptsBothClockFormats()
    {
        using var picker = new DrawingTimePicker { CultureName = "en-US", SelectedTime = new TimeSpan(13, 15, 30), UseSeconds = true };
        Assert.AreEqual("13:15:30", picker.Text); picker.ClockIdentifier = "12HourClock"; Assert.AreEqual("1:15:30 PM", picker.Text);
        picker.Text = "11:25:40 PM"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual(new TimeSpan(23, 25, 40), picker.SelectedTime);
        picker.Text = "25:00:00"; Assert.IsFalse(picker.CommitText()); Assert.IsTrue(picker.HasInvalidText);
        picker.SelectedTime = TimeSpan.FromDays(1); Assert.AreEqual(new TimeSpan(23, 25, 40), picker.SelectedTime);
        picker.Text = ""; Assert.IsTrue(picker.CommitText()); Assert.IsNull(picker.SelectedTime);
    }
    [TestMethod]
    public void TimePopupSpinnerPartsRespectStepsAndAreReusedAcrossOpenClose()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var picker = new DrawingTimePicker { MinuteIncrement = 5, SecondIncrement = 10, UseSeconds = true, SelectedTime = new TimeSpan(10, 20, 30) };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 600, 500)); picker.Arrange(new Rect(0, 0, 200, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); picker.IsDropDownOpen = true;
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); var part = (DrawingTimePickerPresenter)popup.Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(part);
        var minute = part.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Minute"); Assert.AreEqual(5m, minute.Increment);
        var root = part.TemplateRoot; minute.Spin(1); part.TemplateNameScope.Get<DrawingButton>("PART_AcceptButton").OnClick();
        Assert.AreEqual(new TimeSpan(10, 25, 30), picker.SelectedTime); Assert.IsFalse(picker.IsDropDownOpen);
        picker.IsDropDownOpen = true; Assert.AreSame(root, part.TemplateRoot); Assert.AreEqual(25m, minute.Value);
        scene.Children.Remove(picker); Assert.IsFalse(popup.IsOpen); Assert.IsFalse(picker.IsDropDownOpen);
    }
    [TestMethod]
    public void DatePopupKeyboardNavigatesWithoutClosingUntilEnterAndRestoresFocus()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingDatePicker { SelectedDate = new DateTime(2026, 10, 5), Width = 200, Height = 32 };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 500, 500)); picker.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(picker.Focus()); scene.OnKeyDown(new(Key.F4)); var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        Assert.AreSame(picker.Calendar, scene.FocusedElement); scene.OnKeyDown(new(Key.Right));
        Assert.AreEqual(new DateTime(2026, 10, 5), picker.SelectedDate); Assert.AreEqual(new DateTime(2026, 10, 6), picker.PendingDate); Assert.IsTrue(picker.IsDropDownOpen);
        scene.OnKeyDown(new(Key.Enter)); Assert.IsFalse(picker.IsDropDownOpen); Assert.AreSame(picker.EditorPart, scene.FocusedElement);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void PopupOpeningCallbackCanCloseOrMakeThePickerReadOnly(bool readOnly)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene); using var picker = new DrawingDatePicker { Width = 200, Height = 32 };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 500, 500)); picker.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded();
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        popup.Opened += (_, _) => { if (readOnly) picker.IsReadOnly = true; else picker.IsDropDownOpen = false; };
        picker.IsDropDownOpen = true; Assert.IsFalse(picker.IsDropDownOpen); Assert.IsFalse(popup.IsOpen); Assert.IsNull(popup.VisualParent);
    }
    [TestMethod]
    public void TwelveHourPopupKeepsAmPmAndCommitsTheEditedHourOnEnter()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { CultureName = "en-US", ClockIdentifier = "12HourClock", SelectedTime = new TimeSpan(23, 20, 0), Width = 200, Height = 32 };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 500, 500)); picker.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(picker.Focus()); scene.OnKeyDown(new(Key.F4));
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); var part = (DrawingTimePickerPresenter)popup.Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(part);
        var hour = part.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Hour"); var period = part.TemplateNameScope.Get<DrawingToggleButton>("PART_Period");
        Assert.AreEqual(11m, hour.Value); Assert.AreEqual(1m, hour.Minimum); Assert.AreEqual(12m, hour.Maximum); Assert.AreEqual(true, period.IsChecked);
        period.IsChecked = false; var editor = hour.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox"); editor.Text = "12"; Assert.IsTrue(editor.Focus());
        scene.OnKeyDown(new(Key.Enter)); Assert.AreEqual(new TimeSpan(0, 20, 0), picker.SelectedTime); Assert.IsFalse(picker.IsDropDownOpen); Assert.AreSame(picker.EditorPart, scene.FocusedElement);
    }
    [TestMethod]
    public void TimeSpinnerValueCallbackCanDisposeItsOwnerDuringSynchronization()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var picker = new DrawingTimePicker { SelectedTime = new TimeSpan(10, 20, 0) };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 500, 500)); picker.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded(); picker.IsDropDownOpen = true;
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); var body = (DrawingTimePickerPresenter)popup.Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(body);
        body.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Minute").ValueChanged += (_, _) => picker.Dispose();
        picker.SelectedTime = new TimeSpan(11, 25, 0); Assert.IsTrue(picker.IsDisposed); Assert.IsTrue(body.IsDisposed); Assert.IsTrue(popup.IsDisposed);
    }
    [TestMethod]
    public void DockPanelWrapAndUniformGridMeasureArrangeAndSkipHiddenChildren()
    {
        using var dock = new DrawingDockPanel(); using var top = new DrawingTextBlock { Width = 100, Height = 20 };
        using var left = new DrawingTextBlock { Width = 30, Height = 50 }; using var fill = new DrawingTextBlock();
        DrawingDockPanel.SetDock(top, Dock.Top); dock.Children.Add(top); dock.Children.Add(left); dock.Children.Add(fill);
        dock.Measure(200, 100); dock.Arrange(new Rect(0, 0, 200, 100)); Assert.AreEqual(new Rect(30, 20, 170, 80), fill.LayoutRect);
        using var wrap = new DrawingWrapPanel { ItemWidth = 50, ItemHeight = 20, ItemSpacing = 5, LineSpacing = 3 };
        var items = new[] { new DrawingTextBlock(), new DrawingTextBlock(), new DrawingTextBlock() };
        foreach (var item in items) wrap.Children.Add(item);
        wrap.Measure(105, 100); Assert.AreEqual(new Size(105, 43), wrap.DesiredSize); wrap.Arrange(new Rect(0, 0, 105, 100)); Assert.AreEqual(new Rect(0, 23, 50, 20), items[2].LayoutRect);
        using var uniform = new DrawingUniformGrid { Columns = 2, FirstColumn = 1 };
        foreach (var item in items) { wrap.Children.Remove(item); uniform.Children.Add(item); }
        items[1].IsVisible = false; uniform.Measure(100, 100); uniform.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreEqual(new Rect(50, 0, 50, 50), items[0].LayoutRect); Assert.AreEqual(new Rect(0, 50, 50, 50), items[2].LayoutRect);
        foreach (var item in items) item.Dispose();
    }
    [TestMethod]
    public void NativeTextReplacementRecordsTheBrowserCaretInItsUndoTransaction()
    {
        using var editor = new DrawingTextBox { Text = "0123456789" };
        Assert.IsTrue(editor.SetSemanticSelection(8, 4));
        Assert.IsTrue(editor.SetSemanticText("0123xy89", 6));
        Assert.AreEqual("0123xy89", editor.Text);
        Assert.AreEqual(6, editor.SemanticTextState.Caret);
        Assert.IsTrue(editor.Undo());
        Assert.AreEqual("0123456789", editor.Text);
        Assert.AreEqual(new TextSelection(4, 4), editor.Selection);
        Assert.AreEqual(4, editor.SemanticTextState.Caret);
        Assert.IsTrue(editor.Redo());
        Assert.AreEqual(6, editor.SemanticTextState.Caret);
    }

    [TestMethod]
    public void ViewboxScalesWithoutChangingChildTransformAndReleasesBorrowedChild()
    {
        using var child = new DrawingButton { Width = 100, Height = 50, RenderTransform = DrawingTransform.Translation(3, 4) };
        using var viewbox = new DrawingViewbox { Child = child }; viewbox.Measure(200, 200); Assert.AreEqual(new Size(200, 100), viewbox.DesiredSize);
        viewbox.Arrange(new Rect(0, 0, 200, 200)); Assert.AreEqual(DrawingTransform.Translation(3, 4), child.RenderTransform);
        Assert.AreEqual(DrawingTransform.Scaling(2, 2), ((DrawingElement)child.VisualParent!).RenderTransform);
        viewbox.StretchDirection = StretchDirection.DownOnly; viewbox.Measure(200, 200); Assert.AreEqual(new Size(100, 50), viewbox.DesiredSize);
        viewbox.Arrange(new Rect(0, 0, 0, 0)); viewbox.Dispose(); Assert.IsFalse(child.IsDisposed); Assert.IsNull(child.VisualParent); Assert.IsNull(child.LogicalParent);
    }
    [TestMethod]
    [DataRow("12.50", DrawingCssValueKind.Decimal)]
    [DataRow("2024-02-29", DrawingCssValueKind.DateTime)]
    [DataRow("13:15:30", DrawingCssValueKind.TimeSpan)]
    public void DecimalDateAndTimeCompileIntoStaticConstants(string literal, DrawingCssValueKind kind)
    {
        var generated = DrawingCssCompiler.CompileLocalAssignment("target", new("Example.ValueProperty", kind), literal);
        Assert.IsFalse(generated.Contains("Parse(")); Assert.IsFalse(generated.Contains("Reflection"));
        Assert.IsTrue(generated.Contains(kind == DrawingCssValueKind.Decimal ? "12.50m" : kind == DrawingCssValueKind.DateTime ? "new global::System.DateTime(" : "TimeSpan.FromTicks("));
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.CompileLocalAssignment("target", new("Example.ValueProperty", kind), "invalid"));
    }
    [TestMethod]
    public void CssDecimalDateAndTimeVariablesCompileAndKeepExactRuntimeTypes()
    {
        var types = new Dictionary<string, string> { ["DrawingNumericUpDown"] = "global::MicroSugar.Mxui.DrawControls.DrawingNumericUpDown",
            ["DrawingDatePicker"] = "global::MicroSugar.Mxui.DrawControls.DrawingDatePicker", ["DrawingTimePicker"] = "global::MicroSugar.Mxui.DrawControls.DrawingTimePicker" };
        var properties = new Dictionary<string, DrawingCssPropertySymbol> {
            ["value"] = new("global::MicroSugar.Mxui.DrawControls.DrawingNumericUpDown.ValueProperty", DrawingCssValueKind.Decimal, IsNullable: true),
            ["selected-date"] = new("global::MicroSugar.Mxui.DrawControls.DrawingDatePicker.SelectedDateProperty", DrawingCssValueKind.DateTime, IsNullable: true),
            ["selected-time"] = new("global::MicroSugar.Mxui.DrawControls.DrawingTimePicker.SelectedTimeProperty", DrawingCssValueKind.TimeSpan, IsNullable: true) };
        var code = DrawingCssCompiler.Compile(":root { --n: decimal(12.50); --d: date-time(2024-02-29); --t: time-span(13:15:30); } " +
            "DrawingNumericUpDown { value: var(--n); } DrawingDatePicker { selected-date: var(--d); } DrawingTimePicker { selected-time: var(--t, time-span(00:00:00)); }", "Generated", "ScalarStyles", types, properties);
        StringAssert.Contains(code, "DrawingStyleLiteral.From(12.50m)"); StringAssert.Contains(code, "TimeSpan.FromTicks(");
        Assert.IsFalse(code.Contains("Parse("));
        using var number = new DrawingNumericUpDown();
        var sheet = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.Any,
            new[] { new DrawingStyleSetter(DrawingNumericUpDown.ValueProperty, new DrawingStyleVariableReference("--n")) },
            variables: new[] { new DrawingStyleVariable("--n", DrawingStyleLiteral.From(12.50m)) }) });
        using var style = sheet.Attach(number); Assert.AreEqual(12.50m, number.Value);
    }
    [TestMethod]
    [DataRow(29)] [DataRow(30)] [DataRow(31)] [DataRow(32)] [DataRow(33)] [DataRow(34)] [DataRow(35)] [DataRow(38)] [DataRow(39)] [DataRow(40)]
    public void EveryNewGalleryCategoryBuildsLayoutsAndDisposesItsCurrentPage(int category)
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var page = new RenderSampleGalleryPage(category, _ => { }); scene.Children.Add(page);
        page.Measure(400, 1000); page.Arrange(new Rect(0, 0, 400, page.PageHeight));
        Assert.IsTrue(page.DesiredSize.Height > 0); scene.Children.Remove(page); page.Dispose(); Assert.IsTrue(page.IsDisposed);
    }
}
