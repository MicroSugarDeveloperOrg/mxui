namespace MicroSugar.Mxui;

public abstract class PropertyMapper : IPropertyMapper
{
    public PropertyMapper()
    {

    }

    public PropertyMapper(params IPropertyMapper[]? chained)
    {
        Chained = chained;
    }

    private protected readonly Dictionary<string, Action<IViewHandler, IVirtualView>> _mapper = new(StringComparer.Ordinal);

    List<string>? _updatePropertiesKeys;
    List<Action<IViewHandler, IVirtualView>>? _updatePropertiesMappers;
    Dictionary<string, Action<IViewHandler, IVirtualView>?>? _cachedMappers;


    List<string> UpdatePropertiesKeys => _updatePropertiesKeys ?? SnapshotMappers().UpdatePropertiesKeys;
    List<Action<IViewHandler, IVirtualView>> UpdatePropertiesMappers => _updatePropertiesMappers ?? SnapshotMappers().UpdatePropertiesMappers;
    Dictionary<string, Action<IViewHandler, IVirtualView>?> CachedMappers => _cachedMappers ?? SnapshotMappers().CachedMappers;

    /// <summary>
    /// 链式上游。设置它会清掉本实例自己的合并快照（<see cref="ClearMergedMappers"/>）。
    ///
    /// <para>
    /// <b>缓存失效的方向是单向的（刻意的，不是疏漏）</b>：本实例只知道自己变了，
    /// 不会去通知"把我当上游"的其它 mapper。所以一旦某个 mapper 被下游链上并被
    /// 取过快照（<see cref="SnapshotMappers"/>），它<b>之后</b>再注册新键，
    /// 下游那份快照不会自动失效。
    /// </para>
    ///
    /// <para>
    /// 这条约束靠"上游在静态构造期一次建好"来满足：全框架共享的上游只有
    /// <see cref="ViewHandler.ViewMapper"/> 与 <see cref="ViewHandler.ViewCommandMapper"/>，
    /// 两者都是 <c>static readonly</c> —— 只能被初始化一次，不存在"建好后再改"的窗口。
    /// 新增全局上游时必须沿用同样的"静态一次成型"约定，否则需要把失效改成双向的。
    /// </para>
    /// </summary>
    public IPropertyMapper[]? Chained
    {
        get => field;
        set
        {
            field = value;
            ClearMergedMappers();
        }
    }

    /// <summary>
    /// 返回<b>合并后</b>的键集合：先上游、后本实例，<b>每个键只出现一次</b>。
    ///
    /// <para>
    /// <b>为什么必须去重</b>：子 mapper 覆盖上游同名键是设计内的模式（见 <see cref="Chained"/>），
    /// 所以同一条链上同一个键出现两次是正常的 —— 但对外暴露"键集合"时不该重复，
    /// 否则任何按本方法遍历去做登记 / 校验的调用方都会把同一个键处理两遍。
    /// 此前去重只发生在 <see cref="SnapshotMappers"/> 这一层私有实现里，
    /// 于是公开的 <see cref="GetKeys"/> 和内部快照对"键集合"的理解并不一致。
    /// </para>
    ///
    /// <para>
    /// <b>这里的顺序不代表解析优先级</b>：本方法把上游排在前面，
    /// 而 <see cref="GetProperty"/> 的语义是"本实例优先、再依次问上游"（后出现的那个赢）。
    /// 两者不一致是有意的：前者回答"这个键从哪来"，后者回答"这个键归谁管"。
    /// </para>
    /// </summary>
    public virtual IEnumerable<string> GetKeys()
    {
        // 与本类 _mapper 用同一个比较器，避免"大小写不敏感地认为重复"这种不一致。
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var chainedPropertyMappers = Chained;
        if (chainedPropertyMappers is not null)
        {
            // 从离自己最远的上游开始，保持"父在前"的顺序与改造前一致。
            for (int i = chainedPropertyMappers.Length - 1; i >= 0; i--)
            {
                foreach (var key in chainedPropertyMappers[i].GetKeys())
                {
                    if (seen.Add(key))
                        yield return key;
                }
            }
        }

        // 本实例自己的键排在最后。
        foreach (var key in _mapper.Keys)
        {
            if (seen.Add(key))
                yield return key;
        }
    }

