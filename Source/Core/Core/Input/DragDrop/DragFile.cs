using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 拖拽携带的一个文件（v1.1，形状 B）。
///
/// <para>
/// 各平台给"文件"的东西不一致：桌面桥给<b>真实路径</b>（CF_HDROP / text/uri-list /
/// StorageItems / NSURL），Wasm 的浏览器安全模型<b>给不了路径</b>（只有文件名 + 内容流），
/// Android 是 content:// URI 也走流。所以形状是 <see cref="Name"/> +
/// <see cref="Path"/>(可空) + <see cref="OpenRead"/>(流工厂)——桌面给路径、浏览器给流，
/// 消费方统一走 <see cref="OpenRead"/> 就跨平台成立。
/// </para>
///
/// <para>
/// ⚠️ <see cref="OpenRead"/> 是<b>同步</b>的：v1 的 Drop 事件是同步派发，v2 的
/// <c>DragItem.OpenReadAsync</c>才是正形——桌面文件已在本地，同步打开
/// 可接受；Wasm 在 Drop 时已把内容读进内存（见桥的实施记录）。
/// </para>
/// </summary>
public sealed class DragFile
{
    /// <summary>Native read grant, if provided. A FileImportBatch retains it beyond Drop.</summary>
    public ImportedFile? ImportFile { get; }
    public DragFile(ImportedFile file)
    { ImportFile = file ?? throw new ArgumentNullException(nameof(file)); Name = file.Name; Path = file.LocalPath; }
    public async Task<FileImportReadResult> OpenReadAsync(CancellationToken cancellationToken = default)
    {
        if (ImportFile is { } file) return await file.OpenReadAsync(cancellationToken: cancellationToken);
        if (!CanOpenRead) return new(FileImportStatus.Unsupported);
        using var legacy = new ImportedFile(Name, openReadAsync: token => HasPath ? Task.Run<Stream?>(() => OpenRead(), token) : Task.FromResult<Stream?>(OpenRead()));
        return await legacy.OpenReadAsync(cancellationToken: cancellationToken);
    }
    readonly Func<Stream>? _openRead;

    /// <param name="name">文件名（不含路径；Wasm/浏览器只有它）。</param>
    /// <param name="path">本地全路径。桌面桥给；Wasm/流来源给 <c>null</c>。</param>
    /// <param name="openRead">内容流工厂。给不了路径的来源（Wasm/虚拟文件）用它供内容。</param>
    public DragFile(string name, string? path = null, Func<Stream>? openRead = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Path = string.IsNullOrEmpty(path) ? null : path;
        _openRead = openRead;
    }

    /// <summary>文件名（不含路径）。</summary>
    public string Name { get; }

    /// <summary>本地全路径；拿不到路径的来源（Wasm / 纯流）为 <c>null</c>。</summary>
    public string? Path { get; }

    /// <summary>是否有本地路径（有则 <see cref="OpenRead"/> 直接开文件）。</summary>
    public bool HasPath => Path is not null;

    /// <summary>能否打开内容流（有路径或有流工厂）。</summary>
    public bool CanOpenRead => ImportFile is null && (Path is not null || _openRead is not null);
    /// <summary>Includes native-granted sources whose streams require asynchronous access.</summary>
    public bool CanOpenReadAsync => ImportFile?.HasReadAccess ?? CanOpenRead;

    /// <summary>打开内容流。调用方负责释放。</summary>
    /// <exception cref="InvalidOperationException">既无路径也无流工厂（不该出现——
    /// 桥只对拿得到内容的来源构造 <see cref="DragFile"/>）。</exception>
    public Stream OpenRead()
    {
        if (ImportFile is not null) throw new NotSupportedException("Native-granted imports require OpenReadAsync or FileImportService.");
        if (Path is not null) return File.OpenRead(Path);
        if (_openRead is not null)
        {
            var stream = _openRead();
            if (stream is not null) return stream;
        }
        throw new InvalidOperationException($"DragFile '{Name}' has no content source.");
    }

    /// <summary>诊断友好：文件名（+ 路径）。</summary>
    [SuppressMessage("Design", "CA1065", Justification = "调试便利")]
    public override string ToString() => Path is not null ? $"{Name} ({Path})" : Name;
}
