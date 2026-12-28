using Foundation;
using System.Runtime.Versioning;
using UIKit;
using UniformTypeIdentifiers;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的平台元素：<b>它不持有"那个选择器"，而是持有"用来造选择器的那份配置"</b>。
///
/// <para>
/// <b>为什么本桥的持有物与前几桥形不一样</b>（这需要解释，因为它看起来像"少了原生对象"）：
/// iOS 的 <c>UIDocumentPickerViewController</c> <b>把一个构造期输入变成了不可变的</b> ——
/// 过滤器只能从构造函数进去（<c>[实测]</c>：类型上<b>没有</b>可后设的过滤属性）。
/// 再加上 Save 形态<b>连承载对象都不是同一个构造入口</b>（导出模式要的是"要导出的那些 URL"，
/// 而那要到呈现时才知道），"建好一个对象、之后只写属性"这条常规路径在本平台<b>根本不成立</b>。
/// </para>
///
/// <para>
/// 于是本桥的形状是：<b>映射把配置写进这里，呈现时按当前配置现造一个选择器、用完就扔</b>。
/// 这里需要区分两类接口：
/// "iOS 的 <c>UIDocumentPickerViewController</c> 与 Android 的 <c>Intent</c> 更像
/// <b>每次呈现创建一个</b>"。
/// </para>
///
/// <para>
/// ★ <b>它顺带消掉了一整类缺陷</b>：WinForms / WinUI / Android 三桥都要处理
/// "Mode 换了对象、旧值留在旧对象上"这个半死状态（靠"换对象 + 重放全部配置键"补）。
/// 本桥<b>没有可持久的状态可残留</b>，所以那套重放机制在这里既不需要、也无从实现 ——
/// 属性映射只在属性变化时跑，而每次呈现都重新读一遍当前值。
/// </para>
///
/// <para>
/// ⚠️ <b>因此"设了没效果"的排查方式也不同</b>：本桥要看的是
/// "呈现时有没有读这个字段"，而不是"映射有没有写进原生对象"。
/// </para>
/// </summary>
public sealed class FileDialogPlatform : IDisposable
{
    private bool _disposed;

    /// <summary>
    /// 过滤器 → <c>UTType[]</c>（<b>构造期输入</b>）。
    /// 由 <c>FileDialogHandler.MapFilters</c> 写入，呈现时传给构造函数。
    ///
    /// <para>⚠️ 标 <c>[SupportedOSPlatform("ios14.0")]</c>：<c>UTType</c> 本身就是 iOS 14+ 的类型
    /// （理由见类注释里的版本门槛那一段）。于是<b>整个成员的读写都在 14+ 的语境里</b>，
    /// 而调用方（<c>MapFilters</c>）在入口就把版本判完了。</para>
    /// </summary>
    [SupportedOSPlatform("ios14.0")]
    public UTType[] ContentTypes { get; set; } = Array.Empty<UTType>();

    /// <summary>
    /// 打开文件时启用系统多选。选目录时先授权父目录，再勾选其中的直接子目录。
    /// </summary>
    public bool AllowsMultiple { get; set; }

    /// <summary>
    /// 起点目录 → <c>DirectoryUrl</c>（<b>可后设</b>）。<c>null</c> = 不干预。
    /// </summary>
    public NSUrl? DirectoryUrl { get; set; }

    /// <summary>
    /// 建议的文件名。<b>仅保存形态使用</b>：它是导出那个临时文件的名字。
    /// </summary>
    public string? SuggestedName { get; set; }

    /// <summary>
    /// 保存形态下那个临时源文件的路径（呈现时创建、完毕后删除）。
    /// 其余形态恒为 <c>null</c>。
    /// </summary>
    public string? TemporaryFilePath { get; private set; }
    private string? _temporaryDirectoryPath;

    /// <summary>
    /// 断言还没被释放。<c>DialogHandler</c> 在呈现前调一次 —— 断开之后再呈现应当安静地起不来，
    /// 而不是拿一个已经释放的持有物去建对象。
    /// </summary>
    public bool IsUsable => !_disposed;

