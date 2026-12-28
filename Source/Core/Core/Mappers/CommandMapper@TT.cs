namespace MicroSugar.Mxui;

public class CommandMapper<TVirtualView, TViewHandler> : CommandMapper, ICommandMapper<TVirtualView, TViewHandler>
    where TVirtualView : IVirtualView
    where TViewHandler : IViewHandler
{
    public CommandMapper()
    {
    }

    public CommandMapper(ICommandMapper chained)
        : base(chained)
    {
    }

    public Action<TViewHandler, TVirtualView, object?> this[string key]
    {
        get
        {
            var action = GetCommand(key) ?? throw new IndexOutOfRangeException($"Unable to find mapping for '{key}'.");
            return new Action<TViewHandler, TVirtualView, object?>((h, v, o) => action.Invoke(h, v, o));
        }
        set => Add(key, value);
    }


    /// <summary>
    /// 注册一条两参命令（忽略 args）。空值检查放在这里而不是基类的 <c>SetPropertyCore</c>，
    /// 理由同 <see cref="PropertyMapper{TVirtualView,TViewHandler}.Add"/>：
    /// 本方法会先把调用方的委托包一层再交下去，下层看到的永远是包装 lambda。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
    public void Add(string key, Action<TViewHandler, TVirtualView> action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        SetPropertyCore(key, (h, v, _) => action((TViewHandler)h, (TVirtualView)v));
    }

    /// <summary>
    /// 注册一条三参命令（接收 args）。同上，空值检查在本层完成。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
    public void Add(string key, Action<TViewHandler, TVirtualView, object?> action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        SetPropertyCore(key, (h, v, o) => action((TViewHandler)h, (TVirtualView)v, o));
    }
}


public class CommandMapper<TVirtualView> : CommandMapper<TVirtualView, IViewHandler>
    where TVirtualView : IVirtualView
{
    public CommandMapper()
    {
    }

    public CommandMapper(ICommandMapper chained)
        : base(chained)
    {
    }
}