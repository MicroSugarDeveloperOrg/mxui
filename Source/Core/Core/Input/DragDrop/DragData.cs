using System;
using System.Collections.Generic;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 拖拽会话携带的数据。v1 有进程内两个通道：
/// <see cref="Text"/>（跨入口通用）与 <see cref="Payload"/>（进程内对象引用）；
/// v1.1 增加 <see cref="Files"/>（文件载荷）。
///
/// <para>
/// ⚠️ <see cref="Files"/> 的形状是 <see cref="DragFile"/>（Name + Path? + 流工厂）而不是
/// 纯路径字符串：Wasm 的浏览器安全模型给不了路径（只有名字 + 流），纯路径模型从第一天
/// 就是瘸的。v2 的 <c>DragItem</c> 抽象会把它收编为 Kind=File 的投影。
/// </para>
///
/// <para>
/// <see cref="Payload"/> 是<b>进程内引用</b>：应用内拖拽（v1 主体）可以放任何对象；
/// 走 OS 级拖放时它<b>必然丢失</b>（跨进程没有对象身份），消费方不要依赖它跨应用存在。
/// </para>
/// </summary>
public sealed class DragData
{
    private DataTransferPackage _data = DataTransferPackage.Empty;
    /// <summary>Immutable alternative MIME representations; no process-local object serialization.</summary>
    public DataTransferPackage Data { get => _data; set => _data = value ?? throw new ArgumentNullException(nameof(value)); }
    /// <summary>纯文本通道。OS 级拖放的文本通道；空串与 <c>null</c> 等价（都视为未提供）。</summary>
    public string? Text { get => Data.GetText(); set => Data = Data.WithText(value); }

    /// <summary>进程内对象引用。应用内拖拽自由使用；OS 级拖放不携带。</summary>
    public object? Payload { get; set; }

    /// <summary>文件载荷。OS 级拖入的文件（资源管理器等）走这里；应用内拖拽也可以填
    /// （比如拖出一个"逻辑文件"）。桌面平台给带路径的项，Wasm 给只有名字+流的项。
    /// 空列表 = 未携带文件。v1.1 只做接收侧的 OS 级文件提取。</summary>
    public IReadOnlyList<DragFile> Files { get; set; } = Array.Empty<DragFile>();

    /// <summary>所有通道都没提供。<c>DragStarting</c> 里发现为真时引擎放弃起拖
    /// （拖着一个空会话没有意义，还吞掉了本次的点击）。</summary>
    public bool IsEmpty =>
        Data.Formats.All(format => format == DataTransferPackage.Text) && string.IsNullOrEmpty(Text) && Payload is null && Files.Count == 0;
}
