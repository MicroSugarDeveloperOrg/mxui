namespace MicroSugar.Mxui.macOS;

internal sealed class MacWindowCloseRequest
{
    private bool _notifying, _closed;
    private long _nextRequest, _approvedRequest;

    internal bool IsApproved => _approvedRequest != 0;

    internal void Request(Action<WindowClosingEventArgs> closing, Func<bool> isCurrent, Action close)
    {
        var request = Approve(closing, isCurrent);
        if (request == 0) return;
        try { close(); }
        finally { Finish(request); }
    }

    internal long Approve(Action<WindowClosingEventArgs> closing, Func<bool> isCurrent)
    {
        if (_notifying || IsApproved || _closed) return 0;

        _notifying = true;
        try
        {
            var args = new WindowClosingEventArgs(isCancelable: true);
            closing(args);
            return args.Cancel || _closed || !isCurrent() ? 0 : _approvedRequest = ++_nextRequest;
        }
        finally { _notifying = false; }
    }

    internal void Finish(long request)
    {
        if (_approvedRequest == request) _approvedRequest = 0;
    }

    internal bool Complete()
    {
        if (_closed) return false;
        _approvedRequest = 0;
        _closed = true;
        return true;
    }

    internal void Reopen() => _closed = false;

    internal void Reset()
    {
        _approvedRequest = 0;
        Reopen();
    }
}