    /// <summary>
    /// 按当前模式与配置造一个选择器。<b>调用方负责在用完之后释放它</b>。
    ///
    /// <list type="table">
    /// <item><term>Open</term><description><c>init(contentTypes:asCopy:)</c>，
    /// <c>asCopy:false</c> —— 用"原地访问 + security scope"这条路，
    /// 于是文件不被复制进沙盒（大文件不会被平白拷一份）。
    /// <c>ContentTypes</c> 为空时用 <c>UTType.Item</c>（"任何文件"）兜底，
    /// 那个构造函数<b>要求非空数组</b>。</description></item>
    /// <item><term>SelectFolder</term><description>同样是打开模式，但内容类型固定为
    /// <c>UTType.Folder</c> —— 这是 iOS 上"选一个目录"的官方表达方式
    /// （没有单独的 folder picker 类）。契约的过滤器在该形态下无落地位：
    /// 选的是目录，不是文件。</description></item>
    /// <item><term>Save</term><description><b>移动模式</b>：先按建议名在独立临时目录里建一个占位文件，
    /// 再把它的 URL 交给 <c>initForExportingURLs:asCopy:false</c>，
    /// 系统移动到所选位置，回调返回可写安全作用域 URL，供后续真实内容提交。
    /// ⚠️ 这一处与 <c>UIActivityViewController</c> 不同，
    /// （分享面板不回传落点，而"保存"的意义就在于落点）。
    /// </description></item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>本平台这一层有个版本门槛</b>：整个 <c>UniformTypeIdentifiers</c> 框架（<c>UTType</c> /
    /// <c>UTTypes</c>）是 <b>iOS 14+</b> 的 API，而本工程的 <c>SupportedOSPlatformVersion</c> 是
    /// <b>13.0</b>（<c>[实测]</c>：不判版本会吃一串 <c>CA1416</c>，而本桥的门禁是"0 警告 0 错误"）。
    /// 于是 iOS 13 上本桥<b>如实报告"这次呈现起不来"</b>（<see cref="CreatePicker"/> 交 <c>null</c>），
    /// <b>不去补一条只认 UTI 字符串的老路</b> —— 那要再维护一份"扩展名/MIME → UTI"的换算，
    /// 而且 iOS 13 早已不在支持窗口内。这一格与 WinForms 的 <c>ContentType</c> 恒 <c>null</c> 同一档：
    /// <b>如实少给能力，不假装。</b>
    /// </para>
    ///
    /// <para>造不出来（路径不可写 / iOS 13）时返回 <c>null</c>，由调用方按"这次呈现起不来"收场。</para>
    /// </summary>
    public UIDocumentPickerViewController? CreatePicker(FileDialogMode mode)
    {
        if (_disposed) return null;

        if (!OperatingSystem.IsIOSVersionAtLeast(14)) return null;

        try
        {
            var picker = mode switch
            {
                FileDialogMode.SelectFolder when AllowsMultiple => new ParentDirectoryPicker(),
                FileDialogMode.SelectFolder => CreateOpenPicker(new[] { UTTypes.Folder }),
                FileDialogMode.Save => CreateSavePicker(),
                _ => CreateOpenPicker(ResolveContentTypes()),
            };

            if (picker is null) return null;

            if (DirectoryUrl is { } directoryUrl)
                picker.DirectoryUrl = directoryUrl;

            if (mode == FileDialogMode.Open)
                picker.AllowsMultipleSelection = AllowsMultiple;

            return picker;
        }
        catch (Exception)
        {
            CleanUp();
            return null;
        }
    }

