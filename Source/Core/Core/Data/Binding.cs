using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 属性绑定。监听 ViewModel 的 PropertyChanged，将值同步到 View 的目标属性。
/// 支持 OneWay / TwoWay / OneWayToSource / OneTime 模式与可选 IValueConverter。
/// 当目标为 BindableObject 且提供 BindableProperty 时，使用无反射快速路径。
/// </summary>
/// <remarks>
/// <b>与裁剪（trimming）的关系，使用字符串绑定前请知悉</b>：目标为 <see cref="BindableObject"/> +
/// <see cref="BindableProperty"/> 时走<b>无反射</b>快速路径，裁剪器看得见，安全；
/// 而<b>字符串属性名</b>那条路必须反射，在 <c>TrimMode=full</c> 下可能因成员被裁而<b>静默失效</b>
/// （表现为"值推不过去"，不是抛异常）。具体代价、实测数据与抑制理由见 <see cref="FindProperty"/>。
/// </remarks>
public sealed class Binding : BindingBase, IDisposable
{
    private object? _source;
    private object? _target;
    private readonly string _sourceProperty;
    private string _targetProperty;
    private BindableProperty? _targetBindableProperty;
    private IValueConverter? _converter;
    private object? _converterParameter;
    private CultureInfo? _culture;
    private bool _disposed;
    private IDisposable? _sourceSubscription;
    private PropertyChangedEventHandler? _targetHandler;
    private object? _lastTargetBaseValue;
    private int _targetUpdates;
    private DataValidationObserver? _validation;

