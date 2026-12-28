namespace MicroSugar.Mxui.Data;

/// <summary>
/// 只读依赖属性的写入门柄。
/// 外部代码仅能访问 <see cref="BindableProperty"/>（通过 <see cref="BindableProperty"/> 属性），
/// 持有此 Key 的代码才能调用 SetValue(BindablePropertyKey, ...) 写入。
/// </summary>
public class BindablePropertyKey
{
    /// <summary>此 Key 对应的只读 BindableProperty。</summary>
    public BindableProperty BindableProperty { get; }

    internal BindablePropertyKey(BindableProperty property)
    {
        BindableProperty = property;
    }
}
