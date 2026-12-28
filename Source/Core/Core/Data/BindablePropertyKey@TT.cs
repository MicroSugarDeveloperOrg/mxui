namespace MicroSugar.Mxui.Data;

/// <summary>
/// 类型安全的只读依赖属性门柄。
/// </summary>
public sealed class BindablePropertyKey<TOwner, TProperty> : BindablePropertyKey
    where TOwner : class
{
    /// <summary>强类型 BindableProperty。</summary>
    public new BindableProperty<TOwner, TProperty> BindableProperty { get; }

    internal BindablePropertyKey(BindableProperty<TOwner, TProperty> property)
        : base(property)
    {
        BindableProperty = property;
    }
}
