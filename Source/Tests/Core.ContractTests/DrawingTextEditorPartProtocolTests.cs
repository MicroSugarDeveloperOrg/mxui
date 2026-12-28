using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextEditorPartProtocolTests
{
    private static DrawingControlTemplate Parts(string name, DrawingElement element) =>
        new(_ => new DrawingStack { Theme = null, Children = { element } }, context => context.RegisterName(name, element));
    private static DrawingScene Mount(DrawingElement owner, IDrawingElement editor)
    {
        var scene = new DrawingScene(null);
        scene.Children.Add(owner); scene.Measure(800, 600); scene.Arrange(new(0, 0, 800, 600));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); editor.Focus();
        Assert.IsTrue(editor.IsFocused); return scene;
    }
    private static KeyEventArgs KeyPress(IDrawingElement editor, Key key, ModifierKeys modifiers = ModifierKeys.None)
    { var args = new KeyEventArgs(key, modifiers); DrawingInputRoutedEvents.RaiseKeyDown(editor, args); return args; }

    private sealed class ProbeEditor : RenderSampleTextEditor, IDrawingTextEditorPart
    {
        private EventHandler? _changed;
        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;
        public int Registrations, Retirements;
        public bool FailRegister, FailRetire, FailEventRemove, FailText, FailEventAdd, NullLease;
        public Action? Registering, Retiring, Subscribing, SettingText;
        public Func<KeyEventArgs, bool>? LastReservation;
        public IDisposable? LastLease;
        public ProbeEditor()
        {
            Theme = null;
            base.TextChanged += (_, args) => _changed?.Invoke(this, args);
        }
        string IDrawingTextEditorPart.Text
        {
            get => Text;
            set { SettingText?.Invoke(); if (FailText) throw new InvalidOperationException("text failed"); Text = value; }
        }
        event EventHandler? IDrawingTextEditorPart.TextChanged
        {
            add { Subscribing?.Invoke(); _changed += value; if (FailEventAdd) throw new InvalidOperationException("subscribe failed"); }
            remove { _changed -= value; if (FailEventRemove) throw new InvalidOperationException("unsubscribe failed"); }
        }
        public override IDisposable RegisterKeyReservation(Func<KeyEventArgs, bool> reservation)
        {
            Registrations++; LastReservation = reservation; Registering?.Invoke();
            if (FailRegister) throw new InvalidOperationException("register failed");
            if (NullLease) return null!;
            return LastLease = new Lease(this, base.RegisterKeyReservation(reservation));
        }
        private sealed class Lease(ProbeEditor editor, IDisposable inner) : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed) return; _disposed = true;
                inner.Dispose(); editor.Retirements++; editor.Retiring?.Invoke();
                if (editor.FailRetire) throw new InvalidOperationException("retire failed");
            }
        }
    }
    private sealed class DeferredNumber : DrawingNumericUpDown
    { protected override bool DeferTemplateApplication => true; }

    [TestMethod]
    public void NumericEditorReplacesTextBoxAndReservesCommitBeforeMultilineInsertion()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var editor = new ProbeEditor { AcceptsReturn = true };
        number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor);
        editor.Text = "12";
        var changes = 0; number.ValueChanged += (_, _) => changes++;
        Assert.IsTrue(KeyPress(editor, Key.Enter).Handled);
        Assert.AreEqual(12m, number.Value); Assert.AreEqual("12", editor.Text); Assert.AreEqual(1, changes);
        KeyPress(editor, Key.Up); Assert.AreEqual(13m, number.Value); Assert.AreEqual(2, changes);
        KeyPress(editor, Key.Down); Assert.AreEqual(12m, number.Value); Assert.AreEqual(3, changes);
        Assert.AreSame(editor, number.EditorPart);
    }

    [TestMethod]
    [DataRow(Key.Back)]
    [DataRow(Key.Delete)]
    public void FirstInputDeletionBelongsToIndependentEditor(Key key)
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var editor = new ProbeEditor(); number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor);
        scene.OnTextInput(new("8")); Assert.AreEqual("8", number.Text);
        if (key == Key.Delete) editor.Selection = new(0, 0);
        Assert.IsTrue(KeyPress(editor, key).Handled);
        Assert.AreEqual("", number.Text); Assert.AreEqual("", editor.Text); Assert.IsNull(number.Value);
    }

    [TestMethod]
    public void NumericEscapeRestoresInvalidTextButLeavesOtherEditorKeysAlone()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var editor = new ProbeEditor(); number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor);
        editor.Text = "bad"; KeyPress(editor, Key.Enter); Assert.IsTrue(number.HasInvalidText);
        Assert.IsTrue(KeyPress(editor, Key.Escape).Handled); Assert.AreEqual("5", editor.Text);
        Assert.IsFalse(KeyPress(editor, Key.Escape).Handled);
        Assert.IsTrue(KeyPress(editor, Key.Home).Handled); Assert.AreEqual(new TextSelection(0, 0), editor.Selection);
        KeyPress(editor, Key.Right); Assert.AreEqual(new TextSelection(1, 0), editor.Selection);
    }

    [TestMethod]
    public void ImePreviewAndConfirmationAreNotCompositeCommands()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var editor = new ProbeEditor(); number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor);
        editor.Selection = new(0, 1); scene.OnTextComposition(new("九"));
        Assert.AreEqual("5", editor.Text); Assert.AreEqual("5", number.Text);
        Assert.AreEqual("九", scene.EditingState!.Text); Assert.IsNotNull(scene.EditingState.Composition);
        Assert.IsFalse(editor.LastReservation!(new(Key.Enter)));
        Assert.IsFalse(KeyPress(editor, Key.Up).Handled); Assert.AreEqual(5m, number.Value);
        scene.OnKeyDown(new(Key.Enter)); Assert.AreEqual(5m, number.Value);
        scene.OnTextInput(new("9")); Assert.AreEqual("9", number.Text); Assert.IsNull(scene.EditingState!.Composition);
        KeyPress(editor, Key.Enter); Assert.AreEqual(9m, number.Value);
    }

    [TestMethod]
    public void SelectionCompositionRegionAndMenuStayInEditorProtocol()
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var editor = new ProbeEditor(); number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor); editor.Text = "12😀";
        editor.SelectText(2, 4); Assert.AreEqual(new TextSelection(2, 2), editor.Selection);
        Assert.IsTrue(editor.SetCompositionRegion(2, 4)); Assert.AreEqual(new TextSelection(2, 2), scene.EditingState!.Composition);
        scene.OnTextComposition(new("")); Assert.AreEqual("12😀", number.Text);
        Assert.IsTrue(editor.TryGetTextEditMenu(Point.Zero, out var menu));
        Assert.IsTrue(menu!.ExecuteAsync(TextEditMenuAction.SelectAll).GetAwaiter().GetResult());
        Assert.AreEqual(new TextSelection(0, 4), editor.Selection);
        Assert.IsFalse(menu.ExecuteAsync(TextEditMenuAction.SelectAll).GetAwaiter().GetResult());
    }

    [TestMethod]
    public void SurroundingDeletionInsidePreeditDoesNotPublishPreviewAsCommittedText()
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var editor = new ProbeEditor(); number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor); editor.Text = "12"; editor.Selection = new(1, 0);
        scene.OnTextComposition(new("abc")); editor.SelectText(3, 3);
        scene.OnTextInput(new(1, 0, false));
        Assert.AreEqual("12", number.Text); Assert.AreEqual("1ac2", scene.EditingState!.Text);
        Assert.IsNotNull(scene.EditingState.Composition);
    }

    [TestMethod]
    public void ReadOnlyAndDisabledOwnerDoNotAcceptChangesOrRewritePartLocalPolicy()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5, IsReadOnly = true };
        var editor = new ProbeEditor { IsReadOnly = false }; number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor);
        editor.Text = "8"; Assert.AreEqual("5", number.Text); Assert.IsFalse(editor.IsReadOnly);
        Assert.IsFalse(editor.LastReservation!(new(Key.Up)));
        number.IsReadOnly = false; number.IsEnabled = false; editor.Text = "9";
        Assert.AreEqual(5m, number.Value); Assert.AreEqual("5", number.Text);
        Assert.IsFalse(editor.LastReservation(new(Key.Enter)));
    }

    [TestMethod]
    public void PickerCommitsFromInterfaceEditorAndDoesNotInsertParagraph()
    {
        using var picker = new DrawingDatePicker { Theme = null, CultureName = "en-US" };
        var editor = new ProbeEditor { AcceptsReturn = true }; picker.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(picker, editor); editor.Text = "2026-10-11";
        Assert.IsTrue(KeyPress(editor, Key.Enter).Handled); Assert.AreEqual(new DateTime(2026, 10, 11), picker.SelectedDate);
        Assert.AreEqual("2026-10-11", editor.Text);
        editor.Text = "invalid"; KeyPress(editor, Key.Enter); Assert.IsTrue(picker.HasInvalidText);
        KeyPress(editor, Key.Escape); Assert.AreEqual("2026-10-11", editor.Text);
    }

    [TestMethod]
    public void ComboCandidateCommitAndModeSwitchDoNotDuplicateEditorRegistration()
    {
        using var combo = new DrawingComboBox { Theme = null, IsEditable = true, ItemsSource = new[] { "alpha", "beta" } };
        var editor = new ProbeEditor { AcceptsReturn = true }; combo.Template = Parts("PART_EditableTextBox", editor);
        using var scene = Mount(combo, editor); using var styles = AntDesignStyles.Attach(scene);
        scene.OnTextInput(new("a")); Assert.AreEqual("a", combo.Text);
        KeyPress(editor, Key.Down); Assert.IsTrue(combo.IsDropDownOpen);
        Assert.IsTrue(KeyPress(editor, Key.Enter).Handled); Assert.AreEqual("alpha", combo.Text); Assert.AreEqual(0, combo.SelectedIndex);
        Assert.AreEqual(new TextSelection(5, 0), editor.Selection); Assert.IsFalse(combo.IsDropDownOpen);
        combo.IsEditable = false; Assert.IsFalse(editor.LastReservation!(new(Key.Down))); editor.Text = "ignored";
        Assert.AreEqual("alpha", combo.Text);
        combo.IsEditable = true; Assert.IsTrue(editor.LastReservation(new(Key.Down))); Assert.AreEqual(1, editor.Registrations);
        combo.Template = null; Assert.AreEqual(0, editor.Subscribers); Assert.AreEqual(1, editor.Retirements);
    }

    [TestMethod]
    public void ComboImeDoesNotOpenCandidatesOrCommitPreview()
    {
        using var combo = new DrawingComboBox { Theme = null, IsEditable = true, ItemsSource = new[] { "a", "ab" } };
        var editor = new ProbeEditor(); combo.Template = Parts("PART_EditableTextBox", editor);
        using var scene = Mount(combo, editor);
        scene.OnTextComposition(new("a")); KeyPress(editor, Key.Down);
        Assert.AreEqual("", combo.Text); Assert.IsFalse(combo.IsDropDownOpen);
        Assert.IsFalse(editor.LastReservation!(new(Key.F4)));
        scene.OnTextComposition(new("")); Assert.IsTrue(editor.LastReservation(new(Key.Down)));
    }

    [TestMethod]
    public void MissingOrWrongInterfacePartKeepsActiveTemplateAndMode()
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var editor = new ProbeEditor(); var valid = Parts("PART_TextBox", editor); number.Template = valid;
        var root = number.TemplateRoot;
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => number.Template = Parts("PART_TextBox", new DrawingTextBlock { Theme = null }));
        Assert.AreSame(root, number.TemplateRoot); Assert.AreSame(editor, number.EditorPart); Assert.AreEqual(1, editor.Registrations);
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => number.Template = Parts("wrong", new ProbeEditor()));
        using var combo = new DrawingComboBox { Theme = null };
        combo.Template = new DrawingControlTemplate(_ => new DrawingStack { Theme = null }); var comboRoot = combo.TemplateRoot;
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => combo.IsEditable = true);
        Assert.IsFalse(combo.IsEditable); Assert.AreSame(comboRoot, combo.TemplateRoot);
    }

    [TestMethod]
    public void TemplateRetirementDisablesEvenACachedReservationAndAllowsFreshAttachment()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var old = new ProbeEditor(); number.Template = Parts("PART_TextBox", old);
        var stale = old.LastReservation!; var next = new ProbeEditor(); number.Template = Parts("PART_TextBox", next);
        Assert.IsFalse(stale(new(Key.Up))); Assert.AreEqual(0, old.Subscribers); Assert.AreEqual(1, old.Retirements);
        old.Text = "99"; Assert.AreEqual("5", number.Text);
        Assert.AreSame(next, number.EditorPart); Assert.AreEqual(1, next.Subscribers);
        number.Dispose(); number.Dispose(); Assert.AreEqual(0, next.Subscribers); Assert.AreEqual(1, next.Retirements);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RegistrationOrInitialTextFailureCleansSuccessfulSubscriptions(bool textFailure)
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var editor = new ProbeEditor { FailRegister = !textFailure, FailText = textFailure };
        Assert.ThrowsExactly<InvalidOperationException>(() => number.Template = Parts("PART_TextBox", editor));
        Assert.AreEqual(0, editor.Subscribers); Assert.IsNull(number.EditorPart);
        Assert.AreEqual(textFailure ? 1 : 0, editor.Retirements);
        Assert.IsFalse(editor.LastReservation!(new(Key.Enter)));
        number.Template = Parts("PART_TextBox", new ProbeEditor()); Assert.IsNotNull(number.EditorPart);
    }

    [TestMethod]
    public void SubscriptionAndLeaseRetirementFailuresDoNotSkipNewTemplateOrRetainOldEditor()
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var old = new ProbeEditor { FailRetire = true, FailEventRemove = true }; number.Template = Parts("PART_TextBox", old);
        var next = new ProbeEditor();
        Assert.ThrowsExactly<AggregateException>(() => number.Template = Parts("PART_TextBox", next));
        Assert.AreEqual(0, old.Subscribers); Assert.AreEqual(1, old.Retirements);
        Assert.IsFalse(old.LastReservation!(new(Key.Up))); Assert.AreSame(next, number.EditorPart);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PartialSubscriptionOrMissingLeaseRejectsFunctionalBindingAndCleansEvents(bool nullLease)
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var editor = new ProbeEditor { NullLease = nullLease, FailEventAdd = !nullLease };
        Assert.ThrowsExactly<InvalidOperationException>(() => number.Template = Parts("PART_TextBox", editor));
        Assert.AreEqual(0, editor.Subscribers); Assert.IsNull(number.EditorPart);
        Assert.AreEqual(nullLease ? 1 : 0, editor.Registrations);
        if (nullLease) Assert.IsFalse(editor.LastReservation!(new(Key.Up)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReentrantTemplateApplicationIsRejectedAndExplicitRetryGetsFreshSession(bool textReentry)
    {
        using var number = new DeferredNumber { Theme = null, Value = 5 };
        var old = new ProbeEditor(); var next = new ProbeEditor();
        void Replace() => number.Template = Parts("PART_TextBox", next);
        if (textReentry) old.SettingText = Replace; else old.Registering = Replace;
        number.Template = Parts("PART_TextBox", old);
        // Explicit ApplyTemplate rejects reentry. Same-property writes inside a Template
        // setter, by contrast, are ignored by BindableObject's existing IsSetting guard.
        Assert.ThrowsExactly<InvalidOperationException>(() => number.ApplyTemplate());
        Assert.IsNull(number.EditorPart); Assert.AreEqual(0, old.Subscribers);
        number.ApplyTemplate();
        Assert.AreSame(next, number.EditorPart); Assert.AreEqual(textReentry ? 1 : 0, old.Retirements);
        Assert.AreEqual("5", next.Text); next.Text = "8"; Assert.AreEqual("8", number.Text);
    }

    [TestMethod]
    public void EventAccessorReentryCannotLeaveALateSubscription()
    {
        using var number = new DrawingNumericUpDown { Theme = null };
        var old = new ProbeEditor();
        old.Subscribing = number.Dispose;
        number.Template = Parts("PART_TextBox", old);
        Assert.IsTrue(number.IsDisposed); Assert.IsNull(number.EditorPart);
        Assert.AreEqual(0, old.Subscribers); Assert.AreEqual(0, old.Registrations);
    }

    [TestMethod]
    public void ReentrantLeaseDisposalCannotRetireReplacementEditor()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var old = new ProbeEditor(); var next = new ProbeEditor();
        number.Template = Parts("PART_TextBox", old);
        old.Retiring = () => { Assert.IsNull(number.EditorPart); Assert.IsFalse(old.LastReservation!(new(Key.Up))); old.LastLease!.Dispose(); };
        number.Template = Parts("PART_TextBox", next);
        Assert.AreSame(next, number.EditorPart); Assert.AreEqual(1, old.Retirements);
        Assert.AreEqual(0, old.Subscribers); Assert.AreEqual(1, next.Subscribers);
    }

    [TestMethod]
    public void ReservationHelperHonorsLeaseChangesAndCompositionWithoutHandlingKey()
    {
        using var policies = new DrawingTextEditorKeyReservations();
        IDisposable? first = null;
        first = policies.Register(key => { first!.Dispose(); return true; });
        var args = new KeyEventArgs(Key.Up);
        Assert.IsFalse(policies.IsReserved(args)); Assert.IsFalse(args.Handled);
        var count = 0;
        using var second = policies.Register(key => { count++; return true; });
        Assert.IsFalse(policies.IsReserved(new(Key.Up) { IsComposing = true })); Assert.AreEqual(0, count);
        Assert.IsTrue(policies.IsReserved(args)); Assert.IsFalse(args.Handled);
        policies.Dispose(); Assert.IsFalse(policies.IsReserved(args));
        Assert.ThrowsExactly<ObjectDisposedException>(() => policies.Register(_ => true));
    }

    [TestMethod]
    public void DefaultTextBoxParticipatesWithoutChangingItsPublicTypeOrUndo()
    {
        using var editor = new DrawingTextBox { Theme = null, AcceptsReturn = true };
        using var scene = Mount(editor, editor);
        IDrawingTextEditorPart part = editor;
        using (part.RegisterKeyReservation(key => key.Key == Key.Enter))
        {
            Assert.IsFalse(KeyPress(editor, Key.Enter).Handled); Assert.AreEqual("", editor.Text);
            scene.OnTextInput(new("hello")); KeyPress(editor, Key.Back); Assert.AreEqual("hell", editor.Text);
            Assert.IsTrue(editor.Undo()); Assert.AreEqual("hello", editor.Text);
        }
        Assert.IsTrue(KeyPress(editor, Key.Enter).Handled); Assert.AreEqual("hello\n", editor.Text);
    }

    [TestMethod]
    public void NestedIndependentInputIsNotHijackedByCompositeReservation()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var editor = new ProbeEditor(); var nested = new DrawingTextBox { Theme = null, AcceptsReturn = true };
        var root = new DrawingStack { Theme = null, Children = { editor, nested } };
        number.Template = new DrawingControlTemplate(_ => root, context => context.RegisterName("PART_TextBox", editor));
        using var scene = Mount(number, nested);
        KeyPress(nested, Key.Enter); Assert.AreEqual("\n", nested.Text); Assert.AreEqual(5m, number.Value);
    }

    [TestMethod]
    public void DefaultPlaceholderIsATemplateContributionNotALocalOwnerWrite()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var combo = new DrawingComboBox { IsEditable = true, PlaceholderText = "first" };
        scene.Children.Add(combo); scene.Arrange(new(0, 0, 500, 400)); scene.OnLoaded();
        var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox");
        Assert.AreEqual("first", editor.Placeholder); editor.Placeholder = "local"; combo.PlaceholderText = "next";
        Assert.AreEqual("local", editor.Placeholder);
    }

    [TestMethod]
    public void SharedGeneratedSampleUsesIndependentEditorTemplate()
    {
        using var sample = new RenderSampleNumericInput();
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(sample); scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
        var stack = (DrawingStack)sample.Children.Single();
        var custom = stack.Children.OfType<DrawingNumericUpDown>().Single(number => number.EditorPart is RenderSampleTextEditor);
        Assert.AreEqual("7.50", custom.EditorPart!.Text); Assert.IsFalse(custom.EditorPart is IDrawingTextBox);
    }

    [TestMethod]
    public void TimePickerFocusAndAcceptUseNumericFunctionalEditorNotConcreteNameLookup()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { SelectedTime = new(10, 20, 0) };
        scene.Children.Add(picker); scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        picker.IsDropDownOpen = true;
        var presenter = (DrawingTimePickerPresenter)picker.LogicalChildren.OfType<DrawingPopup>().Single().Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(presenter);
        var hour = presenter.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Hour");
        var editor = new ProbeEditor { AcceptsReturn = true }; hour.Template = Parts("PART_TextBox", editor);
        presenter.FocusEditor(); Assert.IsTrue(editor.IsFocused);
        editor.Text = "12"; editor.Selection = new(0, 2); editor.OnTextComposition(new("13"));
        KeyPress(editor, Key.Enter); Assert.IsTrue(picker.IsDropDownOpen); Assert.AreEqual(new TimeSpan(10, 20, 0), picker.SelectedTime);
        editor.OnTextComposition(new("")); KeyPress(editor, Key.Enter);
        Assert.AreEqual(new TimeSpan(12, 20, 0), picker.SelectedTime); Assert.IsFalse(picker.IsDropDownOpen);
    }

    [TestMethod]
    public void IndependentEditorUsesMeasuredCaretHitAndRangesAndReleasesItsLayouts()
    {
        using var editor = new ProbeEditor { Text = "123", Foreground = new SolidColorBrush(Colors.Black) };
        using var scene = Mount(editor, editor);
        var context = new GeometryContext(); editor.Draw(context);
        Assert.AreEqual(new Rect(24, 0, 1, 18), editor.CaretBounds);
        Assert.IsNotNull(scene.CaretBounds);
        var created = context.Layouts.Count; editor.Draw(context); Assert.AreEqual(created, context.Layouts.Count);
        editor.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 8, Y = 4, Button = MouseButton.Left });
        editor.Draw(context); Assert.AreEqual(new TextSelection(1, 0), editor.Selection); Assert.AreEqual(1, context.Hits);
        editor.Selection = new(0, 2); editor.Draw(context); Assert.IsTrue(context.RangeQueries > 0);
        editor.OnTextComposition(new("九")); editor.Draw(context); Assert.AreEqual("九3", context.Layouts.Last().Request.Text);
        editor.ReleaseDrawingResources(); Assert.IsTrue(context.Layouts.All(layout => layout.IsDisposed)); Assert.IsNull(editor.CaretBounds);
        editor.Draw(context); Assert.IsTrue(context.Layouts.Count > created);
    }

    [TestMethod]
    public void ExplicitComposingKeyDoesNotEditOrReachNumericCommit()
    {
        using var number = new DrawingNumericUpDown { Theme = null, Value = 5 };
        var editor = new DrawingTextBox { Theme = null, AcceptsReturn = true }; number.Template = Parts("PART_TextBox", editor);
        using var scene = Mount(number, editor); editor.Text = "8";
        var args = new KeyEventArgs(Key.Enter) { IsComposing = true };
        DrawingInputRoutedEvents.RaiseKeyDown(editor, args);
        Assert.IsFalse(args.Handled); Assert.AreEqual("8", editor.Text); Assert.AreEqual(5m, number.Value);
    }

    [TestMethod]
    public void DefaultEditorPointerRouteUsesEditorOwnership()
    {
        using var scene = new DrawingScene(null);
        using var editor = new DrawingTextBox { Theme = null, Text = "abc" };
        editor.Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingTextBoxResources.Create(), typeof(DrawingTextBox));
        scene.Children.Add(editor); scene.Arrange(new(0, 0, 200, 35)); editor.Arrange(new(20, 0, 160, 35));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); var context = new GeometryContext();
        var presenter = editor.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter"); presenter.Draw(context);
        var previous = editor.LayoutRect; var hits = 0; editor.PointerPressed += (_, _) => hits++;
        var target = scene.HitTest(new(34, 10));
        Assert.AreSame(editor, target, $"Target={target?.GetType().Name}, before={previous}, after={editor.LayoutRect}, scene={scene.LayoutRect}");
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 34, Y = 10, Button = MouseButton.Left, PointerId = 0 });
        presenter.Draw(context);
        Assert.AreEqual(1, hits, $"Selection={editor.Selection.Start},{editor.Selection.Length}");
        Assert.AreEqual(new TextSelection(1, 0), editor.Selection);
    }

    [TestMethod]
    public void IndependentEditorIsAvailableToGenericNativeTextHostWithoutFullTextBox()
    {
        using var editor = new ProbeEditor { Text = "A😀B", Width = 200 };
        using var scene = Mount(editor, editor);
        editor.Arrange(new(0, 0, 200, 35)); // Raw Scene children retain explicit placement.
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var nodes = bridge.Snapshot();
        Assert.AreEqual(1, nodes.Count, $"scene={scene.LayoutRect}, editor={editor.LayoutRect}, parent={editor.VisualParent?.GetType().Name}, semantic={editor is IDrawingSemanticElement}");
        var node = nodes.Single();
        Assert.AreEqual(DrawingSemanticRole.TextBox, node.Role);
        Assert.IsTrue(bridge.TryGetTextEditorPart(node.Id, out var part)); Assert.AreSame(editor, part);
        Assert.IsFalse(bridge.TryGetTextEditor(node.Id, out _));
        Assert.IsTrue(bridge.SetSelection(node.Id, 1, 3));
        Assert.IsTrue(bridge.TryGetTextState(node.Id, out var state)); Assert.AreEqual(new TextSelection(1, 2), state.Selection);
        Assert.IsFalse(bridge.ReplaceTextRange(node.Id, 2, 1, "x"));
        Assert.IsTrue(bridge.ReplaceTextRange(node.Id, 1, 2, "中")); Assert.AreEqual("A中B", editor.Text);
        part.SelectText(1, 2); editor.OnTextComposition(new("文"));
        Assert.AreEqual("A中B", part.Text); Assert.AreEqual("A文B", part.EditingState!.Text);
        Assert.IsFalse(bridge.ReplaceTextRange(node.Id, 1, 1, "x"));
        Assert.IsTrue(bridge.ReplaceTextEditingRange(node.Id, 1, 1, "新")); Assert.AreEqual("A新B", editor.Text);
        editor.IsReadOnly = true; Assert.IsFalse(bridge.SetText(node.Id, "blocked"));
        editor.IsReadOnly = false; editor.IsEnabled = false; Assert.IsFalse(bridge.SetSelection(node.Id, 0, 0));
        scene.Children.Remove(editor); Assert.IsFalse(bridge.TryGetTextEditorPart(node.Id, out _));
        Assert.IsFalse(bridge.SetText(node.Id, "stale"));
    }

    [TestMethod]
    public void IndependentEditorSemanticGeometryIsMeasuredAndInvalidatedWithTextAndStyle()
    {
        using var editor = new ProbeEditor { Text = "123", Width = 200, Foreground = new SolidColorBrush(Colors.Black) };
        using var scene = Mount(editor, editor);
        editor.Arrange(new(0, 0, 200, 35));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var id = bridge.Snapshot().Single().Id;
        Assert.IsFalse(bridge.TryGetTextGeometry(id, out _));
        var context = new GeometryContext(); editor.Draw(context);
        Assert.IsTrue(bridge.TryGetTextGeometry(id, out var first));
        Assert.IsTrue(first.TryGetCaretBounds(2, out var caret)); Assert.AreEqual(new Rect(16, 0, 1, 18), caret);
        Assert.IsTrue(bridge.ScrollTextRangeIntoView(id, 0, 3));
        var ranges = context.RangeQueries; editor.Draw(context);
        Assert.AreEqual(ranges, context.RangeQueries); // Stable geometry is not rebuilt per paint.
        editor.FontSize += 2; Assert.IsFalse(bridge.TryGetTextGeometry(id, out _));
        editor.Draw(context); Assert.IsTrue(bridge.TryGetTextGeometry(id, out var second)); Assert.AreNotSame(first, second);
        editor.Selection = new(0, 1); editor.OnTextComposition(new("九"));
        editor.Draw(context); Assert.IsFalse(bridge.TryGetTextGeometry(id, out _));
        Assert.IsTrue(bridge.TryGetTextEditingGeometry(id, out var preview)); Assert.AreEqual("九23", preview.Text);
        editor.ReleaseDrawingResources(); Assert.IsFalse(bridge.TryGetTextEditingGeometry(id, out _));
        editor.OnTextComposition(new("")); editor.Draw(context); Assert.IsTrue(bridge.TryGetTextGeometry(id, out _));
        editor.Dispose(); Assert.IsFalse(bridge.TryGetTextEditorPart(id, out _));
    }

    [TestMethod]
    public void LegacyFullEditorQueryAndMinimalQueryRemainCompatible()
    {
        using var editor = new DrawingTextBox { Theme = null, Width = 200, Height = 35 };
        using var scene = Mount(editor, editor);
        editor.Arrange(new(0, 0, 200, 35));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var id = bridge.Snapshot().Single().Id;
        Assert.IsTrue(bridge.TryGetTextEditor(id, out var full)); Assert.AreSame(editor, full);
        Assert.IsTrue(bridge.TryGetTextEditorPart(id, out var part)); Assert.AreSame(editor, part);
        bridge.SetRoot(null); Assert.IsFalse(bridge.TryGetTextEditorPart(id, out _));
    }

    [TestMethod]
    public void ComboDisposalCompletesEvenWhenEditorUnsubscriptionAndLeaseFail()
    {
        var combo = new DrawingComboBox { Theme = null, IsEditable = true };
        var editor = new ProbeEditor { FailEventRemove = true, FailRetire = true };
        combo.Template = Parts("PART_EditableTextBox", editor);
        var reservation = editor.LastReservation!;
        Assert.ThrowsExactly<AggregateException>(combo.Dispose);
        Assert.IsTrue(combo.IsDisposed); Assert.IsTrue(editor.IsDisposed);
        Assert.AreEqual(0, editor.Subscribers); Assert.AreEqual(1, editor.Retirements);
        Assert.IsFalse(reservation(new(Key.Down))); combo.Dispose(); Assert.AreEqual(1, editor.Retirements);
    }

    private sealed class GeometryContext : ITextRangeGeometryContext
    {
        public List<TextLayout> Layouts { get; } = [];
        public int Hits, RangeQueries;
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        { var layout = new Layout(request); Layouts.Add(layout); return layout; }
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) { }
        public Rect GetCaretBounds(TextLayout layout, int textPosition) => new(textPosition * 8, 0, 1, 18);
        public int HitTestTextPosition(TextLayout layout, Point point) { Hits++; return 1; }
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
        { RangeQueries++; return length == 0 ? [] : [new(start * 8, 0, length * 8, 18)]; }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new TextLayoutMetrics(new Size(request.Text.Length * 8, 18), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
    }
}
