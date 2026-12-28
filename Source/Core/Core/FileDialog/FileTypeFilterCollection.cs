using System.Collections;
using System.Collections.Generic;

namespace MicroSugar.Mxui;

/// <summary>
/// 文件对话框的过滤器集合。
///
/// <para>
/// 存在的意义与 <see cref="ViewChildrenCollection"/> / <c>TrayMenuItemCollection</c>
/// 一致：把"归属维护 + 平台通知"这两件事绑在集合操作上，
/// 让调用方 <c>dialog.Filters.Add(...)</c> 一行就完成全部副作用。
/// 如果用裸 <c>List&lt;FileTypeFilter&gt;</c>，那么"我加了一条过滤器"这件事
/// 永远到不了平台 —— 对话框弹出时看到的还是旧过滤条件。
/// </para>
///
/// <para>
/// <b>通知是"两条路"</b>：①集合本身的增删改；②<see cref="FileTypeFilter"/> 内部
/// 三个切面的增删改（靠 <see cref="FileTypeFilter.Attach"/> 反向挂回来）。
/// 两条都收敛到 <see cref="NotifyFilterChanged"/>，最终发同一个键
/// <c>nameof(IFileDialog.Filters)</c>。少任何一条都会得到
/// "用户改了、没报错、界面没变"这种最难查的效果。
/// </para>
///
/// <para>
/// <b>不做"过滤器的排他归属"</b>（对比托盘菜单集合会拒绝
/// 一个菜单项同时属于两个菜单）：托盘菜单是<b>树节点</b>，有 Parent 链，
/// 排他性由结构决定；而过滤器是一份可共享的描述，同一个实例用在两个对话框里
/// 在语义上完全成立，也是合理的复用。所以这里只拒绝 <c>null</c>。
/// </para>
/// </summary>
public sealed class FileTypeFilterCollection : IList<FileTypeFilter>
{
    private readonly IVirtualView _owner;
    private readonly List<FileTypeFilter> _inner = new();

    public FileTypeFilterCollection(IVirtualView owner)
        => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    public FileTypeFilter this[int index]
    {
        get => _inner[index];
        set
        {
            var old = _inner[index];
            if (ReferenceEquals(old, value)) return;
            Validate(value);

            old.Attach(null);
            _inner[index] = value;
            value.Attach(this);
            NotifyFilterChanged();
        }
    }

    public int Count => _inner.Count;
    public bool IsReadOnly => false;

    public void Add(FileTypeFilter item)
    {
        Validate(item);
        _inner.Add(item);
        item.Attach(this);
        NotifyFilterChanged();
    }

    public void Insert(int index, FileTypeFilter item)
    {
        Validate(item);
        if (index < 0 || index > _inner.Count)
            throw new ArgumentOutOfRangeException(
                nameof(index), index,
                $"插入位置超出范围。允许 [0, {_inner.Count}]（等于 Count 时等价于追加到末尾）。");

        _inner.Insert(index, item);
        item.Attach(this);
        NotifyFilterChanged();
    }

    public bool Remove(FileTypeFilter item)
    {
        if (item is null) return false;
        if (!_inner.Remove(item)) return false;

        item.Attach(null);
        NotifyFilterChanged();
        return true;
    }

    public void RemoveAt(int index)
    {
        var item = _inner[index];
        _inner.RemoveAt(index);
        item.Attach(null);
        NotifyFilterChanged();
    }

    public void Clear()
    {
        if (_inner.Count == 0) return;

        foreach (var item in _inner) item.Attach(null);
        _inner.Clear();
        NotifyFilterChanged();
    }

    public bool Contains(FileTypeFilter item) => _inner.Contains(item);
    public void CopyTo(FileTypeFilter[] array, int arrayIndex) => _inner.CopyTo(array, arrayIndex);
    public IEnumerator<FileTypeFilter> GetEnumerator() => _inner.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public int IndexOf(FileTypeFilter item) => _inner.IndexOf(item);

    /// <summary>
    /// 把"过滤器集合变了"通知给平台。
    ///
    /// <para>
    /// <b>只发 <c>UpdateValue</c>、不发命令</b>：这是<b>声明式配置</b>的变化，
    /// 不是"请平台做一件事"。与托盘菜单集合用
    /// <c>TrayCommands.RefreshMenu</c> 不同 —— 那里的菜单需要平台
    /// <b>重建</b>一整棵原生菜单树（一个动作），而这里的过滤器只是对话框
    /// 下一次呈现时读的配置。各桥的映射负责把它写进原生对象。
    /// </para>
    ///
    /// <para>
    /// 没有 Handler 时静默返回（对话框还没装配到平台，或已经断开）——
    /// 与全框架"契约绝不抛"的姿态一致。
    /// </para>
    /// </summary>
    internal void NotifyFilterChanged() => _owner.Handler?.UpdateValue(nameof(IFileDialog.Filters));

    private static void Validate(FileTypeFilter item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
    }
}
