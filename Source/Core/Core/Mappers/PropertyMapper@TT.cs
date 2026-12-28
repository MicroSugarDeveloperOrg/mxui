namespace MicroSugar.Mxui;

public class PropertyMapper<TVirtualView, TViewHandler> : PropertyMapper, IPropertyMapper<TVirtualView, TViewHandler>
    where TVirtualView : IVirtualView
    where TViewHandler : IViewHandler
{
    public PropertyMapper()
    {
    }

    public PropertyMapper(params IPropertyMapper[] chained)
        : base(chained)
    {
    }

    public Action<TViewHandler, TVirtualView> this[string key]
    {
        get
        {
            var action = GetProperty(key) ?? throw new IndexOutOfRangeException($"Unable to find mapping for '{key}'.");
            return new Action<TViewHandler, TVirtualView>((h, v) => action.Invoke(h, v));
        }
        set => Add(key, value);
    }

    /// <summary>
    /// 注册一条映射。空值检查<b>必须在这里</b>，不能只放在基类的 <c>SetPropertyCore</c>：本方法会把调用方的委托
    /// 包一层（为了做 <typeparamref name="TVirtualView"/> 的类型收敛）再交下去，
    /// 所以下层看到的永远是那个包装 lambda、永远不为 null。
    /// 放在这里的意义不是"防抛异常"，而是让 <c>action?.Invoke</c> 那条静默失效
    /// 在注册时就暴露 —— 否则会得到一个"键存在、永远不生效"的映射。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
    public void Add(string key, Action<TViewHandler, TVirtualView> action)
    {
        if (action is null)
            throw new ArgumentNullException(nameof(action));

        SetPropertyCore(key, (h, v) =>
        {
            if (v is TVirtualView vv)
                action((TViewHandler)h, vv);
            else if (Chained != null)
            {
                foreach (var chain in Chained)
                {
                    if (chain is PropertyMapper propertyMapper)
                    {
                        if (propertyMapper.TryUpdatePropertyCore(key, h, v))
                            break;
                    }
                    else if (chain.GetProperty(key) != null)
                    {
                        chain.UpdateProperty(h, v, key);
                        break;
                    }
                }
            }
        });
    }
}


public class PropertyMapper<TVirtualView> : PropertyMapper<TVirtualView, IViewHandler>
    where TVirtualView : IVirtualView
{
    public PropertyMapper()
    {
    }

    public PropertyMapper(params IPropertyMapper[] chained)
        : base(chained)
    {
    }
}