    /// <summary>
    /// 清掉保存形态留下的那点东西（幂等）。<b>必须在呈现结束后调用</b> ——
    /// 移动模式结束后清理本桥创建的临时源文件/空目录，不删除所选目标。
    /// </summary>
    public void CleanUp()
    {
        var temporary = TemporaryFilePath;
        var directory = _temporaryDirectoryPath;
        TemporaryFilePath = null;
        _temporaryDirectoryPath = null;

        if (temporary is null) return;

        try
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            if (directory is not null) Directory.Delete(directory); // 只删除自己创建的空目录，不递归。
        }
        catch (Exception)
        {
            // 删不掉不是错误：临时目录本来就会被系统回收。
        }
    }

    /// <summary>
    /// 断开持有物（幂等）。由 <c>PlatformView</c> 的释放动作调用。
    /// <b>没有原生对象要释放</b>（本类型从头到尾不持有选择器），只把配置丢掉。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        CleanUp();

        // ⚠️ 这一句要判版本：`ContentTypes` 的静态类型是 iOS 14+ 的 `UTType[]`
        // （见该属性的注释）。不判就是一条 CA1416，而本桥的门禁是"0 警告 0 错误"。
        // 判不过时"不清空"没有后果 —— iOS 13 上这个属性本来就没被写过。
        if (OperatingSystem.IsIOSVersionAtLeast(14)) ContentTypes = Array.Empty<UTType>();

        DirectoryUrl = null;
        SuggestedName = null;
    }

    /// <summary>
    /// 打开形态的选择器。两个形态（打开 / 选目录）只差"内容类型是什么"。
    ///
    /// <para>
    /// <c>asCopy:false</c> 是刻意的：<c>true</c> 会让系统把选中的文件<b>拷进应用的临时目录</b>，
    /// 那对"读一下内容"是多余的（一次几百 MB 的拷贝），也会让返回的 <c>Path</c>
    /// 指向一个应用自己造的副本而不是用户选的那个文件。
    /// 代价是必须走 security scope —— 那件事由 <see cref="PickedFile.OpenReadAsync"/> 负责
    /// （见 <c>SecurityScopedStream</c>）。
    /// </para>
    ///
    /// <para>⚠️ 标 <c>[SupportedOSPlatform("ios14.0")]</c>：本方法吃 <c>UTType[]</c>，
    /// 而那个类型属于 iOS 14+。版本判断由 <see cref="CreatePicker"/> 一处做完，这里不再重复。</para>
    /// </summary>
    [SupportedOSPlatform("ios14.0")]
    private static UIDocumentPickerViewController CreateOpenPicker(UTType[] contentTypes)
        => new(contentTypes, asCopy: false);

    /// <summary>
    /// Save：在独立临时目录中创建占位文件，交给系统移动模式（asCopy:false）。
    /// 选取成功返回可写 security-scoped URL；真实内容由 PickedFile.SaveAsync 后续提交。
    /// 系统选取时可能已经创建空目标，不承诺未提交时磁盘上没有文件。
    /// 导出副本（asCopy:true）的 URL 不授予访问权，不能充当后续写入目标。
    /// </summary>
    [SupportedOSPlatform("ios14.0")]
    private UIDocumentPickerViewController? CreateSavePicker()
    {
        var name = Path.GetFileName(SuggestedName);
        if (string.IsNullOrEmpty(name) || name == "." || name == "..") name = "Untitled";
        var directory = Path.Combine(Path.GetTempPath(), "mxui-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _temporaryDirectoryPath = directory;
        var path = Path.Combine(directory, name);
        TemporaryFilePath = path;
        using (File.Open(path, FileMode.CreateNew, FileAccess.Write)) { }

        // asCopy:false 移动框架的临时占位文件，返回可继续写入的 security-scoped URL。
        // asCopy:true 仅导出副本，其 URL 不授予访问权，不能用于 PickedFile.SaveAsync。
        using var temporaryUrl = NSUrl.FromFilename(path);
        return new UIDocumentPickerViewController(new[] { temporaryUrl }, asCopy: false);
    }

    /// <summary>
    /// 过滤器为空时的兜底内容类型。
    ///
    /// <para>
    /// 与 WinUI 桥那个 <c>"*"</c> 同因：<b>构造函数要求非空数组</b>，所以"不过滤"必须
    /// 落成一个具体的值，而 <c>UTTypes.Item</c>（<c>public.item</c>）正是 Apple 表达
    /// "任何文件"的方式 —— 不是凭空发明的过滤条件。
    /// </para>
    ///
    /// <para>⚠️ 常量在 <c>UTTypes</c> 而不是 <c>UTType</c> 上（<c>[实测]</c>：
    /// <c>UTType</c> 只有实例成员，<c>UTTypes</c> 有 140 个静态常量）。</para>
    /// </summary>
    [SupportedOSPlatform("ios14.0")]
    private UTType[] ResolveContentTypes()
        => ContentTypes.Length > 0 ? ContentTypes : new[] { UTTypes.Item };
}
