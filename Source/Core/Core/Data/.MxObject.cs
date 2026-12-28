using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public abstract class MxObject : BindableObject, IVirtualView, IDisposable
{
    protected MxObject() : this(MxuiApplication.SharedApplication
        ?? throw new InvalidOperationException(
            "MxuiApplication.SharedApplication is not initialized. " +
            "Call ApplicationBuilder.UseMxuiApp<TApp>().Use(...).Build() before constructing any view."), false) { }

    // The default application dialog services can report a missing handler as unsupported.
    private protected MxObject(IMxuiApplication sharedApp, bool allowMissingHandler)
    {
        var provider = sharedApp.ViewHandlerProvider
            ?? throw new InvalidOperationException(
                "SharedApplication.ViewHandlerProvider is null. " +
                "Check ApplicationBuilder.Use(...) registration.");

        var viewHandler = provider.CreateViewHandler(GetType());
        if (viewHandler is null && !allowMissingHandler)
            throw new InvalidOperationException(
                $"No IViewHandler registered for {GetType().FullName}. " +
                $"Check ViewHandlerProvider registration for this virtual view type.");

        viewHandler?.SetVirtualView(this);
        Handler = viewHandler;
    }

    /// <summary>
    /// 终结器：GC 回收时顺手"归零"。**这条路径上绝不碰托管 / 原生对象**（理由见 <see cref="Dispose(bool)"/>）。
    ///
    /// <para>
    /// 外面这层 <c>try/catch</c> 是<b>最后一道防线</b>：<see cref="Dispose(bool)"/> 是 <c>protected virtual</c>，
    /// 派生类可以覆写它；而终结器里抛出的异常<b>没有任何调用方能接住</b>，会直接把进程带走
    ///（.NET 2.0 起的既定行为）。与其让"GC 顺手清个对象"变成"进程随机崩溃、堆栈里只有终结器"，
    /// 不如在这里吞掉。
    /// </para>
    /// </summary>
    ~MxObject()
    {
        try { Dispose(disposing: false); }
        catch { /* 见上：终结器路径没有调用方，只能吞 */ }
    }

    private bool _disposed;
    public bool IsDisposed => _disposed;
    public event EventHandler? Disposed;

    public IViewHandler? Handler { get; set; }
    private IVirtualView? _parent;
    public event EventHandler? ParentChanged;
    public IVirtualView? Parent
    {
        get => _parent;
        set
        {
            if (ReferenceEquals(_parent, value)) return;
            _parent = value;
            if (!_disposed) FollowNativeTheme(value as BindableObject);
            ParentChanged?.Invoke(this, EventArgs.Empty);

            // （曾经在这里挂过"平台就绪级联"的记账：Parent 是"进了谁的树"在 Core 里唯一
            //   的收敛点，所以级联挂在这里才不会漏。2026-09-30 随该机制的移除一并删掉 ——
            //   「平台就绪」现在只对原生窗口成立，不再需要顺树下发。）
        }
    }

    // —— 依赖属性 → Handler 自动集成 ——
    // 当 SetValue 触发 OnBindablePropertyValueChanged 时，自动转发到 Handler?.UpdateValue
    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        Handler?.UpdateValue(property.Name);
    }

    // —— 值继承：返回父级作为继承源 ——
    protected override BindableObject? GetInheritedParent() => Parent as BindableObject;

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;

        // ★ _disposed 必须**先置位**，不能像原来那样放在末尾。
        //
        // 放在末尾时，OnDispose 一抛异常就会同时发生三件事：
        // ① ClearAllBindings() 与 Handler.DisconnectHandler() 全被跳过 —— 绑定与原生控件泄漏；
        // ② _disposed 仍是 false ⇒ 第二次 Dispose() 会把 OnDispose 再跑一遍（清理逻辑重入）；
        // ③ 公开 Dispose() 里的 GC.SuppressFinalize 也一并被跳过 ⇒ 终结器仍会跑，
        //    于是 OnDispose 在 GC 线程上被第二次调用 —— 而那条路径上抛异常会带走进程。
        // 先置位把这三条一起堵死：它表达的是"这个对象的销毁**已经开始**"，不是"已经成功"。
        // 与 DrawingElement.Dispose() 同款（那里的 IsDisposed 同样置最前）。
        _disposed = true;

        // ★ 终结器线程上**绝不能**碰托管 / 原生对象。
        //
        // Handler.DisconnectHandler() 会去拆平台原生控件（注销事件、销毁句柄），
        // ClearAllBindings() 会遍历托管绑定集合 —— 这两件事都依赖运行时服务，
        // 只能在显式 Dispose（disposing == true，即用户/UI 线程那条路）上做。
        //
        // 终结器路径（disposing == false）是 GC 线程在回收时顺手跑的最后一段代码，
        // 此时：① 它可能发生在应用关闭之后，运行时/平台服务已经拆掉；
        // ② 它会与 UI 线程竞争原生句柄；③ 终结器里抛出的异常**没有调用方能接住**，
        // 会直接把进程带走（.NET 2.0 起的既定行为）。
        // 于是"GC 顺手清个对象"变成了"进程随机崩溃"，且堆栈里只有终结器 —— 极难定位。
        //
        // 子类仍可通过 OnDispose(disposing) 自行区分两条路径（如 TrayIcon 只在
        // disposing 时 Dispose 菜单、DrawingContentView 只在 disposing 时断 Handler）。
        try
        {
            if (disposing) FollowNativeTheme(null);
            OnDispose(disposing);
        }
        catch when (!disposing)
        {
            // 终结器路径：`OnDispose` 抛出没有调用方能接住，会直接把进程带走（见上）。
            // 显式路径（disposing == true）**照常冒泡** —— 清理失败是要让人知道的，
            // 悄悄吞掉只会把问题推到更难查的地方（与 DrawingElement.Dispose 同一取舍）。
        }
        finally
        {
            // ★ 下面这两件事必须"不管 OnDispose 怎么样都做完"，而且**互相之间也不能拖累** ——
            // 一步失败不该让下一步被跳过（"抛了异常、活儿只干了一半"正是本次要修的形态）。
            if (disposing)
            {
                try { ClearAllBindings(); }
                finally
                {
                    try { Handler?.DisconnectHandler(); }
                    finally { Disposed?.Invoke(this, EventArgs.Empty); }
                }
            }
        }
    }

    protected abstract void OnDispose(bool disposing);

    public void Dispose()
    {
        // GC.SuppressFinalize 放进 finally：即使拆卸过程中抛了异常，也不能让终结器再跑一遍 ——
        // 那条路径会把 OnDispose 在 GC 线程上第二次调用。
        // （_disposed 已先置位，所以就算漏掉这里，终结器也只是空转；这层是防"以后有人挪动顺序"。）
        try { Dispose(disposing: true); }
        finally { GC.SuppressFinalize(this); }
    }
}
