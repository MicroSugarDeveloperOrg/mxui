using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class BindableObject : IDataValidationHost, IDataValidationPendingHost
{
    private static readonly BindablePropertyKey<BindableObject, bool> IsValidationPendingKey =
        BindableProperty<BindableObject, bool>.CreateReadOnly(nameof(IsValidationPending), false);
    public static readonly BindableProperty<BindableObject, bool> IsValidationPendingProperty = IsValidationPendingKey.BindableProperty;
    private HashSet<object>? _pendingValidators;
    private bool _publishingPending, _pendingDirty;
    public bool IsValidationPending => GetValue(IsValidationPendingProperty);
    public event EventHandler? ValidationStateChanged;
    /// <summary>UI-thread only; contributors independently own their pending state.</summary>
    public void SetValidationPending(object contributor, bool pending)
    {
        if (contributor is null) throw new ArgumentNullException(nameof(contributor));
        if (pending) (_pendingValidators ??= new()).Add(contributor);
        else _pendingValidators?.Remove(contributor);
        var value = _pendingValidators?.Count > 0;
        if (!value) _pendingValidators = null;
        // Invalid completion must publish its errors before clearing pending.
        if (_publishingValidation && !value) { _pendingDirty = true; return; }
        PublishValidationPending();
    }
    private void PublishValidationPending()
    {
        if (_publishingPending) { _pendingDirty = true; return; }
        _publishingPending = true;
        try
        {
            var passes = 0;
            do
            {
                _pendingDirty = false;
                var value = _pendingValidators?.Count > 0;
                if (_publishingValidation && !value) { _pendingDirty = true; break; }
                if (IsValidationPending != value)
                {
                    SetValue(IsValidationPendingKey, value);
                    if (!_pendingDirty) ValidationStateChanged?.Invoke(this, EventArgs.Empty);
                }
                if (++passes > 16 && _pendingDirty)
                    throw new InvalidOperationException("Validation pending state did not settle after 16 passes.");
            } while (_pendingDirty);
        }
        finally { _publishingPending = false; }
    }
    private static readonly BindablePropertyKey<BindableObject, bool> HasValidationErrorsKey =
        BindableProperty<BindableObject, bool>.CreateReadOnly(nameof(HasValidationErrors), false);
    public static readonly BindableProperty<BindableObject, bool> HasValidationErrorsProperty = HasValidationErrorsKey.BindableProperty;
    private static readonly BindablePropertyKey<BindableObject, string?> ValidationMessageKey =
        BindableProperty<BindableObject, string?>.CreateReadOnly(nameof(ValidationMessage), null);
    public static readonly BindableProperty<BindableObject, string?> ValidationMessageProperty = ValidationMessageKey.BindableProperty;
    private Dictionary<(BindableProperty Property, object Contributor), IReadOnlyList<DataValidationError>>? _validation;
    private bool _publishingValidation, _validationDirty, _validationNotificationPending;
    private string? _validationDesiredMessage;
    public bool HasValidationErrors => GetValue(HasValidationErrorsProperty);
    public string? ValidationMessage => GetValue(ValidationMessageProperty);
    public IReadOnlyList<DataValidationError> ValidationErrors { get; private set; } = Array.Empty<DataValidationError>();
    public event EventHandler? ValidationErrorsChanged;
    /// <summary>UI-thread only. Independent bindings/validators must use distinct contributor identities.</summary>
    public void SetValidationErrors(BindableProperty property, object contributor, IEnumerable<DataValidationError> errors)
    {
        if (property is null) throw new ArgumentNullException(nameof(property)); property.ValidateOwner(this);
        if (contributor is null) throw new ArgumentNullException(nameof(contributor));
        if (errors is null) throw new ArgumentNullException(nameof(errors));
        var copy = errors.ToArray();
        if (copy.Any(error => error is null)) throw new ArgumentException("Errors cannot contain null.", nameof(errors));
        if (copy.Length == 0)
        {
            // An absent contribution cannot change the aggregate. In particular,
            // valid model refreshes must not flatten unrelated conversion errors.
            if (_validation?.Remove((property, contributor)) != true) return;
        }
        else (_validation ??= new())[(property, contributor)] = Array.AsReadOnly(copy);
        PublishValidation();
    }
    public void ClearValidationErrors(BindableProperty property, object contributor)
    { if (_validation?.Remove((property, contributor)) == true) PublishValidation(); }
    private void PublishValidation()
    {
        if (_publishingValidation)
        {
            if (!SameValidationErrors()) _validationDirty = true;
            return;
        }
        _publishingValidation = true;
        try
        {
            var passes = 0;
            do
            {
                _validationDirty = false;
                PublishValidationOnce();
                if (++passes > 16 && _validationDirty)
                    throw new InvalidOperationException("Validation errors did not settle after 16 passes.");
            } while (_validationDirty);
        }
        finally
        {
            _publishingValidation = false;
            if (_pendingDirty) PublishValidationPending();
        }
    }
    private bool SameValidationErrors()
    {
        var index = 0; var same = true;
        if (_validation is not null)
            foreach (var values in _validation.Values)
                for (var item = 0; item < values.Count; item++)
                {
                    var error = values[item];
                    if (index >= ValidationErrors.Count || error.Message != ValidationErrors[index].Message ||
                        error.Kind != ValidationErrors[index].Kind) same = false;
                    index++;
                }
        return same && index == ValidationErrors.Count;
    }
    private void PublishValidationOnce()
    {
        if (_validation?.Count == 0) _validation = null;
        // Still store the latest contributor snapshot, but don't allocate a new
        // combined snapshot just to discover that observable messages are equal.
        if (!SameValidationErrors())
        {
            var errors = _validation?.Values.SelectMany(values => values).ToArray() ?? Array.Empty<DataValidationError>();
            ValidationErrors = Array.AsReadOnly(errors);
            _validationDesiredMessage = errors.Length == 0 ? null : string.Join("\n", errors.Select(error => error.Message).Distinct());
            _validationNotificationPending = true;
        }
        if (!_validationNotificationPending) return;
        // Bindable setters intentionally reject same-property recursion. Settle
        // reentrant error updates after each setter returns, not inside its guard.
        SetValue(HasValidationErrorsKey, ValidationErrors.Count != 0);
        if (_validationDirty) return;
        SetValue(ValidationMessageKey, _validationDesiredMessage);
        if (_validationDirty) return;
        RaisePropertyChanged(nameof(ValidationErrors));
        if (_validationDirty) return;
        _validationNotificationPending = false;
        ValidationErrorsChanged?.Invoke(this, EventArgs.Empty);
    }
}
