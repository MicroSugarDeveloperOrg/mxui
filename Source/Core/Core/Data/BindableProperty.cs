using System;
using System.Collections.Generic;

namespace MicroSugar.Mxui.Data;

internal interface IReferenceIdentityBindableProperty { }

/// <summary>
/// MAUI 风格依赖属性元数据。声明属性名、所有者类型、值类型、默认值、
/// 强制转换、变更/验证回调和绑定模式。通过 Create/CreateAttached/CreateReadOnly
/// 注册，在 Create 时通过闭包捕获类型化委托，使运行时 SetValue 路径无反射（AOT 友好）。
/// </summary>
public class BindableProperty
{
    // Custom property subclasses may override equality/hash behavior. Their
    // context lookups retain the ordinary dictionary path.
    private readonly bool _hasReferenceIdentity;
    internal const int InheritedValueStorageCapacity = 64;
    // Assigned under RegistryGate before publication, then immutable.
    internal int InheritanceStorageIndex = -1;
    // Set once any object stores a value context for this inheritable property,
    // and never cleared. An inherited read resolves to the nearest ancestor's own
    // value, else the reader's own default. Until some object holds a context,
    // every reader sees its default whatever its ancestry, so a parent change
    // cannot alter the value or need to notify descendants.
    private volatile bool _hasInheritanceContext;
    internal bool HasInheritanceContext => _hasInheritanceContext;
    internal void MarkInheritanceContext() => _hasInheritanceContext = true;
    private static int _nextInheritanceStorageIndex;
    private static readonly object RegistryGate = new();
    private static readonly Dictionary<(Type RegistrationType, string Name, bool IsAttached), BindableProperty> Registry = new();
    // Unqualified lookup uses the target hierarchy. A null entry means multiple
    // declaring types expose the same name on that target.
    private static readonly Dictionary<(Type OwnerType, string Name), BindableProperty?> AttachedByTarget = new();
    // Registration metadata only: never mutate a published inheritance snapshot.
    // New inheritable identities invalidate it; AddOwner preserves the same identity.
    private static volatile BindableProperty[]? _inheritableProperties;
    private static volatile Dictionary<Type, BindableProperty[]> _inheritableByOwner = new();

    // —— 身份信息 ——
    public string Name { get; }
    internal int ReferenceHash { get; }
    public Type OwnerType { get; }
    public Type PropertyType { get; }
    public Type? DeclaringType { get; }
    public bool IsAttached { get; }
    public bool IsReadOnly { get; }
    public BindablePropertyOptions Options { get; }
    public bool Inherits => (Options & BindablePropertyOptions.Inherits) != 0;
    public BindablePropertyKey? Key { get; internal set; }

    // —— 元数据 ——
    public PropertyMetadata Metadata { get; }

    // 便捷访问器（委托到 Metadata，AOT 安全的预包装委托）
    public object? DefaultValue => Metadata.DefaultValue;
    public Func<BindableObject, object?>? DefaultValueCreator => Metadata.DefaultValueCreator;
    public Func<object, object?, object?>? CoerceValue => Metadata.CoerceValue;
    public Action<object, object?, object?>? PropertyChanged => Metadata.PropertyChanged;
    public Action<object, object?, object?>? PropertyChanging => Metadata.PropertyChanging;
    public Func<object, object?, bool>? ValidateValue => Metadata.ValidateValue;
    public Action<object, BindingBase?, BindingBase?>? BindingChanging => Metadata.BindingChanging;
    public BindingMode DefaultBindingMode => Metadata.DefaultBindingMode;

    /// <summary>Binding accessor for object initializers and control-to-control bindings.</summary>
    public static BindingIndexerDescriptor operator !(BindableProperty property) => new(property, null);
    public BindingIndexerDescriptor Bind() => new(this, null);
    public BindingIndexerDescriptor Bind(BindingMode mode) => new BindingIndexerDescriptor(this, null).WithMode(mode);

