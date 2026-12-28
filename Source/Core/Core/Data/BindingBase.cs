namespace MicroSugar.Mxui.Data;

/// <summary>
/// 绑定基类，供 PropertyMetadata 和 BindablePropertyContext 引用，
/// 不耦合具体 Binding 实现。
/// </summary>
public abstract class BindingBase : IDisposable
{
    public BindingMode Mode { get; protected set; } = BindingMode.OneWay;

    /// <summary>将绑定附加到目标属性。由 BindableObject 统一管理生命周期。</summary>
    internal virtual void Attach(BindableObject target, BindableProperty targetProperty)
        => throw new NotSupportedException($"{GetType().FullName} does not support attachment through BindableObject.SetBinding.");

    /// <summary>在替换现有绑定前验证目标兼容性，避免破坏仍在运行的旧绑定。</summary>
    internal virtual void ValidateTarget(BindableObject target, BindableProperty targetProperty)
        => throw new NotSupportedException($"{GetType().FullName} does not support attachment through BindableObject.SetBinding.");

    /// <summary>Writes the current target value to the source now (standard BindingExpression.UpdateSource); used by an
    /// Explicit or LostFocus <see cref="UpdateSourceTrigger"/>. Returns false when this binding does not write its source.</summary>
    public virtual bool UpdateSource() => false;

    /// <summary>解除事件订阅并释放绑定持有的对象。</summary>
    public virtual void Dispose() { }
}
