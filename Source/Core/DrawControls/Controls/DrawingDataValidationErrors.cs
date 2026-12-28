using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML DataValidationErrors: a content wrapper for control templates that shows its owner's validation
/// errors. The owner is <see cref="Owner"/> when set, otherwise the templated parent, so a theme writes
/// <c>&lt;DrawingDataValidationErrors&gt;…content…&lt;/DrawingDataValidationErrors&gt;</c> and its own template decides
/// where the message goes (<see cref="ErrorMessage"/>, <see cref="HasErrors"/>, and the <c>:error</c> pseudo-class).
/// The wrapper only mirrors the owner's state; it never contributes errors of its own.
/// </summary>
[DrawingPseudoClasses("error")]
public class DrawingDataValidationErrors : DrawingContentControl
{
    public static readonly BindableProperty<DrawingDataValidationErrors, IDataValidationHost?> OwnerProperty =
        BindableProperty<DrawingDataValidationErrors, IDataValidationHost?>.Create(nameof(Owner), null, propertyChanged: static (s, _, _) => s.Attach());
    private static readonly BindablePropertyKey<DrawingDataValidationErrors, bool> HasErrorsKey =
        BindableProperty<DrawingDataValidationErrors, bool>.CreateReadOnly(nameof(HasErrors), false);
    public static readonly BindableProperty<DrawingDataValidationErrors, bool> HasErrorsProperty = HasErrorsKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDataValidationErrors, string?> ErrorMessageKey =
        BindableProperty<DrawingDataValidationErrors, string?>.CreateReadOnly(nameof(ErrorMessage), null);
    public static readonly BindableProperty<DrawingDataValidationErrors, string?> ErrorMessageProperty = ErrorMessageKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDataValidationErrors, IReadOnlyList<DataValidationError>> ErrorsKey =
        BindableProperty<DrawingDataValidationErrors, IReadOnlyList<DataValidationError>>.CreateReadOnly(nameof(Errors), Array.Empty<DataValidationError>());
    public static readonly BindableProperty<DrawingDataValidationErrors, IReadOnlyList<DataValidationError>> ErrorsProperty = ErrorsKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingDataValidationErrors, IReadOnlyList<object?>> DisplayErrorsKey =
        BindableProperty<DrawingDataValidationErrors, IReadOnlyList<object?>>.CreateReadOnly(nameof(DisplayErrors), Array.Empty<object?>());
    /// <summary>The owner's errors as presented: each error passed through <see cref="GetErrorConverter"/>. One observable list
    /// per wrapper, updated in place (empty while there are none), so the template presenting it with
    /// <see cref="ErrorTemplate"/> is built once and follows changes instead of being rebuilt.</summary>
    public static readonly BindableProperty<DrawingDataValidationErrors, IReadOnlyList<object?>> DisplayErrorsProperty = DisplayErrorsKey.BindableProperty;
    private readonly System.Collections.ObjectModel.ObservableCollection<object?> _display = new();
    public IReadOnlyList<object?> DisplayErrors => GetValue(DisplayErrorsProperty);
    /// <summary>Standard ErrorTemplate: the template for the whole <see cref="DisplayErrors"/> list (the theme provides a
    /// default that shows one line per error).</summary>
    public static readonly BindableProperty<DrawingDataValidationErrors, IDrawingDataTemplate?> ErrorTemplateProperty =
        BindableProperty<DrawingDataValidationErrors, IDrawingDataTemplate?>.Create(nameof(ErrorTemplate), null);
    public IDrawingDataTemplate? ErrorTemplate { get => GetValue(ErrorTemplateProperty); set => SetValue(ErrorTemplateProperty, value); }
    /// <summary>Standard ErrorConverter (attached): converts each error of the element it is set on (the owner, or this
    /// wrapper) before it is presented, e.g. to a message object for a custom ErrorTemplate.</summary>
    public static readonly BindableProperty<DrawingElement, Func<object?, object?>?> ErrorConverterProperty =
        BindableProperty<DrawingElement, Func<object?, object?>?>.CreateAttached("ErrorConverter", null,
            propertyChanged: static (element, _, _) => { if (element is DrawingDataValidationErrors errors) errors.Refresh(); });
    public static Func<object?, object?>? GetErrorConverter(DrawingElement element) => element.GetValue(ErrorConverterProperty);
    public static void SetErrorConverter(DrawingElement element, Func<object?, object?>? converter) => element.SetValue(ErrorConverterProperty, converter);

