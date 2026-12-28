namespace MicroSugar.Mxui;

public class RetrievePlatformValueRequest<T>
{
    bool _hasResult;
    T? _result;

    public T Result => _hasResult ? _result! : throw new InvalidOperationException("No result value was set.");

    internal bool TryGetResult(out T result)
    {
        result = _result!;
        return _hasResult;
    }

    public void SetResult(T result)
    {
        if (_hasResult)
            throw new InvalidOperationException("Request already had a result value set.");

        _result = result;
        _hasResult = true;
    }

    public bool TrySetResult(T result)
    {
        if (_hasResult)
            return false;

        _result = result;
        _hasResult = true;

        return true;
    }
}