    // —— 元数据重写链 ——
    private readonly List<BindablePropertyMetadataOverride> _overrides = new();
    private volatile bool _hasMetadataOverrides;
    internal bool HasMetadataOverrides => _hasMetadataOverrides;
    /// <summary>Stable reference identity, also used by property value stores.</summary>
    public override int GetHashCode() => ReferenceHash;
    private readonly HashSet<Type> _additionalOwners = new();
    // Read-mostly cache: published dictionaries are never mutated. Cold resolution
    // and registration replace the snapshot under RegistryGate; warm reads are cheap.
    private volatile Dictionary<Type, PropertyMetadata> _effectiveMetadata = new();
    // Owner compatibility is registration metadata, not a control value. Publish
    // immutable snapshots and invalidate negative answers when AddOwner succeeds.
    private volatile Dictionary<Type, bool> _ownerChecks = new();

    /// <summary>Whether a target type may use this property. For attached properties,
    /// TOwner is the target contract and the declaring type identifies the property.</summary>
    public bool IsValidOwner(Type instanceType)
    {
        if (instanceType is null) throw new ArgumentNullException(nameof(instanceType));
        if (instanceType == OwnerType) return true;
        if (_ownerChecks.TryGetValue(instanceType, out var valid)) return valid;
        lock (RegistryGate)
        {
            if (_ownerChecks.TryGetValue(instanceType, out valid)) return valid;
            // A lambda capturing instanceType allocates before the warm-cache early return
            // too (24 bytes per read in Debug). Keep registration checks on the cold path.
            valid = OwnerType.IsAssignableFrom(instanceType);
            if (!valid)
                foreach (var owner in _additionalOwners)
                    if (owner.IsAssignableFrom(instanceType)) { valid = true; break; }
            _ownerChecks = new Dictionary<Type, bool>(_ownerChecks) { [instanceType] = valid };
            return valid;
        }
    }

    internal void ValidateOwner(BindableObject target)
    {
        if (!IsValidOwner(target.GetType()))
            throw new ArgumentException($"Property '{OwnerType.FullName}.{Name}' is not registered for '{target.GetType().FullName}'.", "property");
    }

    /// <summary>Register the same property identity for another owner with independent typed
    /// metadata. No original-owner callbacks are copied. Register before creating consumers.</summary>
    public BindableProperty AddOwner<TNewOwner, TValue>(
        TValue defaultValue,
        Func<TNewOwner, TValue, TValue>? coerceValue = null,
        Action<TNewOwner, TValue, TValue>? propertyChanging = null,
        Action<TNewOwner, TValue, TValue>? propertyChanged = null,
        Func<TNewOwner, TValue, bool>? validateValue = null,
        Func<BindableObject, object?>? defaultValueCreator = null,
        BindingMode defaultBindingMode = BindingMode.OneWay,
        Action<TNewOwner, BindingBase?, BindingBase?>? bindingChanging = null)
        where TNewOwner : BindableObject
    {
        if (typeof(TValue) != PropertyType) throw new ArgumentException("AddOwner must preserve the property value type.");
        if (IsAttached) throw new InvalidOperationException("Attached properties already declare their target contract; AddOwner is for ordinary properties.");
        var owner = typeof(TNewOwner);
        var metadata = new PropertyMetadata<TNewOwner, TValue>(defaultValue, defaultValueCreator,
            coerceValue, propertyChanging, propertyChanged, validateValue, bindingChanging, defaultBindingMode);
        lock (RegistryGate)
        {
            if (IsValidOwner(owner)) throw new InvalidOperationException("This owner is already supported; use OverrideMetadata for derived types.");
            if (owner.IsAssignableFrom(OwnerType) || _additionalOwners.Any(owner.IsAssignableFrom))
                throw new InvalidOperationException("An additional owner cannot be an ancestor of an existing owner.");
            if (Registry.ContainsKey((owner, Name, false)) || AttachedByTarget.ContainsKey((owner, Name)))
                throw new InvalidOperationException($"Property '{owner.FullName}.{Name}' is already registered.");
            Registry.Add((owner, Name, false), this);
            _additionalOwners.Add(owner);
            _ownerChecks = new();
            _overrides.Add(new BindablePropertyMetadataOverride(owner, metadata, replacesBaseMetadata: true));
            _effectiveMetadata = new();
            _hasMetadataOverrides = true;
            if (Inherits) _inheritableByOwner = new();
            if ((Options & BindablePropertyOptions.AffectsInputPolicy) != 0) DrawingInputPolicyRevision.Invalidate();
        }
        return this;
    }

