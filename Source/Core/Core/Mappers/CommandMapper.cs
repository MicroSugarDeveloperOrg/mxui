using Command = System.Action<MicroSugar.Mxui.IViewHandler, MicroSugar.Mxui.IVirtualView, object?>;

namespace MicroSugar.Mxui;

public class CommandMapper : ICommandMapper
{
    public CommandMapper()
    {
    }

    public CommandMapper(ICommandMapper chained)
    {
        Chained = chained;
    }

    private protected readonly Dictionary<string, Command> _mapper = new(StringComparer.Ordinal);

    /// <summary>
    /// 注册一条命令映射。与属性映射那条约定保持一致：同一个 mapper 内重复注册同名命令
    /// 直接抛，而不是静默覆盖 —— 差异在于属性映射还有一份合并快照会把"丢掉了哪一个"
    /// 藏得更深，命令映射至少还有 <see cref="GetCommand"/> 的第一命中语义可查，
    /// 但"键存在却永远走到错误的那一个"同样属于最难查的坏法。
    ///
    /// <para>
    /// 同样不受影响的是"子覆盖上游"：平台级共享上游（例如 Android 的
    /// <c>MxuiPlatformCommands.Default</c>）注册 <c>LayoutCommands.SetFrame</c>、
    /// 而各控件 handler 的 CommandMapper 也注册同名键，这是设计内的覆盖
    /// （上游在另一个实例里），不会被拦。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
    /// <exception cref="InvalidOperationException">同一个 mapper 实例重复注册了 <paramref name="key"/>。</exception>
    private protected virtual void SetPropertyCore(string key, Command action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (_mapper.ContainsKey(key))
            throw new InvalidOperationException(
                $"CommandMapper 重复注册键 '{key}'：同一个 mapper 内一个键只能有一个命令（后者会静默覆盖前者）。" +
                "若确实要覆盖，请把旧命令放到 chained 上游里。");

        _mapper[key] = action;
    }

    private protected virtual bool InvokeCore(string key, IViewHandler viewHandler, IVirtualView virtualView, object? args)
    {
        if (!viewHandler.CanInvokeMappers())
            return false;

        var action = GetCommand(key);
        if (action is null) return false;
        action?.Invoke(viewHandler, virtualView, args);
        return true;
    }

    public virtual Command? GetCommand(string key)
    {
        if (_mapper.TryGetValue(key, out var action))
            return action;
        else if (Chained is not null)
            return Chained.GetCommand(key);
        else
            return null;
    }

    public bool Invoke(IViewHandler viewHandler, IVirtualView? virtualView, string property, object? args)
    {
        if (virtualView is null)
            return false;

        return InvokeCore(property, viewHandler, virtualView, args);
    }

    public ICommandMapper? Chained
    {
        get => field;
        set => field = value;
    }
}
