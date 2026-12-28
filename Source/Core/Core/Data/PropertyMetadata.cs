using System;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 依赖属性元数据：默认值、强制转换、变更回调、验证回调等。
/// 非泛型基类存储 object? 类型的默认值和非类型化委托包装。
/// </summary>
public class PropertyMetadata
{
    /// <summary>默认值（装箱引用，Create 时单次装箱）。</summary>
    public object? DefaultValue { get; internal set; }

    /// <summary>默认值创建委托（用于可变默认值，如每实例独立的 List）。</summary>
    public Func<BindableObject, object?>? DefaultValueCreator { get; internal set; }

    /// <summary>强制转换回调（非类型化包装）。</summary>
    public Func<object, object?, object?>? CoerceValue { get; internal set; }

    /// <summary>属性变更后回调（非类型化包装，参数: owner, oldValue, newValue）。</summary>
    public Action<object, object?, object?>? PropertyChanged { get; internal set; }

    /// <summary>属性变更前回调（非类型化包装，参数: owner, oldValue, newValue）。</summary>
    public Action<object, object?, object?>? PropertyChanging { get; internal set; }

    /// <summary>值验证回调（非类型化包装，返回 false 则拒绝赋值）。</summary>
    public Func<object, object?, bool>? ValidateValue { get; internal set; }

    /// <summary>绑定变更回调（owner, oldBinding, newBinding）。</summary>
    public Action<object, BindingBase?, BindingBase?>? BindingChanging { get; internal set; }

    /// <summary>默认绑定模式。</summary>
    public BindingMode DefaultBindingMode { get; internal set; } = BindingMode.OneWay;

    internal PropertyMetadata() { }
}

/// <summary>
/// 强类型依赖属性元数据。构造时同步建立基类的非类型化闭包包装，
/// 使运行时 SetValue 路径无需反射即可调用类型化回调。
/// </summary>
public sealed class PropertyMetadata<TOwner, TProperty> : PropertyMetadata
    where TOwner : class
{
    /// <summary>强类型默认值。</summary>
    public new TProperty DefaultValue { get; internal set; } = default!;

    /// <summary>强类型强制转换回调。</summary>
    public new Func<TOwner, TProperty, TProperty>? CoerceValue { get; internal set; }

    /// <summary>强类型变更后回调。</summary>
    public new Action<TOwner, TProperty, TProperty>? PropertyChanged { get; internal set; }

    /// <summary>强类型变更前回调。</summary>
    public new Action<TOwner, TProperty, TProperty>? PropertyChanging { get; internal set; }

    /// <summary>强类型验证回调。</summary>
    public new Func<TOwner, TProperty, bool>? ValidateValue { get; internal set; }

    /// <summary>强类型绑定变更回调。</summary>
    public new Action<TOwner, BindingBase?, BindingBase?>? BindingChanging { get; internal set; }

    internal PropertyMetadata() { }

    /// <summary>
    /// 构造强类型元数据并同步建立非类型化闭包包装。
    /// </summary>
    internal PropertyMetadata(
        TProperty defaultValue,
        Func<BindableObject, object?>? defaultValueCreator,
        Func<TOwner, TProperty, TProperty>? coerce,
        Action<TOwner, TProperty, TProperty>? propertyChanging,
        Action<TOwner, TProperty, TProperty>? propertyChanged,
        Func<TOwner, TProperty, bool>? validateValue,
        Action<TOwner, BindingBase?, BindingBase?>? bindingChanging,
        BindingMode defaultBindingMode)
    {
        DefaultValue = defaultValue;
        base.DefaultValue = defaultValue;
        DefaultValueCreator = defaultValueCreator;

        CoerceValue = coerce;
        base.CoerceValue = coerce is null ? null : (o, v) => coerce((TOwner)o, (TProperty)(v ?? default!));

        PropertyChanging = propertyChanging;
        base.PropertyChanging = propertyChanging is null ? null : (o, old, @new) => propertyChanging((TOwner)o, (TProperty)(old ?? default!), (TProperty)(@new ?? default!));

        PropertyChanged = propertyChanged;
        base.PropertyChanged = propertyChanged is null ? null : (o, old, @new) => propertyChanged((TOwner)o, (TProperty)(old ?? default!), (TProperty)(@new ?? default!));

        ValidateValue = validateValue;
        base.ValidateValue = validateValue is null ? null : (o, v) => validateValue((TOwner)o, (TProperty)(v ?? default!));

        BindingChanging = bindingChanging;
        base.BindingChanging = bindingChanging is null ? null : (o, oldB, newB) => bindingChanging((TOwner)o, oldB, newB);

        DefaultBindingMode = defaultBindingMode;
        base.DefaultBindingMode = defaultBindingMode;
    }
}