    // —— 原有构造函数（反射路径，保留用于普通 INPC 目标）——
    public Binding(object source, string sourceProperty, object target, string targetProperty, BindingMode mode = BindingMode.OneWay)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _sourceProperty = sourceProperty ?? throw new ArgumentNullException(nameof(sourceProperty));
        _targetProperty = targetProperty ?? throw new ArgumentNullException(nameof(targetProperty));
        Mode = mode;
        Initialize();
    }

    // —— 新增构造函数：BindableProperty 目标快速路径（无反射）——
    public Binding(object source, string sourceProperty, BindableObject target, BindableProperty targetProperty, BindingMode mode = BindingMode.OneWay)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _sourceProperty = sourceProperty ?? throw new ArgumentNullException(nameof(sourceProperty));
        _targetBindableProperty = targetProperty ?? throw new ArgumentNullException(nameof(targetProperty));
        targetProperty.ValidateOwner(target);
        _targetProperty = targetProperty.Name;
        Mode = mode;
        // Use the same ownership/lifecycle path as deferred bindings.
        _target = null;
        target.SetBinding(targetProperty, this);
    }

    /// <summary>
    /// 创建尚未附加目标的绑定。应通过 BindableObject.SetBinding 附加到目标属性。
    /// </summary>
    public Binding(object source, string sourceProperty, BindingMode mode = BindingMode.OneWay)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _sourceProperty = sourceProperty ?? throw new ArgumentNullException(nameof(sourceProperty));
        _targetProperty = string.Empty;
        Mode = mode;
    }

    internal override void ValidateTarget(BindableObject target, BindableProperty targetProperty)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(Binding));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (targetProperty is null) throw new ArgumentNullException(nameof(targetProperty));
        targetProperty.ValidateOwner(target);

        if (_target is not null)
        {
            if (!ReferenceEquals(_target, target))
                throw new InvalidOperationException("This Binding is already attached to a different target.");
            if (_targetBindableProperty is not null && !ReferenceEquals(_targetBindableProperty, targetProperty))
                throw new InvalidOperationException("This Binding is already attached to a different target property.");
            if (_targetBindableProperty is null && !string.Equals(_targetProperty, targetProperty.Name, StringComparison.Ordinal))
                throw new InvalidOperationException("This Binding is already attached to a different target property.");

        }
    }

    internal override void Attach(BindableObject target, BindableProperty targetProperty)
    {
        ValidateTarget(target, targetProperty);

        if (_target is not null)
        {
            _targetBindableProperty = targetProperty;
            return;
        }

        _target = target;
        _targetBindableProperty = targetProperty;
        _targetProperty = targetProperty.Name;
        Initialize();
    }

    public Binding SetConverter(IValueConverter converter)
    {
        _converter = converter;
        PushToTarget();
        return this;
    }

    public Binding SetConverterParameter(object? parameter)
    {
        _converterParameter = parameter;
        PushToTarget();
        return this;
    }

    public Binding SetCulture(CultureInfo culture)
    {
        _culture = culture;
        PushToTarget();
        return this;
    }

    private void Initialize()
    {
        if (_target is DrawControls.IDrawingRootAware root) root.VisualRootChanged += RootChanged;
        if (_target is BindableObject targetObject && _targetBindableProperty is { } targetField && DataValidationObserver.CanObserve(_source))
        { _validation = new(targetObject, targetField); _validation.Observe(_source, _sourceProperty); }
        if (Mode == BindingMode.OneTime)
        {
            PushToTarget();
            return;
        }

        if (Mode is BindingMode.OneWay or BindingMode.TwoWay)
        {
            if (_source is INotifyPropertyChanged source)
                _sourceSubscription = new WeakPropertySubscription<Binding>(source, this, static (binding, sender, args) => binding.OnSourcePropertyChanged(sender, args));
            PushToTarget();
        }

        if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
        {
            if (_target is BindableObject target && _targetBindableProperty is { } property)
            {
                _lastTargetBaseValue = target.GetValueWithoutAnimation(property);
                target.BindableValueWriteCompleted += OnTargetValueWriteCompleted;
            }
            else
            {
                _targetHandler = OnTargetPropertyChanged;
                Subscribe(_target, _targetHandler);
            }
            if (Mode == BindingMode.OneWayToSource)
                PushToSource();
        }
    }

    private void RootChanged(object? sender, DrawControls.DrawingRootChangedEventArgs args)
    {
        _validation?.Dispose(); _validation = null;
        if (_disposed || _target is not BindableObject target || _targetBindableProperty is not { } field) return;
        target.ClearValidationErrors(field, this);
        if (args.NewRoot is not null && DataValidationObserver.CanObserve(_source))
        { _validation = new(target, field); _validation.Observe(_source, _sourceProperty); }
    }

    private void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == _sourceProperty || string.IsNullOrEmpty(e.PropertyName))
            PushToTarget();
    }

    private void OnTargetPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == _targetProperty || string.IsNullOrEmpty(e.PropertyName))
            PushToSource();
    }

    private void OnTargetValueWriteCompleted(BindableProperty property)
    {
        if (_disposed || !ReferenceEquals(property, _targetBindableProperty) || _target is not BindableObject target) return;
        var value = target.GetValueWithoutAnimation(property);
        if (Equals(value, _lastTargetBaseValue)) return;
        _lastTargetBaseValue = value;
        if (_targetUpdates == 0) PushToSource();
    }

    private void PushToTarget()
    {
        InvokeOnDispatcher(PushToTargetCore);
    }

    /// <summary>
    /// 把源属性读出、转换和目标写入作为一个整体放到 UI 线程执行。
    ///
    /// <para>
    /// ViewModel 常在后台任务完成时引发 <see cref="INotifyPropertyChanged.PropertyChanged"/>。
    /// 若直接在该回调中调用 <see cref="BindableObject.SetValueFromBinding"/>，最终会让 Handler
    /// 从后台线程访问原生控件。这里统一通过应用已注册的 Dispatcher 回到 UI 线程。</para>
    /// <para>
    /// 没有 Application / Dispatcher 的纯 Core、设计器和测试场景保持原有的直接执行行为。
    /// 排队后再次检查 <see cref="_disposed"/>，保证已经解除或销毁的绑定不会写入目标。</para>
    /// </summary>
    private void PushToTargetCore()
    {
        if (_disposed || _source is null || _target is null) return;
        _validation?.Refresh();
        var value = GetSourceValue();

        // 快速路径：目标为 BindableObject + BindableProperty（无反射）
        if (_targetBindableProperty is not null && _target is BindableObject bo)
        {
            try
            {
                if (_converter is not null)
                {
                    var type = _targetBindableProperty.PropertyType;
                    value = _converter.Convert(value, type, _converterParameter, _culture ?? CultureInfo.CurrentUICulture);
                }
                _targetUpdates++;
                try { bo.SetValueFromBinding(_targetBindableProperty, value, this); }
                finally { _targetUpdates--; }
                bo.ClearValidationErrors(_targetBindableProperty, this);
            }
            catch (Exception error) when (error is FormatException or OverflowException)
            { bo.SetValidationErrors(_targetBindableProperty, this, [new(error.Message, DataValidationErrorKind.Conversion)]); }
            return;
        }

        // 反射回退路径
        var targetType = GetPropertyType(_target, _targetProperty);
        if (targetType is null) return;
        if (_converter is not null)
            value = _converter.Convert(value, targetType, _converterParameter, _culture ?? CultureInfo.CurrentUICulture);
        SetProperty(_target, _targetProperty, value);
    }

    private void PushToSource()
    {
        InvokeOnDispatcher(PushToSourceCore);
    }

    /// <summary>
    /// 将 TwoWay / OneWayToSource 的源回写也放在 UI 线程执行，保持绑定的两个方向具有相同线程语义。
    /// </summary>
    private void PushToSourceCore()
    {
        if (_disposed || _source is null || _target is null) return;

        // 快速路径：目标为 BindableObject + BindableProperty（无反射）
        object? value;
        if (_targetBindableProperty is not null && _target is BindableObject bo)
        {
            value = bo.GetValueWithoutAnimation(_targetBindableProperty);
        }
        else
        {
            value = GetProperty(_target, _targetProperty);
        }

        var sourceType = GetPropertyType(_source, _sourceProperty);
        if (sourceType is null) return;
        try
        {
            if (_converter is not null)
                value = _converter.ConvertBack(value, sourceType, _converterParameter, _culture ?? CultureInfo.CurrentUICulture);
            SetProperty(_source, _sourceProperty, value);
            if (_target is BindableObject target && _targetBindableProperty is { } field) target.ClearValidationErrors(field, this);
            _validation?.Refresh();
        }
        catch (Exception error) when (_target is BindableObject && _targetBindableProperty is not null &&
            error is FormatException or OverflowException or TargetInvocationException)
        { ((BindableObject)_target).SetValidationErrors(_targetBindableProperty, this, [new((error.InnerException ?? error).Message, DataValidationErrorKind.SourceWrite)]); }
    }

    private static void InvokeOnDispatcher(Action action)
    {
        // SharedApplication 在框架未初始化时运行时值为 null；这里显式允许纯 Core 使用场景回退直调。
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        if (dispatcher is null || !dispatcher.IsInvokeRequired)
        {
            action();
            return;
        }

        dispatcher.Invoke(action);
    }

    private object? GetSourceValue() => GetProperty(_source, _sourceProperty);

    private static void Subscribe(object? obj, PropertyChangedEventHandler handler)
    {
        if (obj is INotifyPropertyChanged inpc)
            inpc.PropertyChanged += handler;
    }

    private static void Unsubscribe(object? obj, PropertyChangedEventHandler handler)
    {
        if (obj is INotifyPropertyChanged inpc)
            inpc.PropertyChanged -= handler;
    }

    /// <summary>
    /// 按名字查找属性 —— <b>读值 / 写值 / 取类型这三条反射路径共用这一处查找</b>，
    /// 所以针对它的 trim 抑制也只有这一处（原来三处各查一遍，等于把同一个抑制写三遍）。
    ///
    /// <para>
    /// <b>为什么这里注定会有一条 IL2075</b>：<c>Type.GetProperty(string, BindingFlags)</c> 声明自己需要
    /// <c>DynamicallyAccessedMembers(PublicProperties | NonPublicProperties)</c> ——
    /// 换句话说，"要按名字查属性，先让裁剪器知道这些属性必须留下"。
    /// 而本类的属性名是 <b>public API 里的运行时字符串</b>（<c>new Binding(source, "Name", target, "Name")</c>），
    /// 静态上无从得知会碰到哪些属性，因此这个要求在<b>类内部无法被满足</b>，警告不是误报。
    /// </para>
    ///
    /// <para>
    /// <b>那给参数加 <c>[DynamicallyAccessedMembers]</c> 行不行</b>：不行，标注必须一路往上游传递才算数。
    /// <c>Binding</c> 的 source / target 是 <c>object</c>，在它上面加标注等于要求每个调用方
    /// （连示例里的 ViewModel 字段）都去标注自己的类型 —— 把"字符串绑定天然无法静态验证"这件事
    /// 摊派给所有使用者，代价远大于收益。所以这里选择就地抑制，并把代价写在下面。
    /// </para>
    ///
    /// <para>
    /// <b>抑制掉的是什么（代价必须说清楚，不能让抑制变成遮羞布）</b>：
    /// 在 <c>TrimMode=full</c>（Apple 平台 Release 的默认档）下，只被字符串引用的成员<b>真的会被裁掉</b>。
    /// 实测（net10.0 控制台 + <c>PublishTrimmed=true</c> + <c>TrimMode=full</c>，属性仅经字符串引用）：
    /// <code>
    /// 未裁剪：tgt.Mirror = hello   --源变更--&gt; changed
    /// 裁剪后：tgt.Mirror = (未设置) --源变更--&gt; (未设置)   // set_Mirror 已被移除，绑定静默失效
    /// </code>
    /// 本方法对这种情况的承诺只有<b>"不会崩"</b>：查不到就返回 null ——
    /// 读侧得到 null，写侧（见 <see cref="SetProperty"/> 的 <c>prop?.CanWrite</c>）直接跳过。
    /// 也就是说，警告消失不等于问题消失。
    /// </para>
    ///
    /// <para>
    /// <b>真需要 trim 安全时的出路</b>：
    /// <list type="number">
    /// <item>走无反射那条路 —— 目标为 <see cref="BindableObject"/> + <see cref="BindableProperty"/>
    /// （<see cref="PushToTargetCore"/> 的快速路径），属性由 <c>BindableProperty</c> 静态持有，裁剪器看得见；</item>
    /// <item>或在应用侧用 <c>[DynamicDependency]</c> / 根程序集描述符，把确实要用字符串绑定的属性钉住。</item>
    /// </list>
    /// </para>
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "属性名是运行时字符串，无法用 DynamicallyAccessedMembers 表达（详见方法注释）；此处承诺仅为查不到时返回 null 而不抛异常。")]
    private static PropertyInfo? FindProperty(object obj, string propertyName)
        => obj.GetType().GetProperty(propertyName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

    private static object? GetProperty(object? obj, string propertyName)
        => obj is null ? null : FindProperty(obj, propertyName)?.GetValue(obj);

    private static void SetProperty(object obj, string propertyName, object? value)
    {
        // 属性不存在 / 被裁剪掉 / 只读 —— 三种情况都会落到"什么都不做"。
        var prop = FindProperty(obj, propertyName);
        if (prop?.CanWrite == true)
            prop.SetValue(obj, value);
    }

    private static Type? GetPropertyType(object obj, string propertyName)
        => FindProperty(obj, propertyName)?.PropertyType;

    public override void Dispose()
    {
        if (_disposed) return;
        var target = _target as BindableObject;
        var property = _targetBindableProperty;
        if (property is not null && target?.ReleaseBinding(property, this) == true) return;
        _disposed = true;
        if (_target is DrawControls.IDrawingRootAware root) root.VisualRootChanged -= RootChanged;
        _validation?.Dispose(); _validation = null;
        if (property is not null && target is not null)
        {
            target.BindableValueWriteCompleted -= OnTargetValueWriteCompleted;
            target.ClearValidationErrors(property, this);
        }
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        if (_targetHandler is not null) Unsubscribe(_target, _targetHandler);
        _source = null;
        _target = null;
        _targetHandler = null;
        _targetBindableProperty = null;
    }
}
