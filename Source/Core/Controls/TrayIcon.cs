using System.Collections;
using System.Windows.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>应用级托盘控件。它有平台呈现，但不参与窗口布局。</summary>
public sealed class TrayIcon : MxObject, ITrayIcon
{
    public static readonly BindableProperty<TrayIcon, ImageSource?> IconProperty =
        BindableProperty<TrayIcon, ImageSource?>.Create(nameof(Icon), defaultValue: null);
    public ImageSource? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public static readonly BindableProperty<TrayIcon, string> ToolTipProperty =
        BindableProperty<TrayIcon, string>.Create(nameof(ToolTip), defaultValue: string.Empty);
    public string ToolTip
    {
        get => GetValue(ToolTipProperty);
        set => SetValue(ToolTipProperty, value ?? string.Empty);
    }

    public static readonly BindableProperty<TrayIcon, bool> IsVisibleProperty =
        BindableProperty<TrayIcon, bool>.Create(nameof(IsVisible), defaultValue: true);
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    // MxObject 的基类构造阶段已装配 Handler 并执行 Mapper，因此必须延迟创建菜单。
    private TrayMenu? _menu;
    public TrayMenu Menu => _menu ??= new TrayMenu(this);
    ITrayMenu ITrayIcon.Menu => Menu;

    public event EventHandler? Activated;
    public void OnActivated(EventArgs e) => Activated?.Invoke(this, e);

    protected override void OnDispose(bool disposing)
    {
        if (disposing) _menu?.Dispose();
    }
}

public sealed class TrayMenu : ITrayMenu, IDisposable
{
    private readonly TrayMenuItemCollection _items;
    internal TrayMenu(ITrayIcon owner) => _items = new TrayMenuItemCollection(owner, null);
    public IList<ITrayMenuItemBase> Items => _items;
    public void Dispose() => _items.Clear();
}

/// <summary>菜单节点基类。菜单项属性走 BindableObject，因此也可绑定。</summary>
public abstract class TrayMenuItemBase : BindableObject, ITrayMenuItemBase
{
    internal IVirtualView? Owner { get; private set; }
    internal TrayMenuItemCollection? Parent { get; set; }

    internal void Attach(IVirtualView? owner)
    {
        if (ReferenceEquals(Owner, owner)) return;
        var oldOwner = Owner;
        Owner = owner;
        OnOwnerChanged(oldOwner, owner);
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        Owner?.Handler?.Invoke(TrayCommands.RefreshMenu);
    }

    protected virtual void OnOwnerChanged(IVirtualView? oldOwner, IVirtualView? newOwner) { }
}

public sealed class TrayMenuItem : TrayMenuItemBase, ITrayMenuItem
{
    private readonly TrayMenuItemCollection _items;

    public static readonly BindableProperty<TrayMenuItem, string> TextProperty =
        BindableProperty<TrayMenuItem, string>.Create(nameof(Text), defaultValue: string.Empty);
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value ?? string.Empty); }

    public static readonly BindableProperty<TrayMenuItem, bool> IsEnabledProperty =
        BindableProperty<TrayMenuItem, bool>.Create(nameof(IsEnabled), defaultValue: true);
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }

    public static readonly BindableProperty<TrayMenuItem, bool> IsCheckedProperty =
        BindableProperty<TrayMenuItem, bool>.Create(nameof(IsChecked), defaultValue: false);
    public bool IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }

    public static readonly BindableProperty<TrayMenuItem, ICommand?> CommandProperty =
        BindableProperty<TrayMenuItem, ICommand?>.Create(
            nameof(Command), defaultValue: null,
            propertyChanged: static (item, oldCommand, newCommand) => item.OnCommandChanged(oldCommand, newCommand));
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    public IList<ITrayMenuItemBase> Items => _items;

    public TrayMenuItem(string text, ICommand? command = null)
    {
        _items = new TrayMenuItemCollection(null, this);
        Text = text ?? throw new ArgumentNullException(nameof(text));
        Command = command;
    }

    public void Execute()
    {
        if (IsEnabled && Command?.CanExecute(null) == true) Command.Execute(null);
    }

    protected override void OnOwnerChanged(IVirtualView? oldOwner, IVirtualView? newOwner)
    {
        var command = Command;
        if (command is not null)
        {
            if (oldOwner is not null) command.CanExecuteChanged -= CommandCanExecuteChanged;
            if (newOwner is not null) command.CanExecuteChanged += CommandCanExecuteChanged;
        }
        _items.SetOwner(newOwner);
    }

    private void OnCommandChanged(ICommand? oldCommand, ICommand? newCommand)
    {
        if (Owner is null) return;
        if (oldCommand is not null) oldCommand.CanExecuteChanged -= CommandCanExecuteChanged;
        if (newCommand is not null) newCommand.CanExecuteChanged += CommandCanExecuteChanged;
    }

    private void CommandCanExecuteChanged(object? sender, EventArgs e)
        => Owner?.Handler?.Invoke(TrayCommands.RefreshMenu);
}

