using System;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 类型安全的依赖属性。携带强类型默认值与回调签名。
/// 所有类型化委托在 Create 时通过闭包捕获，运行时无反射（AOT 友好）。
/// </summary>
public sealed class BindableProperty<TOwner, TProperty> : BindableProperty, IReferenceIdentityBindableProperty
    where TOwner : class
{
    /// <summary>强类型默认值。</summary>
    public new TProperty DefaultValue => ((PropertyMetadata<TOwner, TProperty>)Metadata).DefaultValue;

    /// <summary>强类型强制转换回调。</summary>
    public new Func<TOwner, TProperty, TProperty>? CoerceValue => ((PropertyMetadata<TOwner, TProperty>)Metadata).CoerceValue;

    /// <summary>强类型变更后回调。</summary>
    public new Action<TOwner, TProperty, TProperty>? PropertyChanged => ((PropertyMetadata<TOwner, TProperty>)Metadata).PropertyChanged;

    /// <summary>强类型变更前回调。</summary>
    public new Action<TOwner, TProperty, TProperty>? PropertyChanging => ((PropertyMetadata<TOwner, TProperty>)Metadata).PropertyChanging;

    /// <summary>强类型验证回调。</summary>
    public new Func<TOwner, TProperty, bool>? ValidateValue => ((PropertyMetadata<TOwner, TProperty>)Metadata).ValidateValue;

    /// <summary>强类型绑定变更回调。</summary>
    public new Action<TOwner, BindingBase?, BindingBase?>? BindingChanging => ((PropertyMetadata<TOwner, TProperty>)Metadata).BindingChanging;

    /// <summary>强类型元数据。</summary>
    public new PropertyMetadata<TOwner, TProperty> Metadata => (PropertyMetadata<TOwner, TProperty>)base.Metadata;

    private BindableProperty(
        string name,
        PropertyMetadata<TOwner, TProperty> metadata,
        bool isAttached = false,
        bool isReadOnly = false,
        bool inherits = false,
        BindablePropertyOptions options = BindablePropertyOptions.None,
        Type? declaringType = null)
        : base(name, typeof(TOwner), typeof(TProperty), metadata,
              isAttached, isReadOnly, inherits, options, declaringType)
    {
    }

    // ---- 工厂：标准依赖属性 ----
    public static BindableProperty<TOwner, TProperty> Create(
        string name,
        TProperty defaultValue,
        Func<TOwner, TProperty, TProperty>? coerceValue = null,
        Action<TOwner, TProperty, TProperty>? propertyChanging = null,
        Action<TOwner, TProperty, TProperty>? propertyChanged = null,
        Func<TOwner, TProperty, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TOwner, BindingBase?, BindingBase?>? bindingChanging = null,
        bool inherits = false,
        BindablePropertyOptions options = BindablePropertyOptions.None)
    {
        var metadata = new PropertyMetadata<TOwner, TProperty>(
            defaultValue, defaultValueCreator, coerceValue, propertyChanging,
            propertyChanged, validateValue, bindingChanging, defaultBindingMode);

        return new BindableProperty<TOwner, TProperty>(
            name, metadata, isAttached: false, isReadOnly: false, inherits: inherits, options: options);
    }

    // ---- 工厂：附加属性 ----
    public static BindableProperty<TOwner, TProperty> CreateAttached(
        string name,
        TProperty defaultValue,
        Func<TOwner, TProperty, TProperty>? coerceValue = null,
        Action<TOwner, TProperty, TProperty>? propertyChanging = null,
        Action<TOwner, TProperty, TProperty>? propertyChanged = null,
        Func<TOwner, TProperty, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TOwner, BindingBase?, BindingBase?>? bindingChanging = null,
        bool inherits = false,
        BindablePropertyOptions options = BindablePropertyOptions.None)
        => CreateAttached(typeof(TOwner), name, defaultValue, coerceValue, propertyChanging, propertyChanged,
            validateValue, defaultValueCreator, defaultBindingMode, bindingChanging, inherits, options);

    /// <summary>Declare an attached property in a separate helper type while retaining
    /// TOwner as its target contract. The original overload keeps its binary signature.</summary>
    public static BindableProperty<TOwner, TProperty> CreateAttached(
        Type declaringType,
        string name,
        TProperty defaultValue,
        Func<TOwner, TProperty, TProperty>? coerceValue = null,
        Action<TOwner, TProperty, TProperty>? propertyChanging = null,
        Action<TOwner, TProperty, TProperty>? propertyChanged = null,
        Func<TOwner, TProperty, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TOwner, BindingBase?, BindingBase?>? bindingChanging = null,
        bool inherits = false,
        BindablePropertyOptions options = BindablePropertyOptions.None)
    {
        if (declaringType is null) throw new ArgumentNullException(nameof(declaringType));
        var metadata = new PropertyMetadata<TOwner, TProperty>(
            defaultValue, defaultValueCreator, coerceValue, propertyChanging,
            propertyChanged, validateValue, bindingChanging, defaultBindingMode);

        return new BindableProperty<TOwner, TProperty>(
            name, metadata, isAttached: true, isReadOnly: false,
            inherits: inherits, options: options, declaringType: declaringType);
    }

    // ---- 工厂：只读依赖属性 ----
    public static BindablePropertyKey<TOwner, TProperty> CreateReadOnly(
        string name,
        TProperty defaultValue,
        Action<TOwner, TProperty, TProperty>? propertyChanging = null,
        Action<TOwner, TProperty, TProperty>? propertyChanged = null,
        Func<TOwner, TProperty, TProperty>? coerceValue = null,
        Func<TOwner, TProperty, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TOwner, BindingBase?, BindingBase?>? bindingChanging = null,
        BindablePropertyOptions options = BindablePropertyOptions.None)
    {
        var metadata = new PropertyMetadata<TOwner, TProperty>(
            defaultValue, defaultValueCreator, coerceValue, propertyChanging,
            propertyChanged, validateValue, bindingChanging, defaultBindingMode);

        var property = new BindableProperty<TOwner, TProperty>(
            name, metadata, isAttached: false, isReadOnly: true, options: options);
        var key = new BindablePropertyKey<TOwner, TProperty>(property);
        property.Key = key;
        return key;
    }

    // ---- 工厂：只读附加属性 ----
    public static BindablePropertyKey<TOwner, TProperty> CreateAttachedReadOnly(
        string name,
        TProperty defaultValue,
        Action<TOwner, TProperty, TProperty>? propertyChanging = null,
        Action<TOwner, TProperty, TProperty>? propertyChanged = null,
        Func<TOwner, TProperty, TProperty>? coerceValue = null,
        Func<TOwner, TProperty, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TOwner, BindingBase?, BindingBase?>? bindingChanging = null,
        BindablePropertyOptions options = BindablePropertyOptions.None)
    {
        var metadata = new PropertyMetadata<TOwner, TProperty>(
            defaultValue, defaultValueCreator, coerceValue, propertyChanging,
            propertyChanged, validateValue, bindingChanging, defaultBindingMode);

        var property = new BindableProperty<TOwner, TProperty>(
            name, metadata, isAttached: true, isReadOnly: true,
            options: options, declaringType: typeof(TOwner));
        var key = new BindablePropertyKey<TOwner, TProperty>(property);
        property.Key = key;
        return key;
    }

    // ---- 追加所有者 ----
    /// <summary>为另一个类型登记同一个属性，使用独立的元数据，返回这个属性自身并保留强类型。
    /// 不会复制原所有者的回调。须在创建使用者之前登记。</summary>
    public BindableProperty<TOwner, TProperty> AddOwner<TNewOwner>(
        TProperty defaultValue,
        Func<TNewOwner, TProperty, TProperty>? coerceValue = null,
        Action<TNewOwner, TProperty, TProperty>? propertyChanging = null,
        Action<TNewOwner, TProperty, TProperty>? propertyChanged = null,
        Func<TNewOwner, TProperty, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TNewOwner, BindingBase?, BindingBase?>? bindingChanging = null)
        where TNewOwner : BindableObject
    {
        AddOwner<TNewOwner, TProperty>(defaultValue, coerceValue, propertyChanging, propertyChanged,
            validateValue, defaultValueCreator, defaultBindingMode, bindingChanging);
        return this;
    }
}
