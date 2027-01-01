using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ValidationAndAutoCompleteContractTests
{
    IMxuiApplication? _previousApplication;
    [TestInitialize]
    public void IsolateGlobalDispatcher() { _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup]
    public void RestoreGlobalDispatcher() => MxuiApplication.SharedApplication = _previousApplication!;
    sealed class Model : INotifyDataErrorInfo, INotifyPropertyChanged
    {
        public string Text { get; set; } = "original";
        public string? Error;
        EventHandler<DataErrorsChangedEventArgs>? _errors;
        public int Subscribers;
        public bool HasErrors => Error is not null;
        public IEnumerable GetErrors(string? propertyName) => propertyName == nameof(Text) && Error is not null ? new[] { Error } : Array.Empty<string>();
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged { add { _errors += value; Subscribers++; } remove { _errors -= value; Subscribers--; } }
        public event PropertyChangedEventHandler? PropertyChanged;
        public void NotifyError(string? error) { Error = error; _errors?.Invoke(this, new(nameof(Text))); }
        public void NotifyValue(string text) { Text = text; PropertyChanged?.Invoke(this, new(nameof(Text))); }
    }
    [TestMethod]
    public void ContributorsAndFormSummaryDoNotClearOtherValidators()
    {
        using var field = new DrawingTextBox(); using var group = new DataValidationGroup();
        var a = new object(); var b = new object(); group.Add(field); group.Add(field);
        field.SetValidationErrors(DrawingTextBox.TextProperty, a, [new("first")]);
        field.SetValidationErrors(DrawingTextBox.TextProperty, b, [new("second")]);
        Assert.AreEqual(2, group.ValidationErrors.Count);
        field.ClearValidationErrors(DrawingTextBox.TextProperty, a);
        Assert.AreEqual("second", group.ValidationMessage);
        group.Remove(field); Assert.IsFalse(group.HasValidationErrors); Assert.IsTrue(field.HasValidationErrors);
    }
    [TestMethod]
    public void ModelObserverRetargetAndDisposeReleaseAsyncErrorSubscriptions()
    {
        using var field = new DrawingTextBox(); var first = new Model(); var second = new Model();
        using var observer = new DataValidationObserver(field, DrawingTextBox.TextProperty, static action => action());
        observer.Observe(first, nameof(Model.Text)); first.NotifyError("bad"); Assert.IsTrue(field.HasValidationErrors);
        observer.Observe(second, nameof(Model.Text)); Assert.AreEqual(0, first.Subscribers); Assert.IsFalse(field.HasValidationErrors);
        first.NotifyError("late"); Assert.IsFalse(field.HasValidationErrors);
        second.NotifyError("current"); Assert.AreEqual("current", field.ValidationMessage);
        observer.Dispose(); Assert.AreEqual(0, second.Subscribers); Assert.IsFalse(field.HasValidationErrors);
    }
    [TestMethod]
    public void QueuedOldModelErrorCannotRestoreDisposedContribution()
    {
        using var field = new DrawingTextBox(); var model = new Model(); Action? queued = null;
        var observer = new DataValidationObserver(field, DrawingTextBox.TextProperty, action => queued = action);
        observer.Observe(model, nameof(Model.Text)); model.NotifyError("late"); observer.Dispose(); queued!();
        Assert.IsFalse(field.HasValidationErrors); Assert.AreEqual(0, model.Subscribers);
    }
    [TestMethod]
    public void TypedTwoWayWriterErrorsAreVisibleAndRecoverWithoutLosingEditedText()
    {
        using var field = new DrawingTextBox(); var model = new Model();
        field.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<Model, string>(model, static source => source.Text,
            nameof(Model.Text), BindingMode.TwoWay, static (source, value) => { if (value == "bad") throw new FormatException("invalid"); source.Text = value; }));
        Assert.AreEqual("original", field.Text);
        field.Text = "bad"; Assert.AreEqual("bad", field.Text); Assert.AreEqual("original", model.Text);
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, field.ValidationErrors.Single().Kind);
        field.Text = "valid"; Assert.AreEqual("valid", model.Text); Assert.IsFalse(field.HasValidationErrors);
        field.ClearBinding(DrawingTextBox.TextProperty); Assert.AreEqual(0, model.Subscribers);
    }
    sealed class RejectingConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value as string == "bad" ? throw new FormatException("conversion rejected") : value;
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value as string == "bad" ? throw new FormatException("write rejected") : value;
    }
    [TestMethod]
    public void CompatibilityBindingConversionAndWriteErrorsRecoverInTheSameBag()
    {
        using var field = new DrawingTextBox(); var model = new Model();
        var binding = new Binding(model, nameof(Model.Text), BindingMode.TwoWay).SetConverter(new RejectingConverter());
        field.SetBinding(DrawingTextBox.TextProperty, binding);
        model.NotifyValue("bad"); Assert.AreEqual("original", field.Text);
        Assert.AreEqual(DataValidationErrorKind.Conversion, field.ValidationErrors.Single().Kind);
        model.NotifyValue("good"); Assert.IsFalse(field.HasValidationErrors); Assert.AreEqual("good", field.Text);
        field.Text = "bad"; Assert.AreEqual("good", model.Text); Assert.AreEqual("bad", field.Text);
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, field.ValidationErrors.Single().Kind);
        field.Text = "fixed"; Assert.AreEqual("fixed", model.Text); Assert.IsFalse(field.HasValidationErrors);
        field.ClearBinding(DrawingTextBox.TextProperty); Assert.AreEqual(0, model.Subscribers);
    }
    sealed class NumericModel : INotifyPropertyChanged
    {
        public int Count { get; set; } = 42;
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
    }
    sealed class WrongTypeOrEmptyNumericConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value?.ToString() ?? "";
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value switch
            {
                "" => "", // wrong type (string) returned for int target -> PropertyInfo.SetValue throws ArgumentException
                "cast" => throw new InvalidCastException("bad cast"),
                "null" => null, // null returned for non-nullable int
                string s => int.Parse(s, CultureInfo.InvariantCulture),
                _ => value
            };
    }
    [TestMethod]
    public void CompatibilityBindingWrongTypeOrInvalidCastWriteBecomesSourceWriteValidationError()
    {
        using var field = new DrawingTextBox(); var model = new NumericModel();
        var binding = new Binding(model, nameof(NumericModel.Count), BindingMode.TwoWay)
            .SetConverter(new WrongTypeOrEmptyNumericConverter());
        field.SetBinding(DrawingTextBox.TextProperty, binding);
        Assert.AreEqual("42", field.Text);

        // Wrong type returned by converter ("") must not escape as unhandled ArgumentException.
        field.Text = "";
        Assert.AreEqual(42, model.Count);
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, field.ValidationErrors.Single().Kind);

        // InvalidCastException thrown by converter must not escape either.
        field.Text = "cast";
        Assert.AreEqual(42, model.Count);
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, field.ValidationErrors.Single().Kind);

        // Valid write clears the validation error.
        field.Text = "99";
        Assert.AreEqual(99, model.Count);
        Assert.IsFalse(field.HasValidationErrors);

        // Returning null for non-nullable int via reflection SetValue sets default(int) (0) without throwing.
        field.Text = "null";
        Assert.AreEqual(0, model.Count);
        Assert.IsFalse(field.HasValidationErrors);

        field.ClearBinding(DrawingTextBox.TextProperty);
    }

    [TestMethod]
    public void CompatibilityBindingSuspendsModelErrorsWhenTheDrawingRootUnloads()
    {
        using var scene = new DrawingScene(); using var field = new DrawingTextBox(); var model = new Model();
        field.SetBinding(DrawingTextBox.TextProperty, new Binding(model, nameof(Model.Text)));
        scene.Children.Add(field); scene.OnLoaded(); model.NotifyError("invalid"); Assert.IsTrue(field.HasValidationErrors);
        scene.Children.Remove(field); Assert.AreEqual(0, model.Subscribers); Assert.IsFalse(field.HasValidationErrors);
        scene.Children.Add(field); Assert.AreEqual(1, model.Subscribers); Assert.IsTrue(field.HasValidationErrors);
    }
    [TestMethod]
    public void DrawingPathModelValidationSuspendsOnDetachAndResumesOnAttach()
    {
        using var scene = new DrawingScene(); using var field = new DrawingTextBox(); var model = new Model();
        field.DataContext = model;
        field.SetDataContextBinding(DrawingTextBox.TextProperty, new DrawingBindingPathSegment(typeof(Model), static source => ((Model)source).Text, nameof(Model.Text)));
        scene.OnLoaded();
        scene.Children.Add(field); model.NotifyError("invalid"); Assert.IsTrue(field.HasValidationErrors);
        scene.Children.Remove(field); Assert.AreEqual(0, model.Subscribers); Assert.IsFalse(field.HasValidationErrors);
        scene.Children.Add(field); Assert.AreEqual(1, model.Subscribers); Assert.IsTrue(field.HasValidationErrors);
        field.ClearBinding(DrawingTextBox.TextProperty); Assert.AreEqual(0, model.Subscribers);
    }
    [TestMethod]
    public void ValidationMessageMeasuresAndClearsItselfWithoutCallerLayoutCallbacks()
    {
        using var field = new DrawingTextBox(); using var message = new DrawingValidationMessage { Target = field };
        Assert.IsFalse(message.IsVisible);
        var token = new object(); field.SetValidationErrors(DrawingTextBox.TextProperty, token, [new("required")]);
        Assert.IsTrue(message.IsVisible); Assert.AreEqual("required", message.Text);
        Assert.IsTrue(field.SemanticName!.Contains("required"));
        field.ClearValidationErrors(DrawingTextBox.TextProperty, token); Assert.IsFalse(message.IsVisible);
    }
    [TestMethod]
    public void TypedBindingAlsoSuspendsModelValidationWhenTheDrawingRootUnloads()
    {
        using var scene = new DrawingScene(); using var field = new DrawingTextBox(); var model = new Model();
        field.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<Model, string>(model, static source => source.Text, nameof(Model.Text)));
        scene.Children.Add(field); scene.OnLoaded(); model.NotifyError("invalid"); Assert.IsTrue(field.HasValidationErrors);
        scene.Children.Remove(field); Assert.AreEqual(0, model.Subscribers); Assert.IsFalse(field.HasValidationErrors);
        scene.Children.Add(field); Assert.AreEqual(1, model.Subscribers); Assert.IsTrue(field.HasValidationErrors);
    }
    [TestMethod]
    public void EditableComboFilteringKeepsOriginalSelectionIndicesAndFreeText()
    {
        using var combo = new DrawingComboBox { ItemsSource = new[] { "Alpha", "Beta", "Alpine" }, IsEditable = true };
        combo.Text = "al"; CollectionAssert.AreEqual(new object?[] { "Alpha", "Alpine" }, combo.Suggestions.ToArray());
        Assert.AreEqual(-1, combo.SelectedIndex);
        combo.SelectedIndex = 2; Assert.AreEqual("Alpine", combo.Text); Assert.AreEqual("Alpine", combo.SelectedItem);
        combo.Text = "unlisted"; Assert.AreEqual(-1, combo.SelectedIndex); Assert.AreEqual("unlisted", combo.Text); Assert.AreEqual(0, combo.Suggestions.Count);
    }
    [TestMethod]
    public void ContainsSearchAndCollectionUpdatesRebuildCandidateSnapshot()
    {
        var source = new ObservableCollection<string> { "Alpha", "Beta" };
        using var combo = new DrawingAutoCompleteBox { ItemsSource = source, TextSearchMode = DrawingTextSearchMode.Contains };
        Assert.AreEqual(0, combo.Suggestions.Count); combo.Text = "ta"; Assert.AreEqual("Beta", combo.Suggestions.Single());
        source.Add("Delta"); Assert.AreEqual(2, combo.Suggestions.Count);
        combo.IsTextSearchEnabled = false; Assert.AreEqual(3, combo.Suggestions.Count);
    }
    [TestMethod]
    public void StandardFilterModesCoverNoneEqualsCaseAndOrdinal()
    {
        var source = new ObservableCollection<string> { "Alpha", "alpha", "Alphabet", "Beta" };
        using var combo = new DrawingAutoCompleteBox { ItemsSource = source };
        string[] Run(DrawingTextSearchMode mode, string text) { combo.TextSearchMode = mode; combo.Text = text; return combo.Suggestions.Cast<string>().ToArray(); }
        CollectionAssert.AreEqual(new[] { "Alpha", "alpha", "Alphabet" }, Run(DrawingTextSearchMode.StartsWith, "al"));
        CollectionAssert.AreEqual(new[] { "Alpha", "Alphabet" }, Run(DrawingTextSearchMode.StartsWithCaseSensitive, "Al"));
        CollectionAssert.AreEqual(new[] { "alpha" }, Run(DrawingTextSearchMode.StartsWithOrdinalCaseSensitive, "al"));
        CollectionAssert.AreEqual(new[] { "Alpha", "alpha" }, Run(DrawingTextSearchMode.Equals, "ALPHA"));
        CollectionAssert.AreEqual(new[] { "Alpha" }, Run(DrawingTextSearchMode.EqualsOrdinalCaseSensitive, "Alpha"));
        CollectionAssert.AreEqual(new[] { "Alphabet" }, Run(DrawingTextSearchMode.ContainsCaseSensitive, "bet"));
        Assert.AreEqual(4, Run(DrawingTextSearchMode.None, "zzz").Length, "None keeps every item.");
        combo.TextFilter = static (query, text) => query is not null && text?.EndsWith(query, StringComparison.Ordinal) == true;
        CollectionAssert.AreEqual(new[] { "Alpha", "alpha" }, Run(DrawingTextSearchMode.Custom, "pha"), "Custom uses the text filter.");
    }
    sealed class Suggestions : IDrawingSuggestionProvider
    {
        public readonly List<(CancellationToken Token, TaskCompletionSource<IReadOnlyList<object?>> Completion)> Calls = new();
        public Task<IReadOnlyList<object?>> SearchAsync(string text, CancellationToken cancellationToken)
        { var completion = new TaskCompletionSource<IReadOnlyList<object?>>(); Calls.Add((cancellationToken, completion)); return completion.Task; }
    }
    [TestMethod]
    public async Task AsyncSuggestionsIgnoreOldCompletionClearRowsAndCancelOnDispose()
    {
        var provider = new Suggestions(); using var combo = new DrawingAutoCompleteBox { SuggestionProvider = provider };
        combo.Text = "a"; var first = provider.Calls.Last();
        combo.Text = "b"; var second = provider.Calls.Last(); Assert.IsTrue(first.Token.IsCancellationRequested);
        second.Completion.SetResult(new object?[] { "Beta" }); await Task.Yield(); Assert.AreEqual("Beta", combo.Suggestions.Single());
        first.Completion.SetResult(new object?[] { "Alpha" }); await Task.Yield(); Assert.AreEqual("Beta", combo.Suggestions.Single());
        combo.Text = "c"; var third = provider.Calls.Last(); Assert.AreEqual(0, combo.Suggestions.Count);
        combo.Dispose(); Assert.IsTrue(third.Token.IsCancellationRequested); third.Completion.SetResult(new object?[] { "late" }); await Task.Yield();
        Assert.AreEqual(0, combo.Suggestions.Count);
    }
    [TestMethod]
    public async Task AsyncSuggestionFailuresAreReportedNotFaultedIntoTheUi()
    {
        var provider = new Suggestions(); using var combo = new DrawingAutoCompleteBox { SuggestionProvider = provider, Text = "q" };
        provider.Calls.Last().Completion.SetException(new IOException("offline")); await Task.Yield();
        Assert.AreEqual("offline", combo.SearchError); Assert.IsFalse(combo.IsSearching); Assert.AreEqual(0, combo.Suggestions.Count);
    }
    [TestMethod]
    public async Task ClosingAndReopeningAsyncSuggestionsCancelsThenStartsAFreshQuery()
    {
        var provider = new Suggestions(); using var combo = new DrawingAutoCompleteBox { SuggestionProvider = provider, Text = "a" };
        var first = provider.Calls.Last(); combo.IsDropDownOpen = false;
        Assert.IsTrue(first.Token.IsCancellationRequested);
        combo.IsDropDownOpen = true; var second = provider.Calls.Last(); Assert.AreNotSame(first.Completion, second.Completion);
        second.Completion.SetResult(new object?[] { "Alpha" }); await Task.Yield();
        Assert.AreEqual(2, provider.Calls.Count); Assert.AreEqual("Alpha", combo.Suggestions.Single());
        first.Completion.SetResult(new object?[] { "late" }); await Task.Yield();
        Assert.AreEqual("Alpha", combo.Suggestions.Single());
    }
    [TestMethod]
    public void DefaultTemplateContainsLiveEditorOnlyForEditableMode()
    {
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        using var combo = new DrawingComboBox(); scene.Children.Add(combo);
        var editor = combo.TemplateNameScope!.Find<DrawingTextBox>("PART_EditableTextBox"); Assert.IsNotNull(editor); Assert.IsFalse(editor.IsVisible);
        combo.IsEditable = true; Assert.IsTrue(editor.IsVisible); combo.Text = "hello"; Assert.AreEqual("hello", editor.Text);
        editor.Text = "edited"; Assert.AreEqual("edited", combo.Text);
        combo.IsEditable = false; Assert.IsFalse(editor.IsVisible);
    }
    [TestMethod]
    public void EditableKeyboardPreviewDoesNotCommitUntilEnterAndPreservesSourceIndex()
    {
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        using var combo = new DrawingComboBox { ItemsSource = new[] { "Beta", "Alpha", "Alpine" }, IsEditable = true };
        scene.Children.Add(combo); scene.Arrange(new(0, 0, 400, 300)); combo.Arrange(new(0, 0, 220, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox"); editor.Focus(); editor.Text = "al";
        scene.OnKeyDown(new(Key.Down)); Assert.IsTrue(combo.IsDropDownOpen);
        Assert.AreEqual(-1, combo.SelectedIndex); Assert.AreEqual("al", combo.Text);
        scene.OnKeyDown(new(Key.Return)); Assert.IsFalse(combo.IsDropDownOpen);
        Assert.AreEqual(1, combo.SelectedIndex); Assert.AreEqual("Alpha", combo.SelectedSuggestion); Assert.AreEqual("Alpha", combo.Text);
        editor.Focus(); scene.OnKeyDown(new(Key.F4)); Assert.IsTrue(combo.IsDropDownOpen);
        scene.OnKeyDown(new(Key.F4)); Assert.IsFalse(combo.IsDropDownOpen);
        editor.Focus(); editor.Text = "unlisted"; scene.OnKeyDown(new(Key.Escape));
        Assert.IsFalse(combo.IsDropDownOpen); Assert.AreEqual("unlisted", combo.Text); Assert.AreEqual(-1, combo.SelectedIndex);
    }
    [TestMethod]
    [Timeout(10000)]
    public void FirstTextInputCanBeDeletedWithoutLosingFocusOrReenteringPopupLayout()
    {
        foreach (var autoComplete in new[] { false, true })
        {
            using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
            using DrawingComboBox combo = autoComplete ? new DrawingAutoCompleteBox() : new DrawingComboBox { IsEditable = true };
            combo.ItemsSource = new[] { "Alpha", "Alpine", "Beta" }; scene.Children.Add(combo);
            scene.Arrange(new(0, 0, 400, 300)); combo.Arrange(new(0, 0, 220, 32)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
            var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox"); editor.Focus();
            var bounds = DrawingSemanticTree.GetBounds(scene, editor)!.Value;
            scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = bounds.X + 12, Y = bounds.Y + 12 });
            var events = 0; combo.TextChanged += (_, _) => { if (++events > 12) throw new InvalidOperationException("Text update reentered."); };
            scene.OnTextInput(new("a")); Assert.AreEqual("a", editor.Text); Assert.AreEqual("a", combo.Text);
            scene.OnKeyDown(new(Key.Back)); Assert.AreEqual("", editor.Text); Assert.AreEqual("", combo.Text); Assert.AreSame(editor, scene.FocusedElement);
            scene.OnTextInput(new("first")); editor.Selection = new(0, editor.Text.Length);
            scene.OnKeyDown(new(Key.Delete)); Assert.AreEqual("", editor.Text); Assert.AreEqual("", combo.Text); Assert.AreSame(editor, scene.FocusedElement);
        }
    }
    [TestMethod]
    public void TypedBindingGetterMayDetachItselfWithoutPublishingOrLeakingValidationErrors()
    {
        using var field = new DrawingTextBox(); var model = new Model(); var detach = false;
        field.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<Model, string>(model, source =>
        {
            if (detach) { field.ClearBinding(DrawingTextBox.TextProperty); throw new FormatException("retired getter"); }
            return source.Text;
        }, nameof(Model.Text)));
        detach = true; model.NotifyValue("late");
        Assert.IsFalse(field.HasValidationErrors); Assert.AreEqual(0, model.Subscribers);
    }
    [TestMethod]
    public void NonvisualDefinitionValidationBorrowsGridScopeButUsesTheDefinitionErrorBag()
    {
        using var scene = new DrawingScene(); using var grid = new DrawingGrid(); var row = new RowDefinition(); var model = new Model();
        grid.RowDefinitions.Add(row); grid.DataContext = model; scene.Children.Add(grid); scene.OnLoaded();
        grid.BindDefinition(row, RowDefinition.HeightProperty, null,
            new DrawingBindingPathSegment(typeof(Model), static source => ((Model)source).Text == "bad" ? throw new FormatException("bad track") : GridLength.Pixels(28), nameof(Model.Text)));
        Assert.AreEqual(GridLength.Pixels(28), row.Height);
        model.NotifyError("model track"); Assert.IsTrue(row.HasValidationErrors); Assert.IsFalse(grid.HasValidationErrors);
        model.NotifyValue("bad"); Assert.IsTrue(row.ValidationErrors.Any(error => error.Kind == DataValidationErrorKind.Conversion));
        model.NotifyError(null); model.NotifyValue("good"); Assert.IsFalse(row.HasValidationErrors);
        scene.Children.Remove(grid); Assert.AreEqual(0, model.Subscribers);
        scene.Children.Add(grid); Assert.AreEqual(1, model.Subscribers);
        row.ClearBinding(RowDefinition.HeightProperty); Assert.AreEqual(0, model.Subscribers);
    }
    [TestMethod]
    public void NonvisualInputBindingValidationUsesDeclarationBagAndOwnerLifetime()
    {
        using var scene = new DrawingScene(); using var owner = new DrawingPanel(); var model = new Model();
        var declaration = new KeyBinding(); owner.InputBindings.Add(declaration); owner.DataContext = model;
        scene.Children.Add(owner); scene.OnLoaded();
        owner.BindInputBinding(declaration, InputBinding.CommandParameterProperty, null,
            new DrawingBindingPathSegment(typeof(Model), static source => ((Model)source).Text, nameof(Model.Text)));
        Assert.AreEqual("original", declaration.CommandParameter);
        model.NotifyError("bad parameter"); Assert.IsTrue(declaration.HasValidationErrors); Assert.IsFalse(owner.HasValidationErrors);
        scene.Children.Remove(owner); Assert.AreEqual(0, model.Subscribers); Assert.IsFalse(declaration.HasValidationErrors);
        scene.Children.Add(owner); Assert.AreEqual(1, model.Subscribers); Assert.IsTrue(declaration.HasValidationErrors);
        model.NotifyError(null); model.NotifyValue("next"); Assert.IsFalse(declaration.HasValidationErrors); Assert.AreEqual("next", declaration.CommandParameter);
        owner.InputBindings.Remove(declaration); Assert.AreEqual(0, model.Subscribers);
    }
    [TestMethod]
    public void CandidateRefreshPublishesOnlyTheSettledPopupAndTextStateToSceneObservers()
    {
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        using var combo = new DrawingComboBox { IsEditable = true, ItemsSource = new[] { "Alpha", "Alpine" } };
        scene.Children.Add(combo); scene.Arrange(new(0, 0, 400, 300)); combo.Arrange(new(0, 0, 220, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox"); editor.Focus();
        combo.Text = "a";
        var snapshots = new List<(string Text, int Count, bool Open)>();
        scene.Invalidated += (_, _) => snapshots.Add((combo.Text, combo.Suggestions.Count, combo.IsDropDownOpen));
        combo.Text = "no match";
        Assert.IsTrue(snapshots.Count > 0);
        Assert.IsTrue(snapshots.All(state => state == ("no match", 0, false)), "Host observers must not see a new text with the old rows or open popup.");
    }
    [TestMethod]
    public void SharedFormAndSelectSamplesExposeTheSameNewFeaturesForEveryHost()
    {
        using var sample = new RenderSampleValueControls(0);
        Assert.IsTrue(sample.EditableCity.IsEditable); Assert.IsNotNull(sample.AsyncCity.SuggestionProvider);
        using var form = new RenderSampleValidation(); Assert.IsTrue(form.NameInput.HasValidationErrors);
        form.NameInput.Text = "normal"; form.AgeInput.Text = "25"; Assert.IsFalse(form.AgeInput.HasValidationErrors);
        form.AgeInput.Text = "abc"; Assert.IsTrue(form.AgeInput.HasValidationErrors);
        Assert.IsTrue(RenderSampleGalleryPage.Categories.Contains("数据录入 / 表单校验"));
    }
    [TestMethod]
    public void DataGridModelErrorsBlockCommitThenClearAndReleaseEveryErrorSubscription()
    {
        var model = new Model();
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        using var grid = new DrawingDataGrid { Width = 420, Height = 260, ItemsSource = new[] { model } };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Text", Width = GridLength.Pixels(200),
            Binding = new DrawingDataGridValueAccessor<Model, string>(static source => source.Text,
                static (source, value) => { source.Text = value; source.NotifyError(value == "bad" ? "model rejected" : null); },
                DrawingDataGridValueParsers.String, nameof(Model.Text)) });
        scene.Children.Add(grid); scene.Arrange(new(0, 0, 600, 400)); scene.OnLoaded(); grid.Arrange(new(0, 0, 420, 260));
        grid.SelectedIndex = 0; Assert.IsTrue(grid.BeginEdit());
        var cell = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").FindCell(0, 0)!;
        var editor = (DrawingTextBox)cell.Content!; editor.Text = "bad";
        Assert.IsFalse(grid.CommitEdit()); Assert.IsTrue(editor.HasValidationErrors); Assert.IsTrue(cell.HasValidationErrors);
        Assert.IsTrue(cell.SemanticName!.Contains("model rejected"));
        editor.Text = "good"; Assert.IsTrue(grid.CommitEdit()); Assert.IsFalse(cell.HasValidationErrors); Assert.IsFalse(grid.HasValidationErrors);
        Assert.IsTrue(editor.IsDisposed); grid.Dispose(); Assert.AreEqual(0, model.Subscribers);
    }
}