public sealed class TrayMenuSeparator : TrayMenuItemBase, ITrayMenuSeparator { }

public sealed class TrayMenuItemCollection : IList<ITrayMenuItemBase>
{
    private readonly List<ITrayMenuItemBase> _items = new();
    private IVirtualView? _owner;
    private readonly TrayMenuItem? _parentItem;

    internal TrayMenuItemCollection(IVirtualView? owner, TrayMenuItem? parentItem)
    {
        _owner = owner;
        _parentItem = parentItem;
    }

    public ITrayMenuItemBase this[int index]
    {
        get => _items[index];
        set
        {
            Validate(value);
            var old = _items[index];
            if (ReferenceEquals(old, value)) return;
            Detach(old);
            _items[index] = value;
            Attach(value);
            Notify();
        }
    }

    public int Count => _items.Count;
    public bool IsReadOnly => false;
    public void Add(ITrayMenuItemBase item) { Validate(item); _items.Add(item); Attach(item); Notify(); }
    public void Clear()
    {
        if (_items.Count == 0) return;
        foreach (var item in _items) Detach(item);
        _items.Clear();
        Notify();
    }
    public bool Contains(ITrayMenuItemBase item) => _items.Contains(item);
    public void CopyTo(ITrayMenuItemBase[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
    public IEnumerator<ITrayMenuItemBase> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public int IndexOf(ITrayMenuItemBase item) => _items.IndexOf(item);
    public void Insert(int index, ITrayMenuItemBase item) { Validate(item); _items.Insert(index, item); Attach(item); Notify(); }
    public bool Remove(ITrayMenuItemBase item) { var index = _items.IndexOf(item); if (index < 0) return false; RemoveAt(index); return true; }
    public void RemoveAt(int index) { var item = _items[index]; _items.RemoveAt(index); Detach(item); Notify(); }

    internal void SetOwner(IVirtualView? owner)
    {
        if (ReferenceEquals(_owner, owner)) return;
        _owner = owner;
        foreach (var item in _items) AttachToOwner(item);
    }

    private void Validate(ITrayMenuItemBase item)
    {
        _ = item ?? throw new ArgumentNullException(nameof(item));
        if (item is not TrayMenuItemBase concrete)
            throw new ArgumentException("菜单集合只接受 mxui 提供的托盘菜单项实现。", nameof(item));
        if (concrete.Parent is not null || _items.Contains(item))
            throw new InvalidOperationException("托盘菜单项已属于一个菜单；请先从原菜单移除。");
        for (TrayMenuItem? parent = _parentItem; parent is not null; parent = parent.Parent?._parentItem)
            if (ReferenceEquals(parent, item))
                throw new InvalidOperationException("托盘菜单不能包含自身或其祖先。");
    }

    private void Attach(ITrayMenuItemBase item)
    {
        var concrete = (TrayMenuItemBase)item;
        concrete.Parent = this;
        AttachToOwner(item);
    }
    private void AttachToOwner(ITrayMenuItemBase item) => ((TrayMenuItemBase)item).Attach(_owner);
    private void Detach(ITrayMenuItemBase item)
    {
        var concrete = (TrayMenuItemBase)item;
        concrete.Parent = null;
        concrete.Attach(null);
    }
    private void Notify() => _owner?.Handler?.Invoke(TrayCommands.RefreshMenu);
}
