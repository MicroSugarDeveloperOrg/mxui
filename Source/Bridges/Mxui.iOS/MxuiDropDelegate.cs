using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Input;
using ObjCRuntime;
using UIKit;
using UView = UIKit.UIView;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件）的会话委托：把 <c>UIDropInteraction</c>
/// 的四个会话回调翻译成 <see cref="DragDrop"/> 的表面路由。
///
/// <para>
/// <b>坐标</b>：<c>session.LocationInView(root)</c> 直接给内容根视图的本地坐标 ——
/// 与 <c>DragDrop.RouteSurface</c> 要的"根视图本地坐标"同口径，不用换算。
/// </para>
///
/// <para>
/// <b>文本只在 Drop 时可读</b>：iOS 的数据要走 <c>LoadObjects</c> 异步加载（与 GTK3 的
/// GetData → DragDataReceived 同形状），Enter / Over 阶段只有坐标、text 为 null ——
/// 消费方按需判空。Drop 的派发发生在加载完成回调里，坐标提前带上。
/// </para>
/// </summary>
sealed class MxuiDropDelegate : UIDropInteractionDelegate
{
    IWindow _window;
    UView _root;
    long _dataDropVersion;
    internal void InvalidatePending() => _dataDropVersion++;

    public MxuiDropDelegate(IWindow window, UView root)
    {
        _window = window;
        _root = root;
    }

    /// <summary>Handler 复用 / 内容根被换掉时刷新引用（<c>MapContent</c> 重跑时调用）。</summary>
    public void Reset(IWindow window, UView root)
    {
        _dataDropVersion++;
        _window = window;
        _root = root;
    }

    // v1.1：文本 + 文件（file URL）。位图等其余格式仍等 v2 的 DragItem 抽象
    // 刻意**不**声明 public.item，
    // 那是所有类型的根，声明了就等于"什么都能接"，而本桥接不了位图。
    public override bool CanHandleSession(UIDropInteraction interaction, IUIDropSession session)
        => session.HasConformingItems(new[] { "public.text", "public.file-url", "public.url", "public.data" }.Concat(MxuiApplication.SharedApplication.DragDrop.GetDataFormats().Select(IOSClipboardPlatform.NativeFormat)).ToArray());

    public override void SessionDidEnter(UIDropInteraction interaction, IUIDropSession session)
        => RouteHover(DragPhase.Enter, session);

    public override UIDropProposal SessionDidUpdate(UIDropInteraction interaction, IUIDropSession session)
    {
        var effect = RouteHover(DragPhase.Over, session);
        // UIKit provides the payload only after drop. Cancel would suppress PerformDrop.
        return new UIDropProposal(effect == DragEffect.Move ? UIDropOperation.Move : UIDropOperation.Copy);
    }

    public override void SessionDidExit(UIDropInteraction interaction, IUIDropSession session)
        => RouteHover(DragPhase.Leave, session);

