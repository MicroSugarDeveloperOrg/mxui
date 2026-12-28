using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class BindableObject : INotifyPropertyChanged, INotifyPropertyChanging
{
    private static readonly object DefaultStyleProvider = new();
    private long _nextValueSequence;
    private int _referenceHash;
    internal int ReferenceHash => _referenceHash != 0 ? _referenceHash : _referenceHash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    public event PropertyChangingEventHandler? PropertyChanging;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal event Action<BindableProperty>? BindableValueWriteCompleted;

    // —— per-instance 属性存储 ——
    private Dictionary<BindableProperty, BindablePropertyContext>? _properties;

    private Dictionary<BindableProperty, BindablePropertyContext> Properties
        => _properties ??= new Dictionary<BindableProperty, BindablePropertyContext>();

    /// <summary>Only framework-owned properties may retain state when a generated container is reused.</summary>
    protected bool HasPropertyStateOutside(BindableProperty firstAllowed, BindableProperty secondAllowed,
        BindableProperty? thirdAllowed = null)
    {
        if (_properties is null) return false;
        foreach (var pair in _properties)
        {
            var context = pair.Value;
            if (context.BindingExpression is not null || context.Entries is { Count: > 0 }) return true;
            if (context.ValueSource is ValueSource.Local or ValueSource.Binding &&
                !ReferenceEquals(pair.Key, firstAllowed) && !ReferenceEquals(pair.Key, secondAllowed) &&
                !ReferenceEquals(pair.Key, thirdAllowed)) return true;
        }
        return false;
    }

    // ========================================================================
    //  现有 INPC 辅助方法（保留，供未迁移控件使用）
    // ========================================================================

    /// <summary>
    /// 设置属性值并触发 PropertyChanging/PropertyChanged 通知。返回值指示值是否变化。
    /// </summary>
    protected bool SetProperty<T>(ref T field, T newValue, [CallerMemberName] string propertyName = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, newValue))
            return false;
        RaisePropertyChanging(propertyName);
        field = newValue;
        RaisePropertyChanged(propertyName);
        return true;
    }

    public void RaisePropertyChanging([CallerMemberName] string propertyName = "")
        => PropertyChanging?.Invoke(this, new PropertyChangingEventArgs(propertyName));

    public void RaisePropertyChanged([CallerMemberName] string propertyName = "")
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    // ========================================================================
    //  依赖属性核心 API
    // ========================================================================

    /// <summary>获取依赖属性的有效值（含继承解析）。</summary>
    public object? GetValue(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        return ReadValueCore(property);
    }

    private object? ReadValueCore(BindableProperty property)
    {

        if (_properties is not null && _properties.TryGetValue(property, out var ctx) &&
            TryResolveOwnValue(ctx, excludedProvider: null, pendingEntry: null, out var value, out _))
            return value;

        return GetInheritedOrDefault(property);
    }

    private object? GetInheritedOrDefault(BindableProperty property)
    {
        if (property.Inherits)
        {
            var scope = BindableInheritedReadScope.Current;
            if (scope is not null && !SupportsScopedInheritanceReads) scope = null;
            if (scope is not null && scope.TryGet(this, property, out var cachedFound, out var cachedValue))
            {
                if (cachedFound) return cachedValue;
            }
            else
            {
                var version = scope?.Version ?? 0;
                var cacheable = scope is not null;
                var found = false;
                object? value = null;
                for (var parent = GetInheritedParent(); parent is not null; parent = parent.GetInheritedParent())
                {
                    if (cacheable && !parent.SupportsScopedInheritanceReads) cacheable = false;
                    // A parent's own contribution takes precedence over its cached ancestors.
                    if (parent._properties is not null && parent._properties.TryGetValue(property, out var pctx) &&
                        TryResolveOwnValue(pctx, excludedProvider: null, pendingEntry: null, out value, out _))
                    { found = true; break; }
                    if (scope is not null && scope.TryGet(parent, property, out found, out value)) break;
                }
                if (cacheable) scope!.Store(this, property, found, value, version);
                if (found) return value;
            }
        }

        // 默认值
        var metadata = property.GetEffectiveMetadata(GetType());
        if (metadata.DefaultValueCreator is not null)
            return metadata.DefaultValueCreator(this);
        return metadata.DefaultValue;
    }

    public TProperty GetValue<TOwner, TProperty>(BindableProperty<TOwner, TProperty> property)
        where TOwner : class
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        // The sealed typed property is always registered for TOwner. Added owners
        // retain the ordinary registration check; don't repeat a Type-key lookup
        // for every typography/input read on an instance already satisfying it.
        return (TProperty)(this is TOwner ? ReadValueCore(property) : GetValue((BindableProperty)property))!;
    }

    /// <summary>获取依赖属性的强类型值（无装箱开销）。</summary>
    public T GetValueTx<TOwner, TProperty, T>(BindableProperty<TOwner, TProperty> property)
        where TOwner : class
        => (T)GetValue((BindableProperty)property)!;

    /// <summary>设置依赖属性值（完整流程：coerce → validate → changing → write → changed → INPC → handler）。</summary>
    public void SetValue(BindableProperty property, object? value)
        => GetSetValue(property, value, SetValueFlags.Default);

    public void SetValue<TOwner, TProperty>(BindableProperty<TOwner, TProperty> property, TProperty value)
       where TOwner : class
       => GetSetValue(property, value, SetValueFlags.Default);

    /// <summary>Reapply coercion to the winning contribution without promoting a style/template value to Local.
    /// Existing coercion is destructive; this does not retain an uncoerced base value.</summary>
    protected void ReCoerceValue(BindableProperty property)
    {
        property.ValidateOwner(this);
        var metadata = property.GetEffectiveMetadata(GetType());
        if (metadata.CoerceValue is null) return;
        var current = GetValue(property);
        var coerced = metadata.CoerceValue(this, current);
        if (AreValuesEqual(current, coerced)) return;
        if (_properties is not null && _properties.TryGetValue(property, out var context))
        {
            var entry = context.Entries?.OrderByDescending(value => (int)value.Priority)
                .ThenByDescending(value => value.Order).ThenByDescending(value => value.Sequence).FirstOrDefault();
            if (entry is not null && (entry.Priority == BindableValuePriority.Animation ||
                context.ValueSource is not (ValueSource.Local or ValueSource.Binding)))
            { SetValueFromProvider(property, coerced, entry.Priority, entry.Provider, entry.Order); return; }
        }
        SetValue(property, coerced);
    }

    /// <summary>设置依赖属性的强类型值。</summary>
    public void SetValueTx<TOwner, TProperty, T>(BindableProperty<TOwner, TProperty> property, T value)
        where TOwner : class
        => GetSetValue(property, value, SetValueFlags.Default);

    /// <summary>通过 Key 设置只读依赖属性值。</summary>
    public void SetValue(BindablePropertyKey key, object? value)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        GetSetValue(key.BindableProperty, value, SetValueFlags.Default | SetValueFlags.FromKey);
    }

    /// <summary>通过强类型 Key 设置只读依赖属性值。</summary>
    public void SetValue<TOwner, TProperty, T>(BindablePropertyKey<TOwner, TProperty> key, T value)
        where TOwner : class
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        GetSetValue(key.BindableProperty, value, SetValueFlags.Default | SetValueFlags.FromKey);
    }

    /// <summary>带标志位的批量设置操作（核心实现）。</summary>
    public void GetSetValue(BindableProperty property, object? value, SetValueFlags flags)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);

        // 只读属性保护：只有持有该属性自己的 Key 的那条路径可写。
        //
        // 判据是 FromKey 这个**标志位**，不是"从哪个重载进来的"—— GetSetValue 是唯一收口，
        // 它看不到调用方；而 Key 路径与非 Key 路径传的 flags 除了这一位之外完全一样。
        // 曾用 (flags & UpdateHandler) != 0 判断，而 Default 含 UpdateHandler，
        // 于是两条路一起被判成"没有 Key"，只读属性根本写不进去（2026-09 修复）。
        if (property.IsReadOnly && (flags & SetValueFlags.FromKey) == 0)
            throw new InvalidOperationException(
                $"Cannot set read-only BindableProperty '{property.Name}' without its key.");

        var ctx = GetOrCreateContext(property);

        // 防重入
        if (ctx.IsSetting) return;
        ctx.IsSetting = true;
        try
        {
            // 解析有效元数据（含 OverrideMetadata）
            var meta = property.GetEffectiveMetadata(GetType());

            // 1. Coerce
            if ((flags & SetValueFlags.Coerce) != 0 && meta.CoerceValue is not null)
                value = meta.CoerceValue(this, value);

            // 2. Validate
            if (meta.ValidateValue is not null && !meta.ValidateValue(this, value))
                return; // 验证失败，拒绝赋值

            // 3. 比较有效值。即使值相等，也允许来源从 Style 变为 Local/Binding，
            // 否则用户显式设置一个“恰好等于样式”的值后，样式变化仍会错误覆盖它。
            var newSource = (flags & SetValueFlags.FromBinding) != 0 || ctx.BindingExpression is not null
                ? ValueSource.Binding
                : ValueSource.Local;
            // An identical committed local/binding slot needs no second lookup.
            // Coercion/validation already ran and the completion hook still runs.
            if (ctx.ValueSource == newSource && AreValuesEqual(ctx.Value, value)) return;
            var oldValue = ReadValueCore(property);
            var newValue = TryResolveOwnValue(ctx, excludedProvider: null, pendingEntry: null,
                out var higherValue, out var higherSource) && higherSource == ValueSource.Animation
                ? higherValue
                : value;
            var effectiveChanged = !AreValuesEqual(oldValue, newValue);

            // 4. PropertyChanging
            if (effectiveChanged && (flags & SetValueFlags.RaiseChanging) != 0)
            {
                meta.PropertyChanging?.Invoke(this, oldValue, newValue);
                RaisePropertyChanging(property.Name);
            }

            // 5. 写入
            ctx.Value = value;
            ctx.ValueSource = newSource;
            BindableInheritedReadScope.Invalidate(property);

            // 6. PropertyChanged
            if (effectiveChanged && (flags & SetValueFlags.RaiseChanged) != 0)
            {
                meta.PropertyChanged?.Invoke(this, oldValue, newValue);
                RaisePropertyChanged(property.Name);
            }

            // 7. Handler 更新
            if (effectiveChanged && (flags & SetValueFlags.UpdateHandler) != 0)
                OnBindablePropertyValueChanged(property, oldValue, newValue);
            OnBindablePropertyContributorsChanged(property);
        }
        finally
        {
            ctx.IsSetting = false;
            try { OnBindablePropertySetCompleted(property); }
            finally { PublishInheritanceChange(property); }
        }
    }

    /// <summary>清除本地值，恢复到默认/继承值。</summary>
    public void ClearValue(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        if (property.IsReadOnly)
            throw new InvalidOperationException(
                $"Cannot clear read-only BindableProperty '{property.Name}' without its key.");

        ClearValueCore(property);
    }

    /// <summary>通过 Key 清除只读属性本地值。</summary>
    public void ClearValue(BindablePropertyKey key)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        ClearValueCore(key.BindableProperty);
    }

    private void ClearValueCore(BindableProperty property)
    {
        property.ValidateOwner(this);
        if (_properties is null || !_properties.TryGetValue(property, out var ctx)) return;
        if (ctx.IsSetting) return;
        if (ctx.BindingExpression is not null)
        {
            ClearBinding(property);
            return;
        }
        if (ctx.ValueSource is not (ValueSource.Local or ValueSource.Binding)) return;
        ctx.IsSetting = true;
        try
        {
            var oldValue = ReadValueCore(property);
            var newValue = TryResolveOwnValue(ctx, excludedProvider: null, pendingEntry: null,
                includeLocal: false, out var remainingValue, out _)
                ? remainingValue
                : GetInheritedOrDefault(property);
            var meta = property.GetEffectiveMetadata(GetType());
            var effectiveChanged = !AreValuesEqual(oldValue, newValue);
            if (effectiveChanged)
            {
                meta.PropertyChanging?.Invoke(this, oldValue, newValue);
                RaisePropertyChanging(property.Name);
            }
            ctx.Value = null;
            ctx.ValueSource = ValueSource.Default;
            BindableInheritedReadScope.Invalidate(property);
            if (effectiveChanged)
            {
                meta.PropertyChanged?.Invoke(this, oldValue, newValue);
                RaisePropertyChanged(property.Name);
                OnBindablePropertyValueChanged(property, oldValue, newValue);
            }
            OnBindablePropertyContributorsChanged(property);
        }
        finally { ctx.IsSetting = false; CompletePropertyContribution(property); }
    }

    /// <summary>设置默认样式贡献。供简单调用方使用；样式引擎应使用 SetValueFromProvider。</summary>
    public void SetStyleValue(BindableProperty property, object? value)
        => SetValueFromProvider(property, value, BindableValuePriority.Style, DefaultStyleProvider);

    public void SetStyleValue<TOwner, TProperty>(
        BindableProperty<TOwner, TProperty> property,
        TProperty value)
        where TOwner : class
        => SetStyleValue((BindableProperty)property, value);

    /// <summary>移除样式层的值；本地值和绑定保持不变。</summary>
    public void ClearStyleValue(BindableProperty property)
        => ClearValueFromProvider(property, DefaultStyleProvider);

    public void ClearStyleValue<TOwner, TProperty>(BindableProperty<TOwner, TProperty> property)
        where TOwner : class
        => ClearStyleValue((BindableProperty)property);

    /// <summary>
    /// Add or update a value contribution owned by a stable provider token. The token is compared by identity,
    /// so a style, template setter or animation can later remove only its own contribution.
    /// </summary>
    public void SetValueFromProvider(
        BindableProperty property,
        object? value,
        BindableValuePriority priority,
        object provider,
        long order = 0)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        property.ValidateOwner(this);
        if (property.IsReadOnly)
            throw new InvalidOperationException($"Cannot provide a value for read-only BindableProperty '{property.Name}'.");
        if (priority == BindableValuePriority.Local)
            throw new ArgumentOutOfRangeException(nameof(priority), "Use SetValue or SetBinding for local values.");
        if (priority is not (BindableValuePriority.Localization or BindableValuePriority.Theme or BindableValuePriority.ThemeTrigger or
            BindableValuePriority.Style or BindableValuePriority.Template or
            BindableValuePriority.StyleTrigger or BindableValuePriority.Animation))
            throw new ArgumentOutOfRangeException(nameof(priority));

        var ctx = GetOrCreateContext(property);
        if (ctx.IsSetting) return;
        var contributionChanged = false;
        ctx.IsSetting = true;
        try
        {
            var metadata = property.GetEffectiveMetadata(GetType());
            if (metadata.CoerceValue is not null) value = metadata.CoerceValue(this, value);
            if (metadata.ValidateValue is not null && !metadata.ValidateValue(this, value)) return;

            var entries = ctx.Entries ??= new List<BindableValueEntry>();
            var existing = FindProvider(entries, provider);
            // Re-applying an identical style must not walk the inheritance subtree.
            // Coercion/validation and the write-completed hook still run; adding or
            // changing a contribution propagates even if its effective value is equal.
            if (existing is not null && existing.Priority == priority && existing.Order == order &&
                AreValuesEqual(existing.Value, value)) return;

            var oldValue = ReadValueCore(property);
            var sequence = existing?.Sequence ?? ++_nextValueSequence;
            var pending = new BindableValueEntry(provider, priority, value, order, sequence);
            var newValue = TryResolveOwnValue(ctx, provider, pending, out var resolved, out _)
                ? resolved
                : GetInheritedOrDefault(property);
            var effectiveChanged = !AreValuesEqual(oldValue, newValue);
            if (effectiveChanged)
            {
                metadata.PropertyChanging?.Invoke(this, oldValue, newValue);
                if (NotifiesByName(property)) RaisePropertyChanging(property.Name);
            }

            if (existing is null) entries.Add(pending);
            else
            {
                existing.Priority = priority;
                existing.Value = value;
                existing.Order = order;
            }
            BindableInheritedReadScope.Invalidate(property);
            contributionChanged = true;
            RaiseEffectiveValueChanged(property, metadata, oldValue, newValue, effectiveChanged);
            OnBindablePropertyContributorsChanged(property);
        }
        finally { ctx.IsSetting = false; CompletePropertyContribution(property, contributionChanged); }
    }

    public void SetValueFromProvider<TOwner, TProperty>(
        BindableProperty<TOwner, TProperty> property,
        TProperty value,
        BindableValuePriority priority,
        object provider,
        long order = 0)
        where TOwner : class
        => SetValueFromProvider((BindableProperty)property, value, priority, provider, order);

    /// <summary>Remove one provider's contribution and reveal the next effective value.</summary>
    public void ClearValueFromProvider(BindableProperty property, object provider)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        property.ValidateOwner(this);
        if (_properties is null || !_properties.TryGetValue(property, out var ctx) || ctx.Entries is null) return;
        if (ctx.IsSetting) return;
        var existing = FindProvider(ctx.Entries, provider);
        if (existing is null) return;

        ctx.IsSetting = true;
        try
        {
            var oldValue = ReadValueCore(property);
            var newValue = TryResolveOwnValue(ctx, provider, pendingEntry: null, out var resolved, out _)
                ? resolved
                : GetInheritedOrDefault(property);
            var metadata = property.GetEffectiveMetadata(GetType());
            var effectiveChanged = !AreValuesEqual(oldValue, newValue);
            if (effectiveChanged)
            {
                metadata.PropertyChanging?.Invoke(this, oldValue, newValue);
                if (NotifiesByName(property)) RaisePropertyChanging(property.Name);
            }
            ctx.Entries.Remove(existing);
            if (ctx.Entries.Count == 0) ctx.Entries = null;
            BindableInheritedReadScope.Invalidate(property);
            RaiseEffectiveValueChanged(property, metadata, oldValue, newValue, effectiveChanged);
            OnBindablePropertyContributorsChanged(property);
        }
        finally { ctx.IsSetting = false; CompletePropertyContribution(property); }
    }

    public void ClearValueFromProvider<TOwner, TProperty>(
        BindableProperty<TOwner, TProperty> property,
        object provider)
        where TOwner : class
        => ClearValueFromProvider((BindableProperty)property, provider);

    private void RaiseEffectiveValueChanged(
        BindableProperty property,
        PropertyMetadata metadata,
        object? oldValue,
        object? newValue,
        bool effectiveChanged)
    {
        if (!effectiveChanged) return;
        metadata.PropertyChanged?.Invoke(this, oldValue, newValue);
        if (NotifiesByName(property)) RaisePropertyChanged(property.Name);
        OnBindablePropertyValueChanged(property, oldValue, newValue);
    }

    // A mirror write keeps one property in step with a same-named property on this
    // instance. The source already raised INotifyPropertyChanged under that name.
    [ThreadStatic] private static BindableObject? _mirrorTarget;
    [ThreadStatic] private static BindableProperty? _mirrorProperty;
    private bool NotifiesByName(BindableProperty property)
        => !ReferenceEquals(_mirrorTarget, this) || !ReferenceEquals(_mirrorProperty, property);

    /// <summary>A write made while a callback waits is not part of the mirror write that raised the callback.</summary>
    internal static Action? SuspendMirror()
    {
        if (_mirrorTarget is null) return null;
        var (target, mirrored) = (_mirrorTarget, _mirrorProperty);
        (_mirrorTarget, _mirrorProperty) = (null, null);
        return () => (_mirrorTarget, _mirrorProperty) = (target, mirrored);
    }

    /// <summary>Provider write for a property mirroring a same-named property of this instance.
    /// Value callbacks and inheritance run as usual; only the duplicate name notification is omitted.</summary>
    internal void SetMirroredValueFromProvider(BindableProperty property, object? value, BindableValuePriority priority, object provider)
    {
        var (target, mirrored) = (_mirrorTarget, _mirrorProperty);
        (_mirrorTarget, _mirrorProperty) = (this, property);
        try { SetValueFromProvider(property, value, priority, provider); }
        finally { (_mirrorTarget, _mirrorProperty) = (target, mirrored); }
    }

    /// <summary>Removes a contribution written by <see cref="SetMirroredValueFromProvider"/>.</summary>
    internal void ClearMirroredValueFromProvider(BindableProperty property, object provider)
    {
        var (target, mirrored) = (_mirrorTarget, _mirrorProperty);
        (_mirrorTarget, _mirrorProperty) = (this, property);
        try { ClearValueFromProvider(property, provider); }
        finally { (_mirrorTarget, _mirrorProperty) = (target, mirrored); }
    }

    /// <summary>重置到默认值（保留 coerce/changed 回调）。</summary>
    public void ResetValue(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        var metadata = property.GetEffectiveMetadata(GetType());
        var defaultValue = metadata.DefaultValueCreator is not null
            ? metadata.DefaultValueCreator(this)
            : metadata.DefaultValue;
        GetSetValue(property, defaultValue, SetValueFlags.Default);
    }

    /// <summary>读取本地值（未设置则返回 null）。</summary>
    public object? ReadLocalValue(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        if (_properties is null || !_properties.TryGetValue(property, out var ctx))
            return null;
        return ctx.ValueSource == ValueSource.Local ? ctx.Value : null;
    }

    /// <summary>获取值来源。</summary>
    public ValueSource GetValueSource(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        if (_properties is not null && _properties.TryGetValue(property, out var ctx) &&
            TryResolveOwnValue(ctx, excludedProvider: null, pendingEntry: null, out _, out var source))
            return source;
        if (property.Inherits)
        {
            var parent = GetInheritedParent();
            while (parent is not null)
            {
                if (parent._properties is not null &&
                    parent._properties.TryGetValue(property, out var parentContext) &&
                    TryResolveOwnValue(parentContext, excludedProvider: null, pendingEntry: null, out _, out _))
                    return ValueSource.Inherited;
                parent = parent.GetInheritedParent();
            }
        }
        return ValueSource.Default;
    }

    // Paired absolute/constraint-dependent layout properties share the normal
    // cascade ordering without publishing measured pixels back into properties.
    internal (int Priority, long Order, long Sequence) GetValuePrecedence(BindableProperty property)
        => GetValuePrecedence(property, includeAnimation: true);
    internal (int Priority, long Order, long Sequence) GetValuePrecedence(BindableProperty property, bool includeAnimation)
    {
        var best = (Priority: int.MinValue, Order: long.MinValue, Sequence: long.MinValue);
        if (_properties is null || !_properties.TryGetValue(property, out var context)) return best;
        if (context.ValueSource is ValueSource.Local or ValueSource.Binding) best = ((int)BindableValuePriority.Local, 0, 0);
        if (context.Entries is { } entries)
            foreach (var entry in entries)
            {
                if (!includeAnimation && entry.Priority == BindableValuePriority.Animation) continue;
                var rank = ((int)entry.Priority, entry.Order, entry.Sequence);
                if (rank.CompareTo(best) > 0) best = rank;
            }
        return best;
    }

    // Animations outrank Local in the shared priority table. Animation drivers
    // must still see a newly installed local value or binding and withdraw.
    internal ValueSource GetValueSourceWithoutAnimation(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        if (_properties is not null && _properties.TryGetValue(property, out var context) &&
            TryResolveOwnValue(context, null, null, includeLocal: true, out _, out var source,
                includeAnimation: false))
            return source;
        if (property.Inherits)
        {
            var parent = GetInheritedParent();
            while (parent is not null)
            {
                if (parent._properties is not null &&
                    parent._properties.TryGetValue(property, out var parentContext) &&
                    TryResolveOwnValue(parentContext, null, null, includeLocal: true, out _, out _,
                        includeAnimation: false))
                    return ValueSource.Inherited;
                parent = parent.GetInheritedParent();
            }
        }
        return ValueSource.Default;
    }

    // Standard transitions observe Local/Binding too, excluding all animation tokens.
    internal object? GetValueWithoutAnimation(BindableProperty property)
    {
        property.ValidateOwner(this);
        for (BindableObject? current = this; current is not null; current = property.Inherits ? current.GetInheritedParent() : null)
            if (current._properties is not null && current._properties.TryGetValue(property, out var context) &&
                TryResolveOwnValue(context, null, null, true, out var value, out _, includeAnimation: false)) return value;
        var metadata = property.GetEffectiveMetadata(GetType());
        return metadata.DefaultValueCreator is not null ? metadata.DefaultValueCreator(this) : metadata.DefaultValue;
    }

    internal IBindableValueFactory? GetValueFactoryWithoutAnimation(BindableProperty property)
        => (GetValueProviderWithoutAnimation(property) as BindableValueSubscription)?.Factory;

    internal object? GetValueProviderWithoutAnimation(BindableProperty property)
    {
        property.ValidateOwner(this);
        if (_properties is null || !_properties.TryGetValue(property, out var context)) return null;
        BindableValueEntry? winner = null;
        if (context.Entries is { } entries)
            foreach (var entry in entries)
                if (entry.Priority != BindableValuePriority.Animation &&
                    (winner is null || ((int)entry.Priority, entry.Order, entry.Sequence).CompareTo(((int)winner.Priority, winner.Order, winner.Sequence)) > 0)) winner = entry;
        if (context.ValueSource is ValueSource.Local or ValueSource.Binding && (winner is null || winner.Priority < BindableValuePriority.Local)) return null;
        return winner?.Provider;
    }

    internal bool IsPropertySetting(BindableProperty property)
        => _properties is not null && _properties.TryGetValue(property, out var context) && context.IsSetting;

    private void CompletePropertyContribution(BindableProperty property, bool contributionChanged = true)
    {
        try { OnBindablePropertySetCompleted(property); }
        finally { if (contributionChanged) PublishInheritanceChange(property); }
    }

    internal bool HasOtherAnimation(BindableProperty property, object provider)
        => _properties is not null && _properties.TryGetValue(property, out var context) &&
            context.Entries is not null && context.Entries.Any(entry =>
                entry.Priority == BindableValuePriority.Animation && !ReferenceEquals(entry.Provider, provider));

    // Used by transition observers to see the next effective contributor while their own
    // animation token is active. This is read-only and emits no property notifications.
    internal object? GetValueExcludingProvider(BindableProperty property, object provider)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        property.ValidateOwner(this);
        return _properties is not null && _properties.TryGetValue(property, out var context) &&
            TryResolveOwnValue(context, provider, pendingEntry: null, out var value, out _)
            ? value : GetInheritedOrDefault(property);
    }

    /// <summary>设置绑定（快速路径，无反射）。</summary>
    public void SetBinding(BindableProperty targetProperty, BindingBase binding)
    {
        if (targetProperty is null) throw new ArgumentNullException(nameof(targetProperty));
        if (binding is null) throw new ArgumentNullException(nameof(binding));
        targetProperty.ValidateOwner(this);

        if (binding is PropertyIndexerBinding declaration) binding = declaration.CreateExpression(this, targetProperty);

        var ctx = GetOrCreateContext(targetProperty);
        if (ctx.IsChangingBinding || ctx.IsSetting)
            throw new InvalidOperationException("Cannot change a binding during a property or binding transition.");
        var oldBinding = ctx.BindingExpression;
        if (ReferenceEquals(oldBinding, binding)) return;

        if (targetProperty.IsReadOnly)
            throw new InvalidOperationException("Cannot bind a read-only property.");

        // 不合法的新绑定不应影响仍在工作的旧绑定。
        binding.ValidateTarget(this, targetProperty);

        // 与 SetValue 一样，绑定元数据应按实例的实际类型解析。
        var metadata = targetProperty.GetEffectiveMetadata(GetType());
        ctx.IsChangingBinding = true;
        try
        {
            metadata.BindingChanging?.Invoke(this, oldBinding, binding);
            // Capture the non-animation value before attaching. Even deferred bindings own
            // a Local slot; subsequent style/provider changes cannot fill that slot.
            var placeholder = TryResolveOwnValue(ctx, null, null, true, out var current, out _, includeAnimation: false)
                ? current : GetInheritedOrDefault(targetProperty);
            ctx.BindingExpression = null;
            try { oldBinding?.Dispose(); }
            catch
            {
                ClearValueCore(targetProperty);
                throw;
            }
            ctx.BindingExpression = binding;
            ctx.Value = placeholder;
            ctx.ValueSource = ValueSource.Binding;
            BindableInheritedReadScope.Invalidate(targetProperty);
            try
            {
                binding.Attach(this, targetProperty);
                OnBindablePropertyContributorsChanged(targetProperty);
            }
            catch (Exception attachError)
            {
                ctx.BindingExpression = null;
                try
                {
                    try { binding.Dispose(); }
                    finally { ClearValueCore(targetProperty); }
                }
                catch (Exception cleanupError)
                {
                    throw new AggregateException(attachError, cleanupError);
                }
                throw;
            }
        }
        finally { ctx.IsChangingBinding = false; PublishInheritanceChange(targetProperty); }
    }

    /// <summary>解除绑定并撤销其 Local 层值，显露剩余贡献或继承/默认值。</summary>
    public void ClearBinding(BindableProperty targetProperty)
    {
        if (targetProperty is null) throw new ArgumentNullException(nameof(targetProperty));
        targetProperty.ValidateOwner(this);
        if (_properties is null || !_properties.TryGetValue(targetProperty, out var ctx)) return;
        if (ctx.IsChangingBinding || ctx.IsSetting)
            throw new InvalidOperationException("Cannot change a binding during a property or binding transition.");

        var oldBinding = ctx.BindingExpression;
        if (oldBinding is null) return;

        ctx.IsChangingBinding = true;
        try
        {
            targetProperty.GetEffectiveMetadata(GetType()).BindingChanging?.Invoke(this, oldBinding, null);
            ctx.BindingExpression = null;
            try { oldBinding.Dispose(); }
            finally { ClearValueCore(targetProperty); }
        }
        finally { ctx.IsChangingBinding = false; }
    }

    /// <summary>供 Binding 写入目标值，保留通知与 Handler 更新并标记值来源。</summary>
    internal void SetValueFromBinding(BindableProperty property, object? value, BindingBase binding)
    {
        // Reject queued writes from a removed/replaced expression by identity.
        if (_properties is null || !_properties.TryGetValue(property, out var ctx) ||
            !ReferenceEquals(ctx.BindingExpression, binding)) return;
        GetSetValue(property, value, SetValueFlags.Default | SetValueFlags.FromBinding);
    }

    /// <summary>Keep an attached expression in the local slot while revealing the current lower-priority value.</summary>
    internal void ResetValueFromBinding(BindableProperty property, BindingBase binding)
    {
        if (_properties is null || !_properties.TryGetValue(property, out var ctx) ||
            !ReferenceEquals(ctx.BindingExpression, binding) || ctx.IsSetting) return;
        ctx.IsSetting = true;
        try
        {
            var oldValue = GetValue(property);
            var fallbackValue = TryResolveOwnValue(ctx, null, null, includeLocal: false,
                out var remaining, out _, includeAnimation: false)
                ? remaining
                : GetInheritedOrDefault(property);
            var newValue = TryResolveOwnValue(ctx, null, null, includeLocal: false,
                out var effective, out _)
                ? effective
                : GetInheritedOrDefault(property);
            var metadata = property.GetEffectiveMetadata(GetType());
            var changed = !AreValuesEqual(oldValue, newValue);
            if (changed)
            {
                metadata.PropertyChanging?.Invoke(this, oldValue, newValue);
                RaisePropertyChanging(property.Name);
            }
            ctx.Value = fallbackValue;
            ctx.ValueSource = ValueSource.Binding;
            BindableInheritedReadScope.Invalidate(property);
            RaiseEffectiveValueChanged(property, metadata, oldValue, newValue, changed);
            OnBindablePropertyContributorsChanged(property);
        }
        finally { ctx.IsSetting = false; CompletePropertyContribution(property); }
    }

    internal bool ReleaseBinding(BindableProperty property, BindingBase binding)
    {
        if (_properties is not null && _properties.TryGetValue(property, out var ctx) &&
            ReferenceEquals(ctx.BindingExpression, binding))
        {
            ClearBinding(property);
            return true;
        }
        return false;
    }

    /// <summary>在对象销毁时释放全部绑定，防止事件订阅保留视图实例。</summary>
    protected internal void ClearAllBindings()
    {
        if (_properties is null) return;
        foreach (var pair in _properties)
        {
            var binding = pair.Value.BindingExpression;
            if (binding is null) continue;
            pair.Key.GetEffectiveMetadata(GetType()).BindingChanging?.Invoke(this, binding, null);
            pair.Value.BindingExpression = null;
            pair.Value.Value = null;
            pair.Value.ValueSource = ValueSource.Default;
            BindableInheritedReadScope.Invalidate(pair.Key);
            binding.Dispose();
        }
    }

    // ========================================================================
    //  派生类钩子
    // ========================================================================

    /// <summary>依赖属性值变化时调用（MxObject 重写以触发 Handler 更新）。</summary>
    protected virtual void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        // 默认无操作；MxObject 重写为 Handler?.UpdateValue(property.Name)
    }

    /// <summary>Called when a local, binding or provider contribution changes, even if its effective value does not.</summary>
    protected virtual void OnBindablePropertyContributorsChanged(BindableProperty property) { }

    /// <summary>Called after a local/provider value write or removal releases its reentrancy guard.</summary>
    protected virtual void OnBindablePropertySetCompleted(BindableProperty property)
        => BindableValueWriteCompleted?.Invoke(property);

    /// <summary>获取用于值继承的父级（MxObject 重写返回 Parent as BindableObject）。</summary>
    protected virtual BindableObject? GetInheritedParent() => null;

    // Only framework graphs with commit-time invalidation participate. Legacy native
    // objects and external BindableObject subclasses retain their live parent queries.
    internal virtual bool SupportsScopedInheritanceReads => false;

    // ========================================================================
    //  内部辅助
    // ========================================================================

    private BindablePropertyContext GetOrCreateContext(BindableProperty property)
    {
        if (!Properties.TryGetValue(property, out var ctx))
        {
            ctx = new BindablePropertyContext();
            _properties![property] = ctx;
            if (property.Inherits && !property.HasInheritanceContext) property.MarkInheritanceContext();
        }
        return ctx;
    }

    private static BindableValueEntry? FindProvider(List<BindableValueEntry> entries, object provider)
    {
        // Provider lookup is on every style/template write, including identical
        // contributions. A capturing LINQ predicate allocates even on that path.
        for (var index = 0; index < entries.Count; index++)
            if (ReferenceEquals(entries[index].Provider, provider)) return entries[index];
        return null;
    }

    private static bool TryResolveOwnValue(
        BindablePropertyContext context,
        object? excludedProvider,
        BindableValueEntry? pendingEntry,
        out object? value,
        out ValueSource source)
        => TryResolveOwnValue(context, excludedProvider, pendingEntry, includeLocal: true, out value, out source);

    private static bool TryResolveOwnValue(
        BindablePropertyContext context,
        object? excludedProvider,
        BindableValueEntry? pendingEntry,
        bool includeLocal,
        out object? value,
        out ValueSource source,
        bool includeAnimation = true)
    {
        // Most template slots have zero/one provider. Reads, first writes,
        // replacements and withdrawals share this path without changing priority
        // or callback timing. Competing contributors retain the ranking loop.
        if (context.Entries is null || context.Entries.Count == 0 ||
            context.Entries.Count == 1 && (pendingEntry is null ||
                ReferenceEquals(context.Entries[0].Provider, excludedProvider)))
        {
            var entry = context.Entries is { Count: 1 } ? context.Entries[0] : null;
            if (entry is not null && (ReferenceEquals(entry.Provider, excludedProvider) ||
                !includeAnimation && entry.Priority == BindableValuePriority.Animation)) entry = null;
            // A first write/replacement has only its pending contribution left.
            // A withdrawal has zero or one survivor. Neither needs general ranking.
            if (pendingEntry is not null) entry = pendingEntry;
            if (includeLocal && context.ValueSource is ValueSource.Local or ValueSource.Binding &&
                (entry is null || entry.Priority < BindableValuePriority.Local))
            { value = context.Value; source = context.ValueSource; return true; }
            if (entry is not null)
            { value = entry.Value; source = ToValueSource(entry.Priority); return true; }
            value = null; source = ValueSource.Default; return false;
        }
        var found = false;
        var bestPriority = int.MinValue;
        long bestOrder = long.MinValue;
        long bestSequence = long.MinValue;
        object? resolvedValue = null;
        var resolvedSource = ValueSource.Default;

        void Consider(
            BindableValuePriority priority,
            long order,
            long sequence,
            object? candidateValue,
            ValueSource candidateSource)
        {
            var numericPriority = (int)priority;
            if (found && (numericPriority < bestPriority ||
                (numericPriority == bestPriority && order < bestOrder) ||
                (numericPriority == bestPriority && order == bestOrder && sequence <= bestSequence))) return;
            found = true;
            bestPriority = numericPriority;
            bestOrder = order;
            bestSequence = sequence;
            resolvedValue = candidateValue;
            resolvedSource = candidateSource;
        }

        if (includeLocal && context.ValueSource is ValueSource.Local or ValueSource.Binding)
            Consider(BindableValuePriority.Local, 0, 0, context.Value, context.ValueSource);

        if (context.Entries is not null)
            foreach (var entry in context.Entries)
            {
                if (ReferenceEquals(entry.Provider, excludedProvider)) continue;
                if (!includeAnimation && entry.Priority == BindableValuePriority.Animation) continue;
                Consider(entry.Priority, entry.Order, entry.Sequence, entry.Value, ToValueSource(entry.Priority));
            }

        if (pendingEntry is not null)
            Consider(pendingEntry.Priority, pendingEntry.Order, pendingEntry.Sequence,
                pendingEntry.Value, ToValueSource(pendingEntry.Priority));

        value = resolvedValue;
        source = resolvedSource;
        return found;
    }

    private static ValueSource ToValueSource(BindableValuePriority priority) => priority switch
    {
        BindableValuePriority.Localization => ValueSource.Localization,
        BindableValuePriority.Theme => ValueSource.Theme,
        BindableValuePriority.ThemeTrigger => ValueSource.ThemeTrigger,
        BindableValuePriority.Style => ValueSource.Style,
        BindableValuePriority.Template => ValueSource.Template,
        BindableValuePriority.StyleTrigger => ValueSource.StyleTrigger,
        BindableValuePriority.Animation => ValueSource.Animation,
        _ => ValueSource.Local,
    };

    private static bool AreValuesEqual(object? a, object? b)
    {
        if (a is null) return b is null;
        if (b is null) return false;
        return a.Equals(b);
    }
}
