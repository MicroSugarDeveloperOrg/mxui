namespace MicroSugar.Mxui;

/// <summary>
/// <see cref="ICapabilityRegistry"/> 的实现：一张"契约类型 → 实例"的表。
///
/// <para>
/// <b>不是公共 API</b>：外部只通过 <see cref="IMxuiApplication.Capabilities"/> 拿到它。
/// 装配入口是 <c>ApplicationBuilder.UseCapability&lt;TCapability&gt;(...)</c>，
/// 注册发生在 <c>Build()</c> 内（见该类注释里对时序的说明）。
/// </para>
///
/// <para>
/// <b>表在构造时就铺满了兜底</b>：初值来自 <see cref="CapabilityDefaults"/>，
/// 注册只是<b>替换</b>其中某个键的值，不会新增键 ——
/// 于是"契约集封闭"这件事由数据结构本身保证，而不是靠纪律。
/// </para>
///
/// <para>
/// <b>读侧不加锁</b>：注册全部发生在 <c>Build()</c> 期间，而 <c>SharedApplication</c>
/// 在 <c>Build()</c> 的最后一步才发布；此后本表只读。这一点与
/// <c>DisplayService</c> / <c>KeyboardService</c> 用锁的做法不同 ——
/// 那些服务的读点不敏感，而 <see cref="IMeasureCapability{TSource}.Measure"/>
/// 在布局热路径上，每次查表都进锁不值得。
/// </para>
/// </summary>
internal sealed class CapabilityRegistry : ICapabilityRegistry
{
    readonly Dictionary<Type, object> _entries;

    internal CapabilityRegistry()
    {
        _entries = new Dictionary<Type, object>(CapabilityDefaults.Entries.Count);
        foreach (var entry in CapabilityDefaults.Entries)
            _entries[entry.Type] = entry.Instance;
    }

    /// <inheritdoc />
    public TCapability Get<TCapability>() where TCapability : class
    {
        if (_entries.TryGetValue(typeof(TCapability), out var instance) && instance is TCapability capability)
            return capability;

        throw new InvalidOperationException(
            $"'{Describe(typeof(TCapability))}' 不在框架声明的能力契约清单里。" +
            DescribeMissingContract(typeof(TCapability)));
    }

    /// <inheritdoc />
    public bool TryGet<TCapability>(out TCapability? capability) where TCapability : class
    {
        if (_entries.TryGetValue(typeof(TCapability), out var instance) && instance is TCapability typed)
        {
            capability = typed;
            return true;
        }

        capability = null;
        return false;
    }

    /// <summary>
    /// 替换某个契约的实现。只允许在 <c>Build()</c> 期间调用。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="instance"/> 为 <c>null</c>。</exception>
    /// <exception cref="InvalidOperationException">
    /// <typeparamref name="TCapability"/> 不在契约清单里 —— 装配错误，当场报出，
    /// 而不是留到运行期变成"查不到"。
    /// </exception>
    internal void Register<TCapability>(TCapability? instance) where TCapability : class
    {
        if (instance is null)
            throw new ArgumentNullException(nameof(instance));

        var type = typeof(TCapability);
        if (!_entries.ContainsKey(type))
            throw new InvalidOperationException(
                $"'{Describe(type)}' 不是框架声明的能力契约，不能注册。" +
                DescribeMissingContract(type));

        _entries[type] = instance;
    }

    private string DescribeMissingContract(Type type)
    {
        if (type == typeof(IFileDialogPresenter))
            return "文件对话框通过视图处理器提供。请使用 OpenFileDialog.IsSupported 和 OpenFileDialog.ShowAsync(owner)。";
        if (type == typeof(IMessageBoxPresenter))
            return "消息框通过视图处理器提供。请使用 MessageBox.IsSupported 和 MessageBox.ShowAsync(owner)。";
        return $"已知契约：{DescribeAll()}。新增契约请先登记到 CapabilityDefaults。";
    }

    /// <summary>
    /// 契约清单的可读罗列，只用于异常消息。
    /// 用反射拼名字而不是直接 <c>ToString()</c>，因为构造泛型的 <c>ToString()</c>
    /// 会带上完整程序集限定的类型参数（<c>IMeasureCapability`1[MicroSugar…TextLayoutRequest]</c>），
    /// 读起来费力 —— 而这条消息是给人看的。
    /// </summary>
    string DescribeAll() => string.Join("、", _entries.Keys.Select(Describe));

    static string Describe(Type type)
    {
        if (!type.IsGenericType) return type.Name;

        var name = type.Name;
        var tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];

        return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(a => a.Name))}>";
    }
}
