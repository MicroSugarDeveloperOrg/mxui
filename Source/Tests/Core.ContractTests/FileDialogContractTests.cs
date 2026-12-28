using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 文件对话框的 Core 契约：<c>IFileDialog</c> 的成员集合、默认值、
/// 过滤器集合的通知链路、以及「三条出路」的返回值语义。
///
/// <para>
/// <b>这里测的不是平台行为</b>（本机跑不出八个平台的对话框）：
/// <see cref="NoopFileDialogHandler"/>
/// 与 <see cref="RecordingPresenter"/> 都不碰任何原生对象。
/// 本文件能覆盖的是：契约的<b>形状</b>、默认值、Core 向外<b>发了什么通知</b>，
/// 以及"不支持的平台"这条分支确实返回中性值而不是抛。
/// </para>
/// </summary>
[TestClass]
public class FileDialogContractTests
{
    /// <summary>只记录"平台收到了哪些属性变更"，不实现呈现能力。</summary>
    sealed class NoopFileDialogHandler : IViewHandler
    {
        public List<string> UpdatedProperties { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => UpdatedProperties.Add(property);
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }

    /// <summary>实现了 <see cref="IFileDialogPresenter"/> 的 handler，用来走"平台支持"那一侧。</summary>
    sealed class RecordingPresenter : IViewHandler, IFileDialogPresenter
    {
        public int ShowCount { get; private set; }
        public IVirtualView? LastOwner { get; private set; }
        public bool OwnerWasPassed { get; private set; }
        public FileDialogResult? NextResult { get; set; }

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;

        public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
        {
            ShowCount++;
            OwnerWasPassed = true;
            LastOwner = owner;
            return Task.FromResult(NextResult);
        }
    }

    /// <summary>
    /// 从测试 Provider 拿一个 NoopHandler（它<b>不</b>实现呈现能力），
    /// 所以这条路径覆盖的是"平台不支持"那一侧。
    /// </summary>
    private static OpenFileDialog CreateDialog()
    {
        TestAppContext.EnsureInitialized();
        return new OpenFileDialog();
    }

    private static (OpenFileDialog Dialog, NoopFileDialogHandler Handler) CreateRecordingDialog()
    {
        TestAppContext.EnsureInitialized();
        var dialog = new OpenFileDialog();
        var handler = new NoopFileDialogHandler();
        handler.SetVirtualView(dialog);
        dialog.Handler = handler;
        return (dialog, handler);
    }

    // ============================================================
    // 一、契约的形状：成员集合被测试锁住
    // ============================================================

    /// <summary>
    /// 锁定 <see cref="IFileDialog"/> <b>自己声明</b>的成员集合。往契约上加成员是<b>破坏性变更</b>
    /// （八桥都要跟着补），所以让它先红一次，等于强制一次 review ——
    /// 这与 <c>ViewHandler.ViewMapper</c> 的键空间被锁住是同一个手法。
    ///
    /// <para>
    /// 注意 <c>Type.GetProperties</c> 在<b>接口</b>上只返回本接口声明的成员，
    /// <b>不含</b>继承自 <see cref="IVirtualView"/> 的 <c>Handler</c> / <c>Parent</c>
    /// （这是实测结论）—— 这正好是这里想要的粒度：
    /// 本测试锁的是"文件对话框自己新增了哪些面"，
    /// <see cref="IVirtualView"/> 那一层的变化由它自己的契约负责。
    /// </para>
    /// </summary>
    [TestMethod]
    public void IFileDialog自己声明的成员集合必须被锁住()
    {
        var expected = new[]
        {
            nameof(IFileDialog.Mode),
            nameof(IFileDialog.Title),
            nameof(IFileDialog.Filters),
            nameof(IFileDialog.AllowMultiple),
            nameof(IFileDialog.InitialDirectory),
            nameof(IFileDialog.SuggestedStartLocation),
            nameof(IFileDialog.SuggestedFileName),
            nameof(IFileDialog.ViewMode),
            nameof(IFileDialog.CommitButtonText),
        };

        var actual = typeof(IFileDialog)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            expected.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            actual,
            "IFileDialog 的成员集合变了。往契约加成员是破坏性变更（八桥都要补），" +
            "确认无误后再改这条测试的期望值。");
    }