    protected BindableProperty(
        string name,
        Type ownerType,
        Type propertyType,
        PropertyMetadata metadata,
        bool isAttached = false,
        bool isReadOnly = false,
        bool inherits = false,
        BindablePropertyOptions options = BindablePropertyOptions.None,
        Type? declaringType = null,
        BindablePropertyKey? key = null)
    {
        Name = name;
        _hasReferenceIdentity = GetType() == typeof(BindableProperty) || this is IReferenceIdentityBindableProperty;
        ReferenceHash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        OwnerType = ownerType;
        PropertyType = propertyType;
        Metadata = metadata;
        IsAttached = isAttached;
        IsReadOnly = isReadOnly;
        Options = options | (inherits ? BindablePropertyOptions.Inherits : BindablePropertyOptions.None);
        DeclaringType = declaringType;
        Key = key;
        Register(this);
    }

    private static void Register(BindableProperty property)
    {
        lock (RegistryGate)
        {
            var targetKey = (property.OwnerType, property.Name);
            var registrationType = property.IsAttached ? property.DeclaringType ?? property.OwnerType : property.OwnerType;
            var key = (registrationType, property.Name, property.IsAttached);
            if (Registry.ContainsKey(key))
                throw new InvalidOperationException(
                    $"BindableProperty '{registrationType.FullName}.{property.Name}' is already registered.");

            // Keep the existing name collision between ordinary properties and
            // attached properties on the same target type.
            if (property.IsAttached ? Registry.ContainsKey((property.OwnerType, property.Name, false)) :
                AttachedByTarget.ContainsKey(targetKey))
                throw new InvalidOperationException(
                    $"BindableProperty '{property.OwnerType.FullName}.{property.Name}' is already registered.");

            Registry.Add(key, property);
            if (property.IsAttached)
                AttachedByTarget[targetKey] = AttachedByTarget.ContainsKey(targetKey) ? null : property;
            if (property.Inherits)
            {
                if (property._hasReferenceIdentity && _nextInheritanceStorageIndex < InheritedValueStorageCapacity)
                    property.InheritanceStorageIndex = _nextInheritanceStorageIndex++;
                _inheritableProperties = null; _inheritableByOwner = new();
            }
        }
    }

    /// <summary>
    /// Resolve an unambiguous property by CLR target hierarchy without scanning assemblies or reflecting over members.
    /// Use the declaring type's descriptor for a name shared by multiple attached properties.
    /// </summary>
    public static bool TryFindRegistered(Type ownerType, string name, out BindableProperty? property)
    {
        if (ownerType is null) throw new ArgumentNullException(nameof(ownerType));
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Property name is required.", nameof(name));
        lock (RegistryGate)
        {
            for (var current = ownerType; current is not null; current = current.BaseType)
            {
                if (Registry.TryGetValue((current, name, false), out property)) return true;
                if (AttachedByTarget.TryGetValue((current, name), out property)) return property is not null;
            }
        }
        property = null;
        return false;
    }

    public static BindableProperty? FindRegistered(Type ownerType, string name)
        => TryFindRegistered(ownerType, name, out var property) ? property : null;

