namespace MicroSugar.Mxui.Data;

/// <summary>
/// 每个 BindableObject 实例上每个 BindableProperty 的存储上下文。
/// 存储在 BindableObject._properties 字典中，按 BindableProperty 引用索引。
/// </summary>
internal sealed class BindablePropertyContext
{
    /// <summary>当前有效值。</summary>
    public object? Value { get; internal set; }

    /// <summary>值的来源。</summary>
    public ValueSource ValueSource { get; internal set; } = ValueSource.Default;

    /// <summary>样式、模板、状态样式和动画等可独立撤销的值贡献。</summary>
    internal List<BindableValueEntry>? Entries;

    /// <summary>关联的绑定表达式（若有）。</summary>
    public BindingBase? BindingExpression { get; internal set; }

    /// <summary>防重入标志：当前正在 SetValue 时为 true。</summary>
    internal bool IsSetting;

    /// <summary>Protect attachment/detachment from recursive lifecycle changes.</summary>
    internal bool IsChangingBinding;
}

internal sealed class BindableValueEntry
{
    internal BindableValueEntry(
        object provider,
        BindableValuePriority priority,
        object? value,
        long order,
        long sequence)
    {
        Provider = provider;
        Priority = priority;
        Value = value;
        Order = order;
        Sequence = sequence;
    }

    internal object Provider { get; }
    internal BindableValuePriority Priority { get; set; }
    internal object? Value { get; set; }
    internal long Order { get; set; }
    internal long Sequence { get; }
}