    /// <summary>
    /// 锁定 <see cref="IFileDialogPresenter"/> 的成员集合 —— 它只有一个方法，
    /// 且<b>刻意没有 <c>CancellationToken</c></b>（八平台都取消不了，见类型注释）。
    /// 这条测试就是那个决定的守卫。
    /// </summary>
    [TestMethod]
    public void IFileDialogPresenter只暴露一个无取消令牌的ShowAsync()
    {
        var methods = typeof(IFileDialogPresenter)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance);

        Assert.AreEqual(1, methods.Length);

        var showAsync = methods[0];
        Assert.AreEqual(nameof(IFileDialogPresenter.ShowAsync), showAsync.Name);
        Assert.AreEqual(typeof(Task<FileDialogResult?>), showAsync.ReturnType);

        var parameters = showAsync.GetParameters();
        Assert.AreEqual(1, parameters.Length);
        Assert.AreEqual(typeof(IVirtualView), parameters[0].ParameterType);
        Assert.IsTrue(
            parameters[0].ParameterType.IsInterface,
            "owner 声明的必须是 IVirtualView（一个『代表平台宿主的虚拟视图』），不是某个具体宿主类型");
    }

    /// <summary>
    /// 锁定<b>定位</b>：文件对话框是"虚拟对象"档，<b>不是 <see cref="IView"/></b>。
    ///
    /// <para>
    /// 判据是"有没有内容 / 几何要布局"——对话框没有内容、不参与 Measure / Arrange。
    /// 若哪天有人让它继承 <see cref="IView"/>，它会凭空得到一整批
    /// <b>没有任何平台会去读</b>的成员，而那种"设了、没报错、没效果"正是本框架明确拒绝的噪音。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 文件对话框必须是虚拟对象而不是视图()
    {
        Assert.IsTrue(typeof(IVirtualView).IsAssignableFrom(typeof(IFileDialog)));
        Assert.IsFalse(typeof(IView).IsAssignableFrom(typeof(IFileDialog)));
        Assert.IsFalse(typeof(IView).IsAssignableFrom(typeof(OpenFileDialog)));
        Assert.IsTrue(typeof(IVirtualView).IsAssignableFrom(typeof(OpenFileDialog)));
    }

    // ============================================================
    // 二、默认值
    // ============================================================

    [TestMethod]
    public void 默认值必须与契约声明一致()
    {
        var dialog = CreateDialog();

        Assert.AreEqual(FileDialogMode.Open, dialog.Mode);
        Assert.IsNull(dialog.Title);
        Assert.AreEqual(0, dialog.Filters.Count);
        Assert.IsFalse(dialog.AllowMultiple);
        Assert.IsNull(dialog.InitialDirectory);
        Assert.AreEqual(FilePickerLocation.Unspecified, dialog.SuggestedStartLocation);
        Assert.IsNull(dialog.SuggestedFileName);
        Assert.AreEqual(FilePickerViewMode.List, dialog.ViewMode);
        Assert.IsNull(dialog.CommitButtonText);
    }

    [TestMethod]
    public void 配置属性变化必须通知平台()
    {
        var (dialog, handler) = CreateRecordingDialog();

        dialog.Mode = FileDialogMode.Save;
        dialog.Title = "另存为";
        dialog.AllowMultiple = true;
        dialog.InitialDirectory = "/tmp";
        dialog.SuggestedStartLocation = FilePickerLocation.Downloads;
        dialog.SuggestedFileName = "新文件.txt";
        dialog.ViewMode = FilePickerViewMode.Thumbnail;
        dialog.CommitButtonText = "走起";

        CollectionAssert.AreEqual(
            new[]
            {
                nameof(IFileDialog.Mode),
                nameof(IFileDialog.Title),
                nameof(IFileDialog.AllowMultiple),
                nameof(IFileDialog.InitialDirectory),
                nameof(IFileDialog.SuggestedStartLocation),
                nameof(IFileDialog.SuggestedFileName),
                nameof(IFileDialog.ViewMode),
                nameof(IFileDialog.CommitButtonText),
            },
            handler.UpdatedProperties);
    }

    /// <summary>
    /// 赋相同值不重复通知 —— 这一条由 <c>BindableObject.SetValue</c> 的相等比较负责，
    /// 但对话框上有八个属性都依赖它，值得钉住。
    /// </summary>
    [TestMethod]
    public void 赋相同值不得重复通知平台()
    {
        var (dialog, handler) = CreateRecordingDialog();

        dialog.Mode = FileDialogMode.Open;
        dialog.AllowMultiple = false;
        dialog.ViewMode = FilePickerViewMode.List;
        dialog.SuggestedStartLocation = FilePickerLocation.Unspecified;

        Assert.AreEqual(0, handler.UpdatedProperties.Count);
    }

    // ============================================================
    // 三、过滤器集合的通知链路（两条路）
    // ============================================================

    [TestMethod]
    public void 过滤器集合的增删改必须通知平台()
    {
        var (dialog, handler) = CreateRecordingDialog();
        var filter = FileTypeFilter.FromExtensions("图片", ".png");

        dialog.Filters.Add(filter);

        handler.UpdatedProperties.Clear();
        dialog.Filters.Insert(0, new FileTypeFilter("文本"));
        dialog.Filters[0] = new FileTypeFilter("替换");
        dialog.Filters.RemoveAt(0);
        dialog.Filters.Remove(filter);

        Assert.AreEqual(4, handler.UpdatedProperties.Count);
        Assert.IsTrue(handler.UpdatedProperties.All(p => p == nameof(IFileDialog.Filters)));
    }

    [TestMethod]
    public void 过滤器内部切面的变化也必须通知平台()
    {
        var (dialog, handler) = CreateRecordingDialog();
        var filter = FileTypeFilter.FromExtensions("图片", ".png");
        dialog.Filters.Add(filter);

        handler.UpdatedProperties.Clear();
        filter.Extensions.Add(".gif");
        filter.MimeTypes.Add("image/gif");
        filter.ContentTypes.Add("public.gif");

        Assert.AreEqual(3, handler.UpdatedProperties.Count);
        Assert.IsTrue(handler.UpdatedProperties.All(p => p == nameof(IFileDialog.Filters)));
    }

    [TestMethod]
    public void 修改过滤器显示名必须通知平台()
    {
        var (dialog, handler) = CreateRecordingDialog();
        var filter = FileTypeFilter.FromExtensions("图片", ".png");
        dialog.Filters.Add(filter);

        handler.UpdatedProperties.Clear();
        filter.Name = "图片（改名）";

        CollectionAssert.AreEqual(new[] { nameof(IFileDialog.Filters) }, handler.UpdatedProperties);
    }

    /// <summary>
    /// 从集合里摘掉的过滤器，其后续变更<b>不得</b>再刷新原对话框 ——
    /// 否则用户改一个已经不属于本对话框的对象会得到一次莫名其妙的平台写入。
    /// 与 <c>TrayIconContractTests</c> 里"移除菜单项后其变化不得再刷新原托盘"同构。
    /// </summary>
    [TestMethod]
    public void 移除过滤器后其变化不得再通知原对话框()
    {
        var (dialog, handler) = CreateRecordingDialog();
        var filter = FileTypeFilter.FromExtensions("图片", ".png");
        dialog.Filters.Add(filter);
        dialog.Filters.Remove(filter);

        handler.UpdatedProperties.Clear();
        filter.Extensions.Add(".gif");
        filter.Name = "改名";
        filter.MimeTypes.Add("image/gif");

        Assert.AreEqual(0, handler.UpdatedProperties.Count);
    }

    [TestMethod]
    public void 清空过滤器集合必须通知平台且撤销归属()
    {
        var (dialog, handler) = CreateRecordingDialog();
        var filter = FileTypeFilter.FromExtensions("图片", ".png");
        dialog.Filters.Add(filter);

        handler.UpdatedProperties.Clear();
        dialog.Filters.Clear();

        Assert.AreEqual(1, handler.UpdatedProperties.Count);
        Assert.AreEqual(0, dialog.Filters.Count);

        handler.UpdatedProperties.Clear();
        filter.Extensions.Add(".gif");
        Assert.AreEqual(0, handler.UpdatedProperties.Count, "清空后旧过滤器不应再通知");
    }

    [TestMethod]
    public void 空集合清空不得通知平台()
    {
        var (dialog, handler) = CreateRecordingDialog();

        dialog.Filters.Clear();

        Assert.AreEqual(0, handler.UpdatedProperties.Count);
    }

    [TestMethod]
    public void 过滤器集合不得接受空项()
    {
        var dialog = CreateDialog();

        Assert.ThrowsExactly<ArgumentNullException>(() => dialog.Filters.Add(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => dialog.Filters.Insert(0, null!));
    }

    // ============================================================
    // 四、多切面过滤器与两条捷径
    // ============================================================

    [TestMethod]
    public void FromExtensions必须补点并派生MIME()
    {
        var filter = FileTypeFilter.FromExtensions("图片", ".png", "jpg", "  .jpeg  ");

        CollectionAssert.AreEqual(new[] { ".png", ".jpg", ".jpeg" }, filter.Extensions.ToArray());
        CollectionAssert.AreEqual(
            new[] { "image/png", "image/jpeg" },
            filter.MimeTypes.ToArray(),
            "同一个 MIME 由多个扩展名派生时只应出现一次");

        Assert.IsTrue(filter.ContentTypesAreDerived);
        Assert.IsFalse(filter.IsUnrestricted);
    }

    /// <summary>
    /// 扩展名去重按大小写无关比 —— 否则 <c>.png</c> 与 <c>.PNG</c> 会一起漏进
    /// WinForms 的过滤串与 Wasm 的 <c>accept</c> 属性。
    /// </summary>
    [TestMethod]
    public void FromExtensions的扩展名去重必须大小写无关()
    {
        var filter = FileTypeFilter.FromExtensions("图片", ".png", "PNG", ".PNG", ".png");

        CollectionAssert.AreEqual(new[] { ".png" }, filter.Extensions.ToArray());
    }

    /// <summary>
    /// 查不到的扩展名<b>不填</b> MIME，而不是填 <c>application/octet-stream</c> ——
    /// 后者在 Android 的 <c>ExtraMimeTypes</c> 里是一道真实的过滤条件，
    /// 猜错会把用户想选的文件藏起来，比不过滤更糟。
    /// </summary>
    [TestMethod]
    public void FromExtensions遇到未知扩展名不得猜MIME()
    {
        var filter = FileTypeFilter.FromExtensions("私有格式", ".mxui-unknown");

        CollectionAssert.AreEqual(new[] { ".mxui-unknown" }, filter.Extensions.ToArray());
        Assert.AreEqual(0, filter.MimeTypes.Count);
    }

    [TestMethod]
    public void FromExtensions不得接受空扩展名()
    {
        var filter = FileTypeFilter.FromExtensions("空", "", "   ", null!);

        Assert.AreEqual(0, filter.Extensions.Count);
        Assert.IsTrue(filter.IsUnrestricted);
    }

    /// <summary>
    /// UTI 侧<b>刻意不做反向派生</b>：<c>public.image</c> 覆盖几十种格式，
    /// 猜出来的扩展名列表会把过滤范围缩窄成一个错误的集合。
    /// </summary>
    [TestMethod]
    public void FromContentTypes不得反推扩展名与MIME()
    {
        var filter = FileTypeFilter.FromContentTypes("图片", "public.png", " public.jpeg ");

        CollectionAssert.AreEqual(new[] { "public.png", "public.jpeg" }, filter.ContentTypes.ToArray());
        Assert.AreEqual(0, filter.Extensions.Count);
        Assert.AreEqual(0, filter.MimeTypes.Count);
        Assert.IsFalse(filter.ContentTypesAreDerived);
        Assert.IsFalse(filter.IsUnrestricted);
    }

    /// <summary>三面皆空 = 不过滤（等价于 <c>*</c>）。</summary>
    [TestMethod]
    public void 三面皆空的过滤器必须自报不过滤()
    {
        Assert.IsTrue(new FileTypeFilter().IsUnrestricted);
        Assert.IsTrue(new FileTypeFilter("只写了名字").IsUnrestricted);
        Assert.IsTrue(FileTypeFilter.FromExtensions("没有扩展名").IsUnrestricted);
    }

    /// <summary>
    /// 切面集合是纯 <c>IList&lt;string&gt;</c> 语义：<b>你写什么就是什么</b>。
    /// 悄悄吃掉重复项会让"我明明加了两条"变得无法解释 —— 去重只属于两条捷径。
    /// </summary>
    [TestMethod]
    public void 切面集合本身不得擅自去重()
    {
        var filter = new FileTypeFilter();
        filter.Extensions.Add(".png");
        filter.Extensions.Add(".png");

        Assert.AreEqual(2, filter.Extensions.Count);
    }

    // ============================================================
    // 五、三条出路：不支持 / 取消 / 选中
    // ============================================================

    /// <summary>
    /// 「平台不支持」这一侧：handler 没实现 <see cref="IFileDialogPresenter"/> 时，
    /// <see cref="OpenFileDialog.IsSupported"/> 为 <c>false</c>，
    /// <see cref="OpenFileDialog.ShowAsync"/> 返回 <c>null</c>（"没拿到结果"）且<b>绝不抛</b>。
    /// </summary>
    [TestMethod]
    public async Task 平台不支持时必须返回null而不是抛异常()
    {
        var dialog = CreateDialog();

        Assert.IsFalse(dialog.IsSupported);

        var result = await dialog.ShowAsync(null);

        Assert.IsNull(result);
    }

    [TestMethod]
    public async Task 平台支持时必须把owner原样交给presenter()
    {
        var dialog = CreateDialog();
        var presenter = new RecordingPresenter();
        presenter.SetVirtualView(dialog);
        dialog.Handler = presenter;

        Assert.IsTrue(dialog.IsSupported);

        var owner = new Window();
        await dialog.ShowAsync(owner);

        Assert.AreEqual(1, presenter.ShowCount);
        Assert.AreSame(owner, presenter.LastOwner);
    }

    [TestMethod]
    public async Task owner可以为null()
    {
        var dialog = CreateDialog();
        var presenter = new RecordingPresenter();
        presenter.SetVirtualView(dialog);
        dialog.Handler = presenter;

        await dialog.ShowAsync(null);

        Assert.AreEqual(1, presenter.ShowCount);
        Assert.IsNull(presenter.LastOwner);
    }

    /// <summary>
    /// 「用户取消」这一侧：返回<b>非 <c>null</c></b> 的结果、<c>Files</c> 为空。
    /// 这与"没拿到结果"是两个事实，使用方对它们的处理不同，所以不能并成一个值。
    /// </summary>
    [TestMethod]
    public async Task 用户取消必须返回空列表而不是null()
    {
        var dialog = CreateDialog();
        var presenter = new RecordingPresenter { NextResult = new FileDialogResult(Array.Empty<PickedFile>()) };
        presenter.SetVirtualView(dialog);
        dialog.Handler = presenter;

        var result = await dialog.ShowAsync(null);

        Assert.IsNotNull(result, "取消是一个正常的答案，不是「没拿到结果」");
        Assert.IsTrue(result!.IsCanceled);
        Assert.AreEqual(0, result.Files.Count);
    }

    [TestMethod]
    public async Task 用户选中时必须带回可用的PickedFile()
    {
        var dialog = CreateDialog();
        var picked = new PickedFile("/tmp/a.png", "a.png", 1234L, "image/png", () => Task.FromResult<Stream?>(new MemoryStream()));
        var presenter = new RecordingPresenter { NextResult = new FileDialogResult(new[] { picked }) };
        presenter.SetVirtualView(dialog);
        dialog.Handler = presenter;

        var result = await dialog.ShowAsync(null);

        Assert.IsNotNull(result);
        Assert.IsFalse(result!.IsCanceled);
        Assert.AreEqual(1, result.Files.Count);
        Assert.AreSame(picked, result.Files[0]);
    }

    [TestMethod]
    public void FileDialogResult不得接受空集合()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new FileDialogResult(null!));
    }

    // ============================================================
    // 六、PickedFile
    // ============================================================

    [TestMethod]
    public void PickedFile的Path可以为null但Name必须存在()
    {
        var file = new PickedFile(null, "a.png", null, null, () => Task.FromResult<Stream?>(null));

        Assert.IsNull(file.Path, "Wasm 恒为 null，Android 恒为 content:// 形式");
        Assert.AreEqual("a.png", file.Name);
    }

    [TestMethod]
    public void PickedFile不得接受空Name或空工厂()
    {
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new PickedFile("/tmp/a.png", null!, 1234L, "image/png", () => Task.FromResult<Stream?>(null)));
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new PickedFile("/tmp/a.png", "a.png", 1234L, "image/png", null!));
    }

    /// <summary>
    /// <c>OpenReadAsync</c> 可以<b>重复调用</b>，每次都必须返回一条<b>新流</b> ——
    /// 调用方读完第一遍后想再读一遍是合理需求。
    /// 这也是 Apple 平台 security-scoped 资源"每次调用各自 start/stop 配对"这条
    /// 约定的成立前提：若共用同一条流，第二次调用就没有"开始"这个动作可配对了。
    /// </summary>
    [TestMethod]
    public async Task PickedFile每次打开都必须给出新的流()
    {
        var opened = 0;
        var file = new PickedFile(null, "a.bin", 3L, "application/octet-stream", () =>
        {
            opened++;
            return Task.FromResult<Stream?>(new MemoryStream(new byte[] { 1, 2, 3 }));
        });

        using var first = await file.OpenReadAsync();
        using var second = await file.OpenReadAsync();

        Assert.AreEqual(2, opened);
        Assert.IsNotNull(first);
        Assert.IsNotNull(second);
        Assert.AreNotSame(first, second);
    }

    /// <summary>契约：绝不抛 —— 打不开时返回 <c>null</c>，返回的 <c>Task</c> 不得以异常收场。</summary>
    [TestMethod]
    public async Task PickedFile打不开时必须返回null()
    {
        var file = new PickedFile("/不存在/的文件", "a.png", null, null, () => Task.FromResult<Stream?>(null));

        var stream = await file.OpenReadAsync();

        Assert.IsNull(stream);
    }

    /// <summary>
    /// 锁定 <see cref="PickedFile"/> 的成员集合。它是<b>桥交给应用的唯一结果类型</b>，
    /// 加成员同样是破坏性变更（八桥都要跟着补），所以与 <see cref="IFileDialog"/> 用同一手法：
    /// 先红一次，强制一次 review。
    /// </summary>
    [TestMethod]
    public void PickedFile的成员集合必须被锁住()
    {
        var expectedProperties = new[]
        {
            nameof(PickedFile.Path),
            nameof(PickedFile.Name),
            nameof(PickedFile.Size),
            nameof(PickedFile.ContentType),
            nameof(PickedFile.CanSave),
            nameof(PickedFile.StorageAccess),
        };

        var actualProperties = typeof(PickedFile)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            expectedProperties.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            actualProperties,
            "PickedFile 的成员集合变了。它是桥交给应用的唯一结果类型，" +
            "新增结果成员需要审查所有桥的语义；可选 StorageAccess 和原子保存保留旧五参数构造和只读行为。");

        foreach (var property in typeof(PickedFile).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            Assert.IsFalse(property.CanWrite, $"PickedFile.{property.Name} must remain a read-only result snapshot.");

        // 方法面一并锁住。排除属性访问器（get_/set_ 的 IsSpecialName）——
        // 上面那条已经把属性锁了，这里只关心"有没有多出别的方法"。
        var actualMethods = typeof(PickedFile)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Select(method => method.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { nameof(PickedFile.OpenReadAsync), nameof(PickedFile.SaveAsync), nameof(PickedFile.SaveAtomicallyAsync) },
            actualMethods,
            "PickedFile 上多出了别的方法。方法面也是契约面，" +
            "确认无误后再改这条测试的期望值。");

        var legacy = new PickedFile(null, "read-only", null, null, () => Task.FromResult<Stream?>(null));
        Assert.IsNull(legacy.StorageAccess, "Legacy providers must not acquire storage capabilities implicitly.");
        Assert.IsFalse(legacy.CanSave);
        using var source = new MemoryStream(new byte[] { 1, 2, 3 });
        Assert.AreEqual(PickedFileSaveStatus.Unsupported, legacy.SaveAtomicallyAsync(source).GetAwaiter().GetResult().Status);
        Assert.AreEqual(0L, source.Position, "An unsupported atomic save must not consume the caller's stream.");
    }

    /// <summary>
    /// <see cref="PickedFile.Size"/> 与 <see cref="PickedFile.ContentType"/> <b>都可以缺失</b>
    /// （契约里 <c>null</c> 的含义是"这个值不可用"：选中目录 / Save 的新目标 /
    /// 平台给不出 / 连路径都没有）。桥必须把它们<b>原样</b>带出来，不能替调用方编一个值。
    ///
    /// <para>
    /// 最后那条"0 字节"的断言是这里最要紧的一条：<b>0 是一个答案，不是"缺失"</b>。
    /// 两个值在桥里是分开算的（例如 GTK 桥会先问 <c>FileInfo.HasAttribute</c>），
    /// 一旦有人把"不知道"实现成 <c>0</c>，这条会红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PickedFile的Size与ContentType可以缺失()
    {
        // Wasm 的处境：没有路径，这两个值自然也拿不到。
        var fromWasm = new PickedFile(null, "a.bin", null, null, () => Task.FromResult<Stream?>(null));
        Assert.IsNull(fromWasm.Size, "拿不到时必须是 null，不能是 0");
        Assert.IsNull(fromWasm.ContentType);

        // 真机路径：两个值都拿得到，且原样带出。
        var fromDisk = new PickedFile("/tmp/a.png", "a.png", 1234L, "image/png", () => Task.FromResult<Stream?>(null));
        Assert.AreEqual(1234L, fromDisk.Size);
        Assert.AreEqual("image/png", fromDisk.ContentType);

        // 0 字节 ≠ 缺失。
        var empty = new PickedFile("/tmp/empty.txt", "empty.txt", 0L, "text/plain", () => Task.FromResult<Stream?>(null));
        Assert.AreEqual(0L, empty.Size, "0 是一个答案（空文件），与「拿不到」必须分得开");
    }
}