    public Action<IViewHandler, IVirtualView>? GetProperty(string key)
    {
        if (_mapper.TryGetValue(key, out var action))
            return action;

        var chainedPropertyMappers = Chained;
        if (chainedPropertyMappers is not null)
        {
            foreach (var ch in chainedPropertyMappers)
            {
                var returnValue = ch.GetProperty(key);
                if (returnValue != null)
                    return returnValue;
            }
        }

        return default;
    }

    public void UpdateProperties(IViewHandler viewHandler, IVirtualView virtualView)
    {
        if (virtualView == null || !viewHandler.CanInvokeMappers())
            return;

        foreach (var mapper in UpdatePropertiesMappers)
            mapper(viewHandler, virtualView);
    }

    public void UpdateProperty(IViewHandler viewHandler, IVirtualView virtualView, string property)
    {
        if (virtualView == null || !viewHandler.CanInvokeMappers())
            return;

        TryUpdatePropertyCore(property, viewHandler, virtualView);
    }

    internal bool TryUpdatePropertyCore(string key, IViewHandler viewHandler, IVirtualView virtualView)
    {
        var cachedMappers = CachedMappers;
        if (cachedMappers.TryGetValue(key, out var action))
        {
            if (action is not null)
            {
                action(viewHandler, virtualView);
                return true;
            }

            return false;
        }

        var mapper = GetProperty(key);
        cachedMappers[key] = mapper;

        if (mapper is not null)
        {
            mapper(viewHandler, virtualView);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 注册一条属性映射。这是 <see cref="PropertyMapper{TVirtualView,TViewHandler}"/> 的索引器
    /// 与 <c>Add</c> 的唯一落点。
    ///
    /// <para>
    /// <b>两处静默失败在这里被改成明确失败</b>：
    /// </para>
    ///
    /// <list type="number">
    /// <item>
    /// <b>重复注册同名键</b>：<see cref="_mapper"/> 是 <see cref="Dictionary{TKey,TValue}"/>，
    /// 索引器赋值本身就会<b>静默</b>覆盖旧映射；而 <see cref="SnapshotMappers"/> 又对
    /// 合并后的键做字符串 <c>Distinct()</c> 去重，于是"被丢掉的到底是哪一个"从外部完全看不出来。
    /// 同一个 mapper 内一个键只该有一个含义，重复注册必然是笔误，所以直接抛。
    /// <b>注意这不影响"子覆盖上游"</b> —— 上游的键在<b>别的实例</b>里，
    /// 子 mapper 注册同名键属于设计内的覆盖模式（见 <see cref="Chained"/>），这里不会拦。
    /// </item>
    /// <item>
    /// <b><paramref name="action"/> 为 null</b>：以前会被下游的 <c>action?.Invoke</c>
    /// 静默吞掉（键存在、永远不生效），现在注册时就拦下。
    /// </item>
    /// </list>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
    /// <exception cref="InvalidOperationException">同一个 mapper 实例重复注册了 <paramref name="key"/>。</exception>
    protected virtual void SetPropertyCore(string key, Action<IViewHandler, IVirtualView> action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        if (_mapper.ContainsKey(key))
            throw new InvalidOperationException(
                $"PropertyMapper 重复注册键 '{key}'：同一个 mapper 内一个键只能有一个映射（后者会静默覆盖前者）。" +
                "若确实要覆盖，请把旧映射放到 chained 上游里。");

        _mapper[key] = action;
        ClearMergedMappers();
    }

    private (List<string> UpdatePropertiesKeys, List<Action<IViewHandler, IVirtualView>> UpdatePropertiesMappers, Dictionary<string, Action<IViewHandler, IVirtualView>?> CachedMappers) SnapshotMappers()
    {
        var updatePropertiesKeys = GetKeys().Distinct().ToList();
        var updatePropertiesMappers = new List<Action<IViewHandler, IVirtualView>>(updatePropertiesKeys.Count);
        var cachedMappers = new Dictionary<string, Action<IViewHandler, IVirtualView>?>(updatePropertiesKeys.Count);

        foreach (var key in updatePropertiesKeys)
        {
            var mapper = GetProperty(key)!;
            updatePropertiesMappers.Add(mapper);
            cachedMappers[key] = mapper;
        }

        _updatePropertiesKeys = updatePropertiesKeys;
        _updatePropertiesMappers = updatePropertiesMappers;
        _cachedMappers = cachedMappers;

        return (updatePropertiesKeys, updatePropertiesMappers, cachedMappers);
    }

    void ClearMergedMappers()
    {
        _updatePropertiesMappers = null;
        _updatePropertiesKeys = null;
        _cachedMappers = null;
    }
}
