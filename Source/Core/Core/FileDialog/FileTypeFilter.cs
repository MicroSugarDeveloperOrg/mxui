using System.Collections;
using System.Collections.Generic;

namespace MicroSugar.Mxui;

/// <summary>
/// 一条文件类型过滤器，用<b>多个切面</b>同时表达三种原生语义。
///
/// <para>
/// <b>为什么是"多切面"而不是"统一成一套"</b>（这是本模块最核心的一处设计）：
/// 八平台的文件类型过滤<b>三分天下</b> ——
/// </para>
/// <list type="table">
/// <item>
///   <term>扩展名</term>
///   <description>WinForms / WinUI / GTK / Wasm：<c>.png</c>；
///   WinForms 还要自己拼成 <c>"图片|*.png;*.jpg"</c></description>
/// </item>
/// <item>
///   <term>MIME</term>
///   <description>Android / Wasm：<c>image/png</c>；Android 走 <c>Intent.ExtraMimeTypes</c></description>
/// </item>
/// <item>
///   <term>UTI</term>
///   <description>iOS / macOS：<c>public.png</c>；是个 <c>UTType</c> 对象</description>
/// </item>
/// </list>
///
/// <para>
/// 三套之间<b>没有无损互转</b>（一个 MIME 可能对应多个扩展名，一个 UTI 可能无扩展名），
/// 所以"统一成一套"必然丢信息。本框架的选择是
/// <b>暴露平台原生语义（不做最小公约数）</b>，
/// 各桥<b>消费自己能用的那些、静默忽略其余</b>，并且
/// <see cref="FromExtensions"/> 提供一个显式的、可选的归一化入口，
/// 让"要保真"和"要跨平台"两种用法都成立。
/// </para>
///
/// <para>
/// <b>三面皆空 = 不过滤</b>（等价于 <c>*</c>），见 <see cref="IsUnrestricted"/>。
/// </para>
///
/// <para>
/// <b>变更会自动通知平台</b>：三个切面集合与 <see cref="Name"/> 都被本类型接管，
/// 任何一次增删改都会转发到所属对话框的 Handler（<c>UpdateValue("Filters")</c>）。
/// 这与 <see cref="ViewChildrenCollection"/> 把"Parent 维护 + 平台通知 + 布局失效"
/// 绑在集合操作上是同一个目的：<b>不让调用方靠记忆去补副作用</b>。
/// 单独 <c>new</c> 出来、还没加进任何集合的过滤器不通知任何人（它还不属于任何对话框）。
/// </para>
/// </summary>
public sealed class FileTypeFilter
{
    private readonly FaceCollection _extensions;
    private readonly FaceCollection _mimeTypes;
    private readonly FaceCollection _contentTypes;
    private string _name = string.Empty;
    private FileTypeFilterCollection? _owner;

    /// <summary>建立一条空的过滤器（三面都空 = 不过滤）。</summary>
    public FileTypeFilter()
    {
        _extensions = new FaceCollection(OnFaceChanged);
        _mimeTypes = new FaceCollection(OnFaceChanged);
        _contentTypes = new FaceCollection(OnFaceChanged);
    }

    /// <summary>建立一条只有显示名的过滤器。</summary>
    public FileTypeFilter(string name) : this() => Name = name ?? string.Empty;

