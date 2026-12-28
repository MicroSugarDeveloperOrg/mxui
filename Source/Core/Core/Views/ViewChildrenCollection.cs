using System.Collections;
using System.Collections.Generic;

namespace MicroSugar.Mxui;

/// <summary>
/// 容器的子视图集合。
///
/// 存在的意义只有一个：把"Parent 维护 + 平台通知 + 布局失效"这三件事绑在集合操作上，
/// 让调用方 <c>panel.Children.Add(button)</c> 一行就完成全部副作用。
/// 如果用裸 <c>List&lt;IVirtualView&gt;</c>，这三件事就会散落到各个调用点，迟早漏掉一个 ——
/// 漏掉 Parent 会让值继承失效，漏掉平台通知会让界面上不显示，漏掉失效会让布局不刷新。
/// </summary>
public sealed class ViewChildrenCollection : IList<IVirtualView>
{
    private readonly IVirtualView _owner;
    private readonly List<IVirtualView> _inner = new();

    public ViewChildrenCollection(IVirtualView owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    public IVirtualView this[int index]
    {
        get => _inner[index];
        set
        {
            var old = _inner[index];
            if (ReferenceEquals(old, value)) return;
            ValidateChild(value);

            if (old is not null) Detach(old);
            _inner[index] = value;
            if (value is not null) Attach(value, index);

            Notify(LayoutCommands.Remove, old, index);
            Notify(LayoutCommands.Insert, value, index);
            Invalidate();
        }
    }

    public int Count => _inner.Count;
    public bool IsReadOnly => false;

    public void Add(IVirtualView item)
    {
        ValidateChild(item);

        _inner.Add(item);
        Attach(item, _inner.Count - 1);
        Notify(LayoutCommands.Add, item);
        Invalidate();
    }

    /// <summary>
    /// 把子视图插入到指定位置。
    ///
    /// <para>
    /// <b>index 同时是绘制层次</b>：这里在 Core 列表里插到第 <paramref name="index"/> 位，
    /// 平台侧收到同样的 index 后要在原生容器里插到同一位置 —— 于是"Core 的顺序"与
    /// "屏幕上的层次"始终是同一个东西。平台侧忽略 index 会静默破坏这条一致性，
    /// 详见 <see cref="LayoutCommands.Insert"/> 的契约说明。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> 超出 <c>[0, Count]</c>。</exception>
    public void Insert(int index, IVirtualView item)
    {
        ValidateChild(item);

        // List<T>.Insert 自己也会抛，但异常信息里只有 "index"，看不出是哪一层出的问题。
        // 这里显式拦一次，把"容器的子视图_insert_越界"这个语境写进异常。
        if (index < 0 || index > _inner.Count)
            throw new ArgumentOutOfRangeException(
                nameof(index), index,
                $"插入位置超出范围。允许 [0, {_inner.Count}]（等于 Count 时等价于追加到末尾）。");

        _inner.Insert(index, item);
        Attach(item, index);
        Notify(LayoutCommands.Insert, item, index);
        Invalidate();
    }

    public bool Remove(IVirtualView item)
    {
        if (item is null) return false;

        int index = _inner.IndexOf(item);
        if (index < 0) return false;

        RemoveAt(index);
        return true;
    }

    public void RemoveAt(int index)
    {
        var item = _inner[index];
        _inner.RemoveAt(index);
        Detach(item);
        Notify(LayoutCommands.Remove, item, index);
        Invalidate();
    }

    public void Clear()
    {
        if (_inner.Count == 0) return;

        var removed = _inner.ToArray();
        _inner.Clear();
        foreach (var item in removed) Detach(item);

        _owner.Handler?.Invoke(LayoutCommands.Clear, null);
        Invalidate();
    }

    public bool Contains(IVirtualView item) => _inner.Contains(item);
    public void CopyTo(IVirtualView[] array, int arrayIndex) => _inner.CopyTo(array, arrayIndex);
    public int IndexOf(IVirtualView item) => _inner.IndexOf(item);

    public IEnumerator<IVirtualView> GetEnumerator() => _inner.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _inner.GetEnumerator();

    private void ValidateChild(IVirtualView child)
    {
        _ = child ?? throw new ArgumentNullException(nameof(child));
        if (child.Parent is not null || _inner.Contains(child))
            throw new InvalidOperationException("视图已属于一个容器；请先从原容器移除。");
        for (IVirtualView? ancestor = _owner; ancestor is not null; ancestor = ancestor.Parent)
            if (ReferenceEquals(ancestor, child))
                throw new InvalidOperationException("视图不能包含自身或其祖先。");
    }

    private void Attach(IVirtualView child, int index)
    {
        child.Parent = _owner;
        if (child is IView view) view.OnLoaded();

        // 行 / 列号（Grid）、Left / Top（Canvas）这类附加属性，存在子视图自己的
        // BindableObject 字典里 —— 容器收不到这些变更通知，只能反过来监听子视图的
        // PropertyChanged。挂载点就在这里：父容器若实现 IAttachedPropertyWatcher
        //（internal 接口，定义在 Core/Views，Grid / Canvas 在 Controls 里实现它），
        // 就在 Attach / Detach 时对称地订阅 / 退订。
        // 走接口而不是直接引用具体容器，避免 Core/Views → Controls 的反向依赖。
        if (_owner is IAttachedPropertyWatcher watcher)
            watcher.WatchChild(child);
    }

    private void Detach(IVirtualView child)
    {
        if (_owner is IAttachedPropertyWatcher watcher)
            watcher.UnwatchChild(child);

        if (child.Parent == _owner) child.Parent = null;
        if (child is IView view) view.OnUnloaded();
    }

    private void Notify(string command, IVirtualView? child, int index = -1)
    {
        if (child is null) return;
        _owner.Handler?.Invoke(command, new LayoutChildChange(child, index));
    }

    private void Invalidate()
    {
        if (_owner is IView view) view.InvalidateMeasure();
    }
}