    /// <summary>Properties registered for this runtime type, without member or assembly reflection.
    /// Static registrations not yet initialized by their owners are not included.</summary>
    public static IReadOnlyList<BindableProperty> GetRegisteredFor(Type ownerType)
    {
        if (ownerType is null) throw new ArgumentNullException(nameof(ownerType));
        lock (RegistryGate)
            return Array.AsReadOnly(Registry.Values.Distinct()
                .Where(property => property.IsValidOwner(ownerType))
                .OrderBy(property => property.OwnerType.FullName, StringComparer.Ordinal)
                .ThenBy(property => property.Name, StringComparer.Ordinal)
                .ThenBy(property => property.DeclaringType?.FullName, StringComparer.Ordinal).ToArray());
    }

    internal static BindableProperty[] GetInheritableProperties()
    {
        if (_inheritableProperties is { } snapshot) return snapshot;
        lock (RegistryGate)
            return _inheritableProperties ??= Registry.Values.Where(property => property.Inherits).Distinct().ToArray();
    }

    // Declaration metadata only. Parent-change propagation still visits the full
    // registry because a descendant can support a property its parent does not.
    internal static BindableProperty[] GetInheritableProperties(Type ownerType)
    {
        if (_inheritableByOwner.TryGetValue(ownerType, out var snapshot)) return snapshot;
        lock (RegistryGate)
        {
            if (_inheritableByOwner.TryGetValue(ownerType, out snapshot)) return snapshot;
            // Keep the cold filter out of a capturing lambda: its display class
            // would otherwise allocate even before the warm-cache early return.
            var applicable = new List<BindableProperty>();
            foreach (var property in GetInheritableProperties())
                if (property.IsValidOwner(ownerType)) applicable.Add(property);
            snapshot = applicable.ToArray();
            _inheritableByOwner = new Dictionary<Type, BindableProperty[]>(_inheritableByOwner) { [ownerType] = snapshot };
            return snapshot;
        }
    }