    /// <summary>
    /// 过滤器显示名（如 <c>"图片"</c>）。各平台的过滤条目都带显示名，
    /// 所以它是<b>唯一一个八平台都能消费的字段</b>。
    ///
    /// <para>
    /// ⚠️ 例外：WinUI 的 Open 侧（<c>FileOpenPicker.FileTypeFilter</c> 是
    /// <c>IList&lt;string&gt;</c>）<b>没有地方放显示名</b>，
    /// 该桥会如实忽略本字段；WinUI 的 Save 侧（<c>FileTypeChoices</c> 是字典，
    /// 键就是显示名）则正常使用。这是平台的形状差异，不是漏实现。
    /// </para>
    /// </summary>
    public string Name
    {
        get => _name;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_name, next, StringComparison.Ordinal)) return;
            _name = next;
            OnFaceChanged();
        }
    }

    /// <summary>扩展名切面，形如 <c>.png</c>（<b>带点</b>）。WinForms / WinUI / GTK / Wasm 消费。</summary>
    public IList<string> Extensions => _extensions;

    /// <summary>MIME 切面，形如 <c>image/png</c>。Android / GTK / Wasm 消费。</summary>
    public IList<string> MimeTypes => _mimeTypes;

    /// <summary>UTI 切面，形如 <c>public.png</c>。iOS / macOS 消费。</summary>
    public IList<string> ContentTypes => _contentTypes;

    /// <summary>
    /// 本过滤器的 <see cref="ContentTypes"/> 是否应当由 <b>扩展名现算</b>
    /// （即 <see cref="FromExtensions"/> 建立的，而不是调用方显式填的）。
    ///
    /// <para>
    /// <b>为什么需要这个位</b>：iOS / macOS 要 UTI 才能过滤，而
    /// "扩展名 → UTI"在 Apple 的绑定里有官方桥
    /// （<c>UTType.CreateFromExtension(...)</c>，iOS 与 macOS 都存在）。
    /// 但那是一个<b>运行期</b>调用，不能在 Core 里预先算成字符串 ——
    /// 本框架<b>刻意不维护 UTI 映射表</b>（它是一份会过期的平台知识，且 Apple 自己在演进）。
    /// 于是 Core 只能<b>声明意图</b>（"这两个切面我给了扩展名、UTI 请你自己推"），
    /// 由桥在 Apple 平台上调官方 API 现算。
    /// </para>
    ///
    /// <para>
    /// 由 <see cref="FromExtensions"/> 置为 <c>true</c>；直接 <c>new</c> 出来的过滤器和
    /// <see cref="FromContentTypes"/> 建立的都是 <c>false</c>。
    /// 桥的消费规则：<see cref="ContentTypes"/> 非空就用它；
    /// 为空且本属性为 <c>true</c> 且 <see cref="Extensions"/> 非空，才去现算。
    /// </para>
    /// </summary>
    public bool ContentTypesAreDerived { get; private set; }

    /// <summary>三面皆空 —— 本过滤器不施加任何限制。</summary>
    public bool IsUnrestricted =>
        _extensions.Count == 0 && _mimeTypes.Count == 0 && _contentTypes.Count == 0;

    /// <summary>
    /// 跨平台便捷入口：只写扩展名，<see cref="MimeTypes"/> 由 Core 查内置表派生，
    /// <see cref="ContentTypes"/> 交给 Apple 平台现算（见 <see cref="ContentTypesAreDerived"/>）。
    ///
    /// <para>
    /// <b>它是"助手"不是"强制"</b>：要保真的调用方直接
    /// <c>new FileTypeFilter { ... }</c> 自己填各切面，本方法不介入。
    /// 它存在的意义是让"跨平台少打字"和"平台原生保真"<b>同时可用</b>，
    /// 而不是把"三个切面都得填"的选择权推给用户后就不管了。
    /// </para>
    ///
    /// <example>
    /// <code>
    /// dialog.Filters.Add(FileTypeFilter.FromExtensions("图片", ".png", ".jpg"));
    /// </code>
    /// </example>
    /// </summary>
    /// <param name="name">显示名。</param>
    /// <param name="extensions">
    /// 扩展名，<b>带点</b>（<c>".png"</c>）与不带点（<c>"png"</c>）都接受，内部统一补成带点形式。
    /// </param>
    public static FileTypeFilter FromExtensions(string name, params string[] extensions)
    {
        var filter = new FileTypeFilter(name);
        filter.ContentTypesAreDerived = true;

        if (extensions is null) return filter;

        foreach (var extension in extensions)
        {
            var normalized = Normalize(extension);
            if (normalized.Length == 0) continue;

            // 扩展名去重按 OrdinalIgnoreCase 比：所有目标平台的文件扩展名都是大小写无关的，
            // ".png" 与 ".PNG" 一起收进来会直接漏进 WinForms 的过滤串和 Wasm 的 accept 属性。
            // 注意去重只发生在这条捷径里 —— 见 FaceCollection 关于"刻意不去重"的说明。
            if (!ContainsIgnoreCase(filter._extensions, normalized)) filter._extensions.Add(normalized);

            // 查不到就**不填** MIME，而不是填 application/octet-stream ——
            // 后者在 Android 的 ExtraMimeTypes 里是一道"只留二进制流"的过滤条件，
            // 猜错会把用户想选的文件藏起来，比不过滤更糟。
            if (TryGetMimeType(normalized, out var mime) && !filter._mimeTypes.Contains(mime))
                filter._mimeTypes.Add(mime);
        }

        return filter;
    }

    /// <summary>
    /// Apple 平台的便捷入口：只写 UTI。
    /// <see cref="Extensions"/> 与 <see cref="MimeTypes"/> 留空 ——
    /// <b>刻意不做反向派生</b>：UTI 到扩展名不是一对一（<c>public.image</c> 覆盖几十种格式），
    /// 猜出来的扩展名列表会把过滤范围缩窄成一个错误的集合。
    /// </summary>
    public static FileTypeFilter FromContentTypes(string name, params string[] contentTypes)
    {
        var filter = new FileTypeFilter(name);
        if (contentTypes is null) return filter;

        foreach (var contentType in contentTypes)
        {
            if (string.IsNullOrWhiteSpace(contentType)) continue;
            var trimmed = contentType.Trim();
            if (!filter._contentTypes.Contains(trimmed)) filter._contentTypes.Add(trimmed);
        }

        return filter;
    }

    internal FileTypeFilter Snapshot()
    {
        var copy = new FileTypeFilter(_name) { ContentTypesAreDerived = ContentTypesAreDerived };
        foreach (var extension in _extensions) copy.Extensions.Add(extension);
        foreach (var mime in _mimeTypes) copy.MimeTypes.Add(mime);
        foreach (var contentType in _contentTypes) copy.ContentTypes.Add(contentType);
        return copy;
    }

    /// <summary>归属到某个对话框集合后，任何变更都向它转发。</summary>
    internal void Attach(FileTypeFilterCollection? owner) => _owner = owner;

    private void OnFaceChanged() => _owner?.NotifyFilterChanged();

    private static string Normalize(string? extension)
    {
        // 这里刻意不用 string.IsNullOrWhiteSpace：netstandard2.0 的 BCL 引用程序集
        // 没有带可空性标注，编译器的流分析不会因此把 extension 收窄成非空
        // （表现为 CS8602，而本工程在 Debug 下把 nullable 警告升级成错误）。
        if (extension is null) return string.Empty;

        var trimmed = extension.Trim();
        if (trimmed.Length == 0) return string.Empty;

        return trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed : "." + trimmed;
    }

    private static bool ContainsIgnoreCase(IList<string> items, string value)
    {
        for (var i = 0; i < items.Count; i++)
            if (string.Equals(items[i], value, StringComparison.OrdinalIgnoreCase)) return true;

        return false;
    }

    internal static bool TryGetMimeType(string normalizedExtension, out string mimeType)
        => MimeTypesByExtension.TryGetValue(normalizedExtension, out mimeType!);

    /// <summary>
    /// 单个切面的字符串集合。它存在的唯一理由是<b>把变更转出去</b> ——
    /// 否则 <c>filter.Extensions.Add(".png")</c> 会是一个"用户改了、没报错、界面没变"的静默操作，
    /// 而本框架对这类噪音的态度是明确拒绝。
    ///
    /// <para>
    /// 刻意<b>不做去重</b>：<c>IList&lt;string&gt;</c> 的语义就是"你写什么就是什么"，
    /// 悄悄吃掉重复项会让"我明明加了两条"变得无法解释。
    /// 只由 <see cref="FromExtensions"/> / <see cref="FromContentTypes"/> 这两条捷径负责去重。
    /// </para>
    /// </summary>
    private sealed class FaceCollection : IList<string>
    {
        private readonly List<string> _inner = new();
        private readonly Action _onChanged;

        public FaceCollection(Action onChanged) => _onChanged = onChanged;

        public string this[int index]
        {
            get => _inner[index];
            set
            {
                if (string.Equals(_inner[index], value, StringComparison.Ordinal)) return;
                _inner[index] = value;
                _onChanged();
            }
        }

        public int Count => _inner.Count;
        public bool IsReadOnly => false;

        public void Add(string item) { _inner.Add(item); _onChanged(); }
        public void Clear()
        {
            if (_inner.Count == 0) return;
            _inner.Clear();
            _onChanged();
        }
        public bool Contains(string item) => _inner.Contains(item);
        public void CopyTo(string[] array, int arrayIndex) => _inner.CopyTo(array, arrayIndex);
        public IEnumerator<string> GetEnumerator() => _inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public int IndexOf(string item) => _inner.IndexOf(item);
        public void Insert(int index, string item) { _inner.Insert(index, item); _onChanged(); }
        public bool Remove(string item)
        {
            if (!_inner.Remove(item)) return false;
            _onChanged();
            return true;
        }
        public void RemoveAt(int index)
        {
            _inner.RemoveAt(index);
            _onChanged();
        }
    }

    /// <summary>
    /// 扩展名 → MIME 的内置表，<b>只服务 <see cref="FromExtensions"/> 这一条捷径</b>。
    ///
    /// <para>
    /// <b>它是一份不完整的表</b>，这是刻意的：查不到时 <see cref="FromExtensions"/> 只是<b>不填</b>
    /// MIME 切面，调用方若需要精确的 MIME 语义，直接自己填
    /// <see cref="MimeTypes"/> —— 那正是"多切面"存在的前提。
    /// 反过来说，这里<b>不该</b>追求齐全：MIME 类型是 IANA 的长期演进集合，
    /// 在框架里维护一份"全量"镜像只会得到一份必然过期的知识。
    /// </para>
    /// </summary>
    private static readonly Dictionary<string, string> MimeTypesByExtension =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // —— 图片 ——
            [".png"] = "image/png",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".gif"] = "image/gif",
            [".bmp"] = "image/bmp",
            [".webp"] = "image/webp",
            [".tif"] = "image/tiff",
            [".tiff"] = "image/tiff",
            [".svg"] = "image/svg+xml",
            [".ico"] = "image/x-icon",
            [".heic"] = "image/heic",
            [".avif"] = "image/avif",

            // —— 文档与数据 ——
            [".txt"] = "text/plain",
            [".md"] = "text/markdown",
            [".csv"] = "text/csv",
            [".html"] = "text/html",
            [".htm"] = "text/html",
            [".css"] = "text/css",
            [".js"] = "text/javascript",
            [".json"] = "application/json",
            [".xml"] = "application/xml",
            [".pdf"] = "application/pdf",
            [".rtf"] = "application/rtf",
            [".zip"] = "application/zip",
            [".gz"] = "application/gzip",
            [".tar"] = "application/x-tar",
            [".7z"] = "application/x-7z-compressed",
            [".rar"] = "application/vnd.rar",

            // —— Office（沿用 IANA 注册的厂商类型）——
            [".doc"] = "application/msword",
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".xls"] = "application/vnd.ms-excel",
            [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            [".ppt"] = "application/vnd.ms-powerpoint",
            [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",

            // —— 音视频 ——
            [".mp3"] = "audio/mpeg",
            [".wav"] = "audio/wav",
            [".flac"] = "audio/flac",
            [".ogg"] = "audio/ogg",
            [".m4a"] = "audio/mp4",
            [".aac"] = "audio/aac",
            [".mp4"] = "video/mp4",
            [".m4v"] = "video/mp4",
            [".mov"] = "video/quicktime",
            [".avi"] = "video/x-msvideo",
            [".mkv"] = "video/x-matroska",
            [".webm"] = "video/webm",
        };
}
