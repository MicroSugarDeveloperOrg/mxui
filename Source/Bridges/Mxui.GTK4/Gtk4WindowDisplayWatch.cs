namespace MicroSugar.Mxui.GTK4;

/// <summary>仅在窗口已显示期间响应原生信号并比较当前屏幕身份，不启动轮询。</summary>
internal sealed class Gtk4WindowDisplayWatch
{
    readonly Func<string?> _read;
    readonly Action _changed;
    string? _last;
    bool _active;
    internal Gtk4WindowDisplayWatch(Func<string?> read, Action changed)
        => (_read, _changed) = (read, changed);
    internal void Start()
    {
        if (_active) return;
        _active = true;
        try
        {
            Refresh();
        }
        catch { Stop(); throw; }
    }
    internal void Refresh()
    {
        if (!_active) return;
        var current = _read();
        if (current is null || current == _last) return;
        _last = current;
        _changed(); // 第一次由 Core 建立基线；之后仍由 Core 比较并构造 Previous/Current。
    }
    internal void Stop()
    {
        _active = false;
        // 保留当前屏身份，隐藏再显示不会伪造一次屏幕切换。
    }
}
