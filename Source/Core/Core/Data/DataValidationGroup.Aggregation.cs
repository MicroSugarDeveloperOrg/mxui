namespace MicroSugar.Mxui.Data;

public sealed partial class DataValidationGroup
{
    long _membershipVersion;
    bool _refreshing, _aggregateDirty;
    int _pendingStateNotifications;
    List<DataValidationError>? _aggregateWork;
    HashSet<DataValidationError>? _seenErrors;

    void ClearAggregateWork()
    { _aggregateWork?.Clear(); _seenErrors?.Clear(); }

    // Reentrant getters, event accessors and publications must not recursively reuse
    // the scratch buffer or publish an aggregate from obsolete membership/state.
    void DrainChanges()
    {
        var passes = 0;
        while (!_disposed && (_aggregateDirty || _pendingStateNotifications != 0))
        {
            if (_aggregateDirty)
            {
                if (++passes > 128)
                    throw new InvalidOperationException("Form validation notifications did not converge.");
                _aggregateDirty = false;
                RefreshErrors();
                if (_aggregateDirty || _disposed) continue;
            }
            if (_pendingStateNotifications != 0)
            {
                --_pendingStateNotifications;
                ValidationStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    bool AggregateIsCurrent(long version, long membership)
        => !_disposed && version == ValidationVersion && membership == _membershipVersion;

    void RefreshErrors()
    {
        var version = ValidationVersion; var membership = _membershipVersion;
        ClearAggregateWork();
        for (var i = 0; i < _hosts.Count; i++)
        {
            // Always read business state, even when HasValidationErrors is false.
            var errors = _hosts[i].Host.ValidationErrors;
            if (!AggregateIsCurrent(version, membership)) return;
            var count = errors.Count;
            if (!AggregateIsCurrent(version, membership)) return;
            for (var j = 0; j < count; j++)
            {
                var error = errors[j];
                if (!AggregateIsCurrent(version, membership)) return;
                _seenErrors ??= new HashSet<DataValidationError>();
                if (!_seenErrors.Add(error)) continue;
                (_aggregateWork ??= new List<DataValidationError>()).Add(error);
            }
        }
        var length = _aggregateWork?.Count ?? 0;
        var unchanged = length == ValidationErrors.Count;
        for (var i = 0; unchanged && i < length; i++)
            unchanged = _aggregateWork![i].Message == ValidationErrors[i].Message &&
                _aggregateWork[i].Kind == ValidationErrors[i].Kind;
        if (unchanged) return;
        if (length == 0) { PublishEmptyErrors(); return; }
        // The public snapshot never aliases scratch storage or a host's mutable list.
        var snapshot = _aggregateWork!.ToArray();
        ValidationErrors = Array.AsReadOnly(snapshot);
        ValidationMessage = string.Join("\n", snapshot.Select(error => error.Message).Distinct());
        ValidationErrorsChanged?.Invoke(this, EventArgs.Empty);
    }

    void PublishEmptyErrors()
    {
        if (ValidationErrors.Count == 0) return;
        ValidationErrors = Array.Empty<DataValidationError>(); ValidationMessage = null;
        ValidationErrorsChanged?.Invoke(this, EventArgs.Empty);
    }

    void WakeValidationWaiters()
    {
        var changed = _stateChanged; _stateChanged = null;
        changed?.TrySetResult(true);
    }
}