    public override void PerformDrop(UIDropInteraction interaction, IUIDropSession session)
    {
        var version = ++_dataDropVersion;
        var allowed = Allowed(session);
        // 坐标在会话存活时先取；载荷加载是异步的，Drop 的派发在回调里。
        var p = session.LocationInView(_root);

        // 文本与文件在 ObjC 里是两个不同的类（NSString / NSUrl），而
        // <c>UIDropSession.loadObjects(ofClass:)</c> <b>一次只收一个类</b> ——
        // Xamarin 绑定也只有单类重载（数组重载不存在，编译核实过）。所以各加载一次，
        // 两边都回来了再派发，且<b>只派发一次</b>。
        // 没有该类的条目时回调会收到空数组（loadObjects 的既定行为），所以计数不会漏减。
        var pending = 3;
        var owner = _window; var root = _root; var dispatcher = MxuiApplication.SharedApplication.Dispatcher;
        var transfer = DataTransferPackage.Empty;
        string? text = null;
        IReadOnlyList<DragFile>? files = null;
        void CompleteOne()
        {
            if (Interlocked.Decrement(ref pending) > 0) return;
            Publish();
            async void Publish()
            {
                try
                {
                    await dispatcher.InvokeAsync(() =>
                    {
                        if (version != _dataDropVersion || !ReferenceEquals(_window, owner) ||
                            !ReferenceEquals(_root, root) || root.Handle == IntPtr.Zero) return;
                        DragDrop.RouteSurface(DragPhase.Drop, owner, p.X, p.Y, text, files,
                            transfer.Contains(DataTransferPackage.Text) ? transfer : transfer.WithText(text),
                            ModifierKeys.None, allowed);
                    });
                }
                catch { /* Native drop callbacks must not propagate managed exceptions. */ }
                finally { if (files is not null) foreach (var file in files) file.ImportFile?.Dispose(); }
            }
        }

        var urlClass = new Class(typeof(NSUrl));
        // UIKit grants access to start provider requests only during PerformDrop.
        var promisedFiles = StartFilePromises(session.Items, urlClass);
        LoadRepresentations();
        async void LoadRepresentations()
        {
            try
            {
                var provider = session.Items.FirstOrDefault()?.ItemProvider;
                if (provider is null) return;
                foreach (var format in MxuiApplication.SharedApplication.DragDrop.GetDataFormats())
                {
                    var native = IOSClipboardPlatform.NativeFormat(format);
                    if (!provider.RegisteredTypeIdentifiers.Contains(native)) continue;
                    using var bytes = await provider.LoadDataRepresentationAsync(native);
                    if (bytes is not null) { if (bytes.Length > DataTransferPackage.MaximumBytes) return; transfer = transfer.WithBytes(format, bytes.ToArray()); }
                }
            }
            catch { transfer = DataTransferPackage.Empty; }
            finally { CompleteOne(); }
        }
        session.LoadObjects(new Class(typeof(NSString)), items =>
        {
            foreach (var item in items)
                if (item is NSString s) { text = s.ToString(); break; }
            CompleteOne();
        });

        session.LoadObjects(urlClass, items =>
        {
            List<DragFile>? list = null;
            try
            {
                foreach (var item in items)
                {
                    if (item is not NSUrl url) continue;
                    if (list?.Count == TransferUriList.MaximumItems) throw new FormatException("Too many native files.");
                    (list ??= new List<DragFile>()).Add(new DragFile(AppleFileImports.FromUrl(url)));
                }
            }
            catch { if (list is not null) foreach (var file in list) file.ImportFile?.Dispose(); list = null; }
            LoadPromises();
            async void LoadPromises()
            {
                try
                {
                    foreach (var file in await promisedFiles)
                        if (file is not null) (list ??= new List<DragFile>()).Add(new(file));
                    files = list;
                }
                catch { if (list is not null) foreach (var file in list) file.ImportFile?.Dispose(); }
                finally { CompleteOne(); }
            }
        });
    }

    private static async Task<ImportedFile?[]> StartFilePromises(UIDragItem[] items, Class urlClass)
    {
        if (items.Length > TransferUriList.MaximumItems)
            throw new FormatException("Too many native files.");

        var providers = items.Select(item => item.ItemProvider)
            .Where(provider => !provider.CanLoadObject(urlClass)).ToArray();
        var budget = new AppleFileImports.BatchBudget(256 * 1024 * 1024);
        var requests = providers.Select(provider => AppleFileImports.FromProviderAsync(provider, budget: budget)).ToArray();
        try
        {
            return await Task.WhenAll(requests);
        }
        catch
        {
            foreach (var request in requests)
                if (request.IsCompletedSuccessfully) request.Result?.Dispose();
            throw;
        }
    }

    static DragEffect Allowed(IUIDropSession session)
        => session.LocalDragSession is not null && session.AllowsMoveOperation
            ? DragEffect.Copy | DragEffect.Move : DragEffect.Copy;

    DragEffect RouteHover(DragPhase phase, IUIDropSession session)
    {
        var p = session.LocationInView(_root);
        return DragDrop.RouteSurface(phase, _window, p.X, p.Y, null, null, null, ModifierKeys.None, Allowed(session));
    }
}