    // ---- 工厂：标准依赖属性 ----
    /// <summary>注册普通属性。把字段声明为返回的强类型：读取不用强转，mxaml 也只认强类型字段。</summary>
    public static BindableProperty<TOwner, TProperty> Create<TOwner, TProperty>(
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
        where TOwner : class
        => BindableProperty<TOwner, TProperty>.Create(name, defaultValue, coerceValue, propertyChanging, propertyChanged,
            validateValue, defaultValueCreator, defaultBindingMode, bindingChanging, inherits, options);

    // ---- 工厂：附加属性 ----
    /// <summary>注册附加属性，<typeparamref name="TOwner" /> 是可以挂它的目标类型。</summary>
    public static BindableProperty<TOwner, TProperty> CreateAttached<TOwner, TProperty>(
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
        where TOwner : class
        => BindableProperty<TOwner, TProperty>.CreateAttached(name, defaultValue, coerceValue, propertyChanging, propertyChanged,
            validateValue, defaultValueCreator, defaultBindingMode, bindingChanging, inherits, options);

    // ---- 工厂：只读依赖属性 ----
    /// <summary>注册只读属性。用返回的 Key 写入，公开它的 <c>BindableProperty</c>。</summary>
    public static BindablePropertyKey<TOwner, TProperty> CreateReadOnly<TOwner, TProperty>(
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
        where TOwner : class
        => BindableProperty<TOwner, TProperty>.CreateReadOnly(name, defaultValue, propertyChanging, propertyChanged, coerceValue,
            validateValue, defaultValueCreator, defaultBindingMode, bindingChanging, options);

    // ---- 工厂：只读附加属性 ----
    /// <summary>注册只读附加属性。用返回的 Key 写入，公开它的 <c>BindableProperty</c>。</summary>
    public static BindablePropertyKey<TOwner, TProperty> CreateAttachedReadOnly<TOwner, TProperty>(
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
        where TOwner : class
        => BindableProperty<TOwner, TProperty>.CreateAttachedReadOnly(name, defaultValue, propertyChanging, propertyChanged, coerceValue,
            validateValue, defaultValueCreator, defaultBindingMode, bindingChanging, options);

    // —— 元数据重写 ——
    public void OverrideMetadata<TOwner, TProperty>(
        TProperty defaultValue,
        Func<TOwner, TProperty, TProperty>? coerceValue = null,
        Action<TOwner, TProperty, TProperty>? propertyChanged = null,
        Action<TOwner, TProperty, TProperty>? propertyChanging = null,
        Func<TOwner, TProperty, bool>? validateValue = null)
        where TOwner : class
    {
        if (typeof(TProperty) != PropertyType) throw new ArgumentException("Metadata must preserve the property value type.");
        var owner = typeof(TOwner);
        if (!owner.IsClass) throw new ArgumentException("Metadata overrides require a concrete class hierarchy.");
        lock (RegistryGate)
        {
            if (!IsValidOwner(owner)) throw new ArgumentException("Metadata owner must derive from a registered owner.");
            if (_overrides.Any(entry => entry.OwnerType == owner && !entry.ReplacesBaseMetadata))
                throw new InvalidOperationException("Metadata is already overridden for this owner.");
            var metadata = new PropertyMetadata<TOwner, TProperty>(defaultValue, null,
                coerceValue, propertyChanging, propertyChanged, validateValue, null, BindingMode.OneWay);
            _overrides.Add(new BindablePropertyMetadataOverride(owner, metadata));
            _effectiveMetadata = new();
            _hasMetadataOverrides = true;
            if ((Options & BindablePropertyOptions.AffectsInputPolicy) != 0) DrawingInputPolicyRevision.Invalidate();
        }
    }

    /// <summary>Whether metadata supplies a default factory or coercer requiring conservative policy scans.</summary>
    public bool HasDynamicReadPolicy(Type instanceType)
    {
        var metadata = GetEffectiveMetadata(instanceType);
        return metadata.CoerceValue is not null || metadata.DefaultValueCreator is not null;
    }

    /// <summary>
    /// 为指定实例类型解析有效元数据（遍历 OverrideMetadata 链，最派生优先）。
    /// 只遍历 CLR 类型继承链，不扫描程序集或反射访问成员。
    /// </summary>
    internal PropertyMetadata GetEffectiveMetadata(Type instanceType)
    {
        // The usual property has one immutable metadata definition for every
        // instance type. Default factories still execute at each value read.
        if (!_hasMetadataOverrides) return Metadata;
        // Published metadata is immutable. Cold resolution and invalidation still
        // share RegistryGate with AddOwner/OverrideMetadata; warm reads need no monitor.
        if (_effectiveMetadata.TryGetValue(instanceType, out var published)) return published;
        lock (RegistryGate)
        {
            if (_effectiveMetadata.TryGetValue(instanceType, out var cached)) return cached;
            var hierarchy = new Stack<Type>();
            for (var type = instanceType; type != null; type = type.BaseType) hierarchy.Push(type);
            var effective = Metadata;
            while (hierarchy.Count > 0)
            {
                var type = hierarchy.Pop();
                foreach (var entry in _overrides.Where(entry => entry.OwnerType == type).OrderByDescending(entry => entry.ReplacesBaseMetadata))
                {
                    var local = entry.Metadata;
                    effective = entry.ReplacesBaseMetadata ? local : new PropertyMetadata
                    {
                        DefaultValue = local.DefaultValue,
                        DefaultValueCreator = effective.DefaultValueCreator,
                        CoerceValue = local.CoerceValue ?? effective.CoerceValue,
                        PropertyChanging = local.PropertyChanging ?? effective.PropertyChanging,
                        PropertyChanged = local.PropertyChanged ?? effective.PropertyChanged,
                        ValidateValue = local.ValidateValue ?? effective.ValidateValue,
                        BindingChanging = effective.BindingChanging,
                        DefaultBindingMode = effective.DefaultBindingMode
                    };
                }
            }
            _effectiveMetadata = new Dictionary<Type, PropertyMetadata>(_effectiveMetadata)
            { [instanceType] = effective };
            return effective;
        }
    }
}