    /// <summary>The element whose errors are shown; null means the templated parent.</summary>
    public IDataValidationHost? Owner { get => GetValue(OwnerProperty); set => SetValue(OwnerProperty, value); }
    public bool HasErrors => GetValue(HasErrorsProperty);
    /// <summary>The owner's validation message (the first error).</summary>
    public string? ErrorMessage => GetValue(ErrorMessageProperty);
    public IReadOnlyList<DataValidationError> Errors => GetValue(ErrorsProperty);

    private IDataValidationHost? _observed;
    private bool _suspended;

    public DrawingDataValidationErrors()
    {
        SetValue(DisplayErrorsKey, new System.Collections.ObjectModel.ReadOnlyObservableCollection<object?>(_display));
        Loaded += static (s, _) => { var self = (DrawingDataValidationErrors)s!; self._suspended = false; self.Attach(); };
        Unloaded += static (s, _) => { var self = (DrawingDataValidationErrors)s!; self._suspended = true; self.Attach(); };
    }

    /// <summary>The owner currently observed (explicit or templated parent).</summary>
    public IDataValidationHost? EffectiveOwner => Owner ?? TemplatedParent as IDataValidationHost;

    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Attach(); }
    protected override void OnDispose() { _suspended = true; Attach(); base.OnDispose(); }

    private void Attach()
    {
        var next = !_suspended && !IsDisposed ? EffectiveOwner : null;
        if (!ReferenceEquals(next, _observed))
        {
            if (_observed is not null) _observed.ValidationErrorsChanged -= Changed;
            if (_observed is DrawingElement oldOwner) oldOwner.PropertyChanged -= OwnerPropertyChanged;
            _observed = next;
            if (next is not null) next.ValidationErrorsChanged += Changed;
            if (next is DrawingElement newOwner && !ReferenceEquals(newOwner, this)) newOwner.PropertyChanged += OwnerPropertyChanged;
        }
        if (!_suspended) Refresh(); // a detached wrapper keeps its last state until it returns
    }

    private void Changed(object? sender, EventArgs e) => Refresh();
    private void OwnerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    { if (e.PropertyName == ErrorConverterProperty.Name && !_suspended) Refresh(); }

    private void Refresh()
    {
        if (IsDisposed) return;
        var hasErrors = _observed?.HasValidationErrors == true;
        var errors = _observed?.ValidationErrors ?? Array.Empty<DataValidationError>();
        SetValue(HasErrorsKey, hasErrors);
        SetValue(ErrorMessageKey, hasErrors ? _observed!.ValidationMessage : null);
        SetValue(ErrorsKey, errors);
        Present(hasErrors ? errors : Array.Empty<DataValidationError>());
    }

    // Update the presented list in place: only changed entries raise notifications.
    private void Present(IReadOnlyList<DataValidationError> errors)
    {
        var converter = errors.Count == 0 ? null : (_observed is DrawingElement owner ? GetErrorConverter(owner) : null) ?? GetErrorConverter(this);
        for (var i = 0; i < errors.Count; i++)
        {
            var value = converter is null ? errors[i] : converter(errors[i]);
            if (i < _display.Count) { if (!Equals(_display[i], value)) _display[i] = value; }
            else _display.Add(value);
        }
        while (_display.Count > errors.Count) _display.RemoveAt(_display.Count - 1);
    }

    protected override bool IsPseudoClassSource(BindableProperty property) => property == HasErrorsProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (HasErrors && !HasValidationErrors) yield return "error";
    }
}
