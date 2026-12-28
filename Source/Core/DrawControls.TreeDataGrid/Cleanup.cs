namespace MicroSugar.Mxui.DrawControls;
internal sealed class TreeGridCleanup
{
    private List<Exception>? _errors;
    public bool HasErrors => _errors is { Count: > 0 };
    public void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            (_errors ??= new()).Add(error);
        }
    }

    public void Dispose(IDisposable? value)
    {
        if (value is not null)
            Run(value.Dispose);
    }

    public void ThrowIfAny()
    {
        if (_errors?.Count == 1)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(_errors[0]).Throw();
        if (_errors?.Count > 1)
            throw new AggregateException(_errors);
    }
}
