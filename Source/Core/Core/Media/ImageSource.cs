namespace MicroSugar.Mxui;

using System;

/// <summary>
/// 抽象图像源 —— 不在 Core 层引入 System.Drawing 或 WinUI 类型，
/// 让各 Bridge 各自把 <see cref="ImageSource"/> 转换为平台原生图像对象
/// （<c>System.Drawing.Image</c> / <c>Microsoft.UI.Xaml.Media.ImageSource</c> /
/// <c>Android.Graphics.Bitmap</c> / <c>CGImage</c> 等）。
///
/// <para>
/// <b>主要消费场景</b>：
/// <list type="bullet">
/// <item><see cref="IWindow.Icon"/> —— 窗口图标，由各桥的 <c>WindowHandler</c> 解码；</item>
/// <item><see cref="MicroSugar.Mxui.ITrayIcon.Icon"/> —— 托盘/菜单栏图标，
/// 由各桥的 <c>TrayIconHandler</c> 解码；</item>
/// <item><see cref="MicroSugar.Mxui.Media.ImageBrush.Source"/> —— 贴图填充，
/// 由各桥的 <c>PanelHandler</c> 解码。</item>
/// <item><see cref="MicroSugar.Mxui.DrawControls.IDrawingImageView.Source"/> —— 自绘图片控件，
/// 由应用或宿主提供的绘制来源加载器解码。</item>
/// </list>
/// 多处共用本类型，所以它的相等语义必须可靠（见下）。
/// </para>
///
/// <para>
/// <b>为什么必须有值语义（2026-09 补）</b>：
/// <see cref="MicroSugar.Mxui.Media.Brush"/> 的派生类契约要求
/// "平台映射拿新旧值是否相等做短路"，而
/// <see cref="MicroSugar.Mxui.Media.Brush.Equals(MicroSugar.Mxui.Media.Brush)"/>
/// 会直接比较本类型的两个实例。若这里退化成引用比较，则每次
/// <c>new ImageBrush(ImageSource.FromFile("a.png"))</c> 都会被判为"变了"，
/// 导致每趟布局都重写一次原生属性并<b>重新解码图像</b>。
/// </para>
///
/// <para>
/// <b>它同时是"自然尺寸缓存"的键</b>：
/// <see cref="MicroSugar.Mxui.Media.ImageProjection"/> 需要图像<b>解码后</b>的自然像素尺寸做基准，
/// 而解码很贵，各桥必然要缓存一份。缓存的键就是本类型 ——
/// 没有值语义，缓存永远命中不了。所以这条不是性能优化，是<b>结构性前提</b>。
/// </para>
///
/// <para>
/// <b>四种形态的相等规则刻意不同</b>：
/// <list type="bullet">
/// <item><b><see cref="Path"/></b> 与 <b><see cref="Asset"/></b> —— 都按<b>序数</b>比较字符串
/// （<see cref="StringComparer.Ordinal"/>）。不按大小写不敏感比较，是因为
/// Windows 的路径大小写不敏感而 Linux 敏感，猜任何一边都会让另一边的语义悄悄变形。
/// 保守取"逐字符相同才算同一个"。</item>
/// <item><b><see cref="Bytes"/></b> —— 按<b>内容</b>比较（长度不同即不等，否则逐字节比）。
/// 内容比较是 O(n)，所以哈希在构造时算好并缓存，不留给
/// <see cref="object.GetHashCode"/> 每次重算。</item>
/// <item><b><see cref="Stream"/></b> —— <b>只能按引用比较</b>。流是一次性的、带游标位置的，
/// 读一次就过去了；要在相等判断里做内容去重，就必须把它整段读进内存，
/// 那等于偷偷把 <c>Stream</c> 变成 <c>Bytes</c>（还改变了调用方拿回流时的位置）。
/// 所以从 <see cref="FromStream"/> 构造的实例<b>不做去重</b>：
/// 同一个文件打开两次得到两个流，二者被判为不相等，映射层会照常重设一次
/// —— 这是刻意的取舍，不是缺陷。</item>
/// </list>
/// </para>
/// </summary>
public sealed class ImageSource : IEquatable<ImageSource>
{
    /// <summary>
    /// 文件系统路径形态的来源。与 <see cref="Asset"/> / <see cref="Bytes"/> / <see cref="Stream"/> 互斥。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>要与"资源名"区分开</b>：本属性的含义<b>随平台变</b>（见下），而
    /// <see cref="Asset"/> 是平台无关的资源名。应用代码<b>优先用 <see cref="FromAsset"/></b> ——
    /// 它一次写、八个平台对；本属性留给"我确切知道自己在哪个平台、要一条平台特有的路径"的场合，
    /// 以及"用户从文件对话框选了一个文件"这类<b>本质就是文件系统路径</b>的场景。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 这个字符串在各平台上不是同一个意思</b>，而差别都是平台自身的物理约束、
    /// 不是本类型的取舍：
    /// <list type="bullet">
    /// <item><b>Wasm</b> —— "站点相对 URL 或 <c>http(s)</c> URL"。
    /// 浏览器里 <c>file://</c> 被同源策略挡住。</item>
    /// <item><b>Android</b> —— <b>相对名 = APK 的 <c>assets/</c> 内路径</b>
    /// （不含 <c>"assets/"</c> 前缀，那一层就是 <c>AssetManager</c> 的根）；
    /// <b>绝对名（<c>System.IO.Path.IsPathRooted</c>）= 文件系统路径</b>，
    /// 受存储权限约束、可能读不到。
    /// Android 上没有"可执行文件旁边的文件"这个说法 ——
    /// <c>AppContext.BaseDirectory</c> 指向的是 APK 内部目录，
    /// 桌面那套 <c>Path.Combine(BaseDirectory, "assets", …)</c> 在这里会<b>静默解不出来</b>。</item>
    /// <item><b>macOS / iOS（2026-09 补）</b> —— <b>相对名 = 包内资源</b>，
    /// <b>绝对名 = 文件系统路径</b>。两边的"包内"都由
    /// <c>NSBundle.MainBundle.ResourcePath</c> 给出（macOS 是 <c>Contents/Resources</c>，
    /// iOS 是 <c>.app</c> 包根），并且都会先问一次平台自己的命名资源查找
    /// （<c>NSImage.ImageNamed</c> / <c>UIImage.FromBundle</c>）再退回按 <c>ResourcePath</c> 拼接。
    /// <para>
    /// Apple 这两个平台<b>比 Android 更绕一层</b>：桌面平台惯用的
    /// <c>AppContext.BaseDirectory</c> 在 <c>.app</c> 包里既不是可执行文件所在目录、
    /// 也不是资源目录 —— 实测（<c>net10.0-macos</c>，SDK 26.5.10318）它指向
    /// <c>Contents/MonoBundle</c>，而 <c>BundleResource</c> 的落点是 <c>Contents/Resources</c>，
    /// 两者差一级。所以"可执行文件旁边"这套推导在包里必然拼出错误的路径，
    /// 资源位置只能问 <c>ResourcePath</c>。
    /// </para></item>
    /// <item><b>其余六个平台</b> —— 普通文件系统路径（给绝对路径最稳）。</item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>⚠️ Apple 两平台的"相对名"语义是 2026-09 才补齐的，属于破坏性变更</b>：
    /// 在那之前它们只有"文件系统路径"一种含义，相对路径会按<b>当前工作目录</b>解析。
    /// 现在相对名一律走包内资源 —— 需要 CWD 相对路径时请调用方自己
    /// <c>System.IO.Path.GetFullPath</c> 补全（<c>.app</c> 包里的 CWD 本来就不确定，
    /// 这条退路原先也不可靠）。之所以敢直接换掉而不是"两种都试"，
    /// 是因为换完之后的规则与 Android <b>一模一样</b>，而不是又多出一种语义。
    /// </para>
    /// <para>
    /// 注意 Wasm / Android / Apple 构成一组：<b>同一件事（相对名 vs 绝对名），
    /// 各平台给了各自的解释</b>，而且"相对名"这一档在它们那里指向三种不同的容器
    /// （站点根 / APK <c>assets/</c> / 包内资源）；"绝对名"则一律是文件系统路径。
    /// 所以"资源在哪"这件事<b>不该由各应用各推一遍</b> —— 那正是
    /// <see cref="FromAsset"/> 存在的理由：把"资源名"从这条<b>随平台变</b>的路径语义里
    /// 单独拿出来，交给各桥按自己的资源根解析。
    /// </para>
    /// </remarks>
    public string? Path { get; }

    /// <summary>
    /// 资源名形态的来源 —— <b>平台无关</b>的资源标识，由各桥按本平台的资源根解析。
    /// 与 <see cref="Path"/> / <see cref="Bytes"/> / <see cref="Stream"/> 互斥。
    /// 用 <see cref="FromAsset"/> 构造。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>它与 <see cref="Path"/> 的分工</b>：<see cref="Path"/> 是一个"含义由平台决定"的字符串
    /// （桌面是文件路径、Wasm 是 URL、Apple 与 Android 是包内/APK 内资源），
    /// 于是同一个逻辑资源在八个平台上要写四种不同的字符串 —— 这段知识以前只能落在每个应用自己身上，
    /// 而写错的表现是<b>静默不画</b>（GTK 上连警告都没有）。
    /// 本属性把"是哪个资源"与"这个平台去哪找它"拆开：应用只写资源名，
    /// 后半段由各桥按自己的物理约束完成。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 名字的契约：与工程文件里 <c>Link=</c> 的值<b>逐字一致</b>（含 <c>assets/</c> 这一层）。</b>
    /// 这样"工程声明"就是唯一真源 —— 改 <c>Link</c> 时只需改一处，不必回来同步代码。
    /// 按仓库约定，八个平台的工程都把它声明成 <c>Link="assets\&lt;file&gt;"</c>，所以典型取值是
    /// <c>"assets/image-demo.png"</c>。
    /// </para>
    ///
    /// <para>
    /// <b>各平台的资源根不一样，而这是物理约束、不是取舍</b>：
    /// <list type="bullet">
    /// <item><b>桌面 ×4</b>（WinForms / WinUI / GTK / GTK4）—— 资源根 = <b>可执行文件目录</b>
    /// （<c>AppContext.BaseDirectory</c>），因为工程用 <c>CopyToOutputDirectory</c> 把
    /// <c>assets/</c> 复制到了那里。用 <see cref="ToLocalFilePath"/> 取文件路径。</item>
    /// <item><b>Wasm</b> —— 资源根 = <b>站点根</b>，资源名<b>原样当站点相对 URL</b> 用。</item>
    /// <item><b>macOS / iOS</b> —— 资源根 = <b>包内资源目录</b>
    /// （<c>NSBundle.MainBundle.ResourcePath</c>；macOS 是 <c>Contents/Resources</c>，
    /// iOS 是 <c>.app</c> 包根），拼上去即可。⚠️ 这里<b>不能</b>用
    /// <see cref="ToLocalFilePath"/>：<c>.app</c> 包里的 <c>AppContext.BaseDirectory</c>
    /// 实测指向 <c>Contents/MonoBundle</c>，与资源目录差一级。</item>
    /// <item><b>Android</b> —— 资源根 = <b>APK 的 <c>assets/</c> 目录本身</b>，
    /// 而它同时是 <c>AssetManager</c> 的根。所以名字里的<b>第一段（<c>assets</c>）必须去掉</b> ——
    /// 这是八个平台里<b>唯一</b>一处不能直接拼的，也是本契约最容易写错的一处。
    /// 注意它<b>不是</b>"多了一层前缀"那种小差异：清单里带前缀、读的时候不带，
    /// 猜错的表现是"代码看着对、图就是不出现"。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="Path"/> 的"相对名"不重复吗</b>：Apple / Android / Wasm 上，
    /// <c>FromAsset("assets/a.png")</c> 确实与 <c>FromFile("assets/a.png")</c> 解析结果相同 ——
    /// 这<b>正是设计意图</b>：本形态是把那套"相对名 = 平台资源"的既有规则<b>收敛成一个有名字的概念</b>，
    /// 而不是又多一种语义。差别在桌面四平台上：那边相对 <see cref="Path"/> 会被当成
    /// <b>当前工作目录</b>相对路径（不可靠，见 <see cref="Path"/> 的说明），
    /// 而本形态一律按应用目录解析。所以应用侧应当优先写本形态。
    /// </para>
    /// </remarks>
    public string? Asset { get; }

    /// <summary>内存字节形态的来源（通常是 PNG/JPEG 的原始文件内容）。与另外三种互斥。
    /// 创建时保存独立快照，读取时返回副本，调用方不能改变本对象的相等/哈希语义。</summary>
    private readonly byte[]? _bytes;

    /// <summary>The stored data itself, without the copy <see cref="Bytes"/> makes. Never change it.</summary>
    internal byte[]? EncodedBytes => _bytes;

    /// <summary>Returns an independent snapshot so callers cannot mutate this source's value or hash.</summary>
    public byte[]? Bytes => _bytes is null ? null : (byte[])_bytes.Clone();

    /// <summary>Length of the encoded byte snapshot without copying it.</summary>
    public int? ByteLength => _bytes?.Length;

    /// <summary>
    /// 流形态的来源。与另两种互斥。
    /// <b>本形态不参与去重</b> —— 相等判断只比引用，理由见类型注释。
    /// </summary>
    public System.IO.Stream? Stream { get; }

    /// <summary>
    /// 构造时算好的哈希值。
    ///
    /// <para>
    /// <b>为什么提前算</b>：本类型构造后不可变（<see cref="Path"/> / <see cref="Asset"/> /
    /// <see cref="Bytes"/> / <see cref="Stream"/> 都只在私有构造函数里赋一次），哈希是纯函数，一次算好即可。
    /// 这同时避开了两种容易写错的替代方案 ——
    /// 延迟求值需要处理"并发首算"的可见性，用哨兵值表示"尚未计算"则会在哈希恰好为 0 时失效。
    /// </para>
    /// <para>
    /// <b>为什么 <see cref="Bytes"/> 必须缓存</b>：内容哈希是 O(n)，
    /// 而本类型会作为字典键参与"自然尺寸缓存"的查表，每次查表都重算一遍就是 O(n) 查找。
    /// </para>
    /// </summary>
    readonly int _hash;

    private ImageSource(string? path, string? asset, byte[]? bytes, System.IO.Stream? stream)
    {
        Path = path;
        Asset = asset;
        _bytes = bytes is null ? null : (byte[])bytes.Clone();
        Stream = stream;
        _hash = ComputeHash(path, asset, _bytes, stream);
    }

    /// <summary>用本地路径构造。路径不存在不会在此刻失败 —— 解码发生在各平台侧。</summary>
    public static ImageSource FromFile(string path) => new(path, null, null, null);

    /// <summary>
    /// 用<b>资源名</b>构造 —— <b>跨平台写法，应用代码应当优先用这个</b>。
    ///
    /// <para>
    /// 名字的契约见 <see cref="Asset"/>：与工程文件里 <c>Link=</c> 的值逐字一致
    /// （典型值 <c>"assets/image-demo.png"</c>；Android 上桥会去掉 <c>assets/</c> 那一段）。
    /// 资源名不存在不会在此刻失败 —— 解析与解码都发生在各桥侧，
    /// 与 <see cref="FromFile"/> 保持一致。
    /// </para>
    ///
    /// <para>
    /// <b>与 <c>FromFile("assets/a.png")</c> 的区别</b>：在 Apple / Android / Wasm 上两者等价
    /// （那边"相对名 = 平台资源"本来就是既有规则）；在桌面四平台上
    /// <see cref="Path"/> 的相对路径会被当成<b>当前工作目录</b>相对路径而解不出来，
    /// 本形态则一律按应用目录解析。要"一次写、八个平台对"，用这个。
    /// </para>
    /// </summary>
    public static ImageSource FromAsset(string assetName) => new(null, assetName, null, null);

    /// <summary>用内存字节构造并复制输入。字节内容是什么格式（PNG/JPEG/…）由各平台解码器自行识别。</summary>
    public static ImageSource FromBytes(byte[] bytes)
        => new(null, null, bytes ?? throw new ArgumentNullException(nameof(bytes)), null);

    /// <summary>
    /// 用流构造。<b>注意本形态不参与去重</b>（相等只看引用），
    /// 且各平台解码时通常会读到流末尾 —— 需要重复使用时请在调用方自行重置位置或改用
    /// <see cref="FromBytes"/>。
    /// </summary>
    public static ImageSource FromStream(System.IO.Stream stream) => new(null, null, null, stream);

    /// <summary>
    /// 把本来源收敛成<b>"资源根 = 可执行文件目录"的平台上的文件路径</b>；不适合时返回 <c>null</c>。
    ///
    /// <list type="bullet">
    /// <item><see cref="Path"/> —— <b>原样返回</b>。它本来就是文件系统路径。</item>
    /// <item><see cref="Asset"/> —— 按 <c>AppContext.BaseDirectory</c> 拼成绝对路径。</item>
    /// <item><see cref="Bytes"/> / <see cref="Stream"/> —— <c>null</c>（不是文件）。
    /// 需要落盘请用共享的 <c>ImageBytes.ToTempFile</c>。</item>
    /// </list>
    ///
    /// <para>
    /// <b>给谁用</b>（与 <see cref="MicroSugar.Mxui.Media.BrushExtensions.TryGetSolid"/> 同一种角色）：
    /// <b>资源根就是应用目录</b>的平台 —— 桌面四桥（WinForms / WinUI / GTK / GTK4）以及
    /// Linux 的 StatusNotifier 托盘。它们的工程用 <c>CopyToOutputDirectory</c> 把 <c>assets/</c>
    /// 复制到了可执行文件旁边，所以"应用目录 + 资源名"就是文件所在处。
    /// <b>本方法里的 <c>BaseDirectory</c> 是这条约定，不是平台检测</b> ——
    /// 调用方是在自己声明"我属于这一类平台"。几个<b>不属于</b>这一类、因此<b>不要</b>用它的场合：
    /// <list type="bullet">
    /// <item><b>macOS / iOS</b> —— 资源在 <c>.app</c> 包里，而包里的
    /// <c>AppContext.BaseDirectory</c> 实测指向 <c>Contents/MonoBundle</c>，
    /// 与资源目录 <c>Contents/Resources</c> 差一级，拼出来必然不存在。
    /// 请改用 <c>NSBundle.MainBundle.ResourcePath</c>。</item>
    /// <item><b>Android</b> —— 资源在 APK 的 <c>assets/</c> 里，只能经 <c>AssetManager</c> 读；
    /// <c>BaseDirectory</c> 指向 APK 内部目录，拼出来是个解析不了的路径。
    /// 而且资源名的第一段（<c>assets</c>）要去掉，因为那一层就是 <c>AssetManager</c> 的根。</item>
    /// <item><b>Wasm</b> —— 浏览器里没有文件系统。资源名直接当站点相对 URL 用。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么要 <c>GetFullPath</c> 而不是只 <c>Combine</c></b>：<c>BaseDirectory</c> 在
    /// 多数宿主上已经是绝对路径，但"已经是"不是契约；补全一次让结果确定，
    /// 也让返回值可以直接交给只吃绝对路径的原生 API（GTK 的 <c>file:///</c>、
    /// Win32 的图标加载）。这条补全是安全的、不会引入"不同机器画不同图"——
    /// 因为基准是<b>应用目录</b>而不是当前工作目录。
    /// </para>
    /// </summary>
    public string? ToLocalFilePath()
    {
        if (Path is { Length: > 0 } path) return path;

        if (Asset is { Length: > 0 } asset)
        {
            // 资源名用的是 '/' 分隔（与工程 Link 一致），而 Path.Combine 在 Windows 上
            // 只把 '\' 当分隔符 —— 不归一化的话 "assets/a.png" 会在 Windows 上被当成
            // 一个含斜杠的<b>文件名</b>。所以先换成平台分隔符。
            return System.IO.Path.GetFullPath(
                System.IO.Path.Combine(
                    AppContext.BaseDirectory,
                    asset.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        }

        return null;
    }

    /// <inheritdoc />
    public bool Equals(ImageSource? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        // 四种形态互斥：只有"两边落在同一形态"才可能相等。
        // 这里不写 "Path == other.Path" 之类的短路比较 —— 形态不同就是不等，
        // 而不是"某个字段恰好都为 null 所以相等"。
        // 尤其注意 Asset 与 Path：即使字符串一模一样，两者也<b>必须</b>判为不等 ——
        // 它们的语义不同（一个按平台资源根解析、一个按平台路径语义解析），
        // 混为一谈会让"某个平台恰好解到同一个结果"掩盖掉另一个平台上的差异。
        if (Path is not null)
        {
            return other.Path is not null
                && string.Equals(Path, other.Path, StringComparison.Ordinal);
        }

        if (Asset is not null)
        {
            return other.Asset is not null
                && string.Equals(Asset, other.Asset, StringComparison.Ordinal);
        }

        if (_bytes is not null)
        {
            return other._bytes is not null && BytesEqual(_bytes, other._bytes);
        }

        if (Stream is not null)
        {
            // 流只能按引用比较，见类型注释里的理由。
            return ReferenceEquals(Stream, other.Stream);
        }

        return false; // 理论上不可达：四个工厂各自都会给一个字段赋值。
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ImageSource source && Equals(source);

    /// <inheritdoc />
    public override int GetHashCode() => _hash;

    /// <summary>
    /// 值相等语义 —— 让 <c>ImageBrush.Equals</c> 里的 <c>a.Source == b.Source</c>
    /// 真的按值比较。没有这个重载，那个表达式会退化成引用比较，
    /// 而它读起来"像"在比值，是最容易被忽略的一处失效点。
    /// </summary>
    public static bool operator ==(ImageSource? left, ImageSource? right)
        => left is null ? right is null : left.Equals(right);

    /// <inheritdoc cref="operator ==" />
    public static bool operator !=(ImageSource? left, ImageSource? right) => !(left == right);

    /// <inheritdoc />
    public override string ToString()
    {
        if (Path is not null) return $"ImageSource(Path={Path})";
        if (Asset is not null) return $"ImageSource(Asset={Asset})";
        if (_bytes is not null) return $"ImageSource(Bytes={_bytes.Length}B)";
        if (Stream is not null) return $"ImageSource(Stream={Stream.GetType().Name})";
        return "ImageSource(Empty)";
    }

    static bool BytesEqual(byte[] left, byte[] right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left.Length != right.Length) return false;

        // 不用 Enumerable.SequenceEqual —— 它会分配枚举器，而这可能发生在
        // 每次布局的映射短路里。也不用 Span（netstandard2.0 的 BCL 里没有）。
        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i]) return false;
        }

        return true;
    }

    static int ComputeHash(string? path, string? asset, byte[]? bytes, System.IO.Stream? stream)
    {
        // 手写组合，与 Color / Rect / LinearGradientBrush 的写法一致
        //（System.HashCode 是 .NET Standard 2.1 才有的类型，Core 目标是 netstandard2.0）。
        unchecked
        {
            if (path is not null)
            {
                return (17 * 397) ^ StringComparer.Ordinal.GetHashCode(path);
            }

            if (asset is not null)
            {
                // 刻意与 path 用不同的盐。Asset 与 Path 即使<b>字符串完全相同</b>也判为不等
                //（见 Equals 里的理由），若这里同盐，这一对就会长期"哈希相同但不等" ——
                // 虽然合法，却会让字典退化成链表，而这恰恰是本类型要当缓存键的地方。
                return (18 * 397) ^ StringComparer.Ordinal.GetHashCode(asset);
            }

            if (bytes is not null)
            {
                int hash = bytes.Length;
                for (int i = 0; i < bytes.Length; i++) hash = (hash * 397) ^ bytes[i];
                return hash;
            }

            if (stream is not null)
            {
                // 与 Equals 的"按引用比较"对齐：引用哈希。
                // 若这里改用 stream.GetHashCode()，等于把哈希的正确性托付给
                // 某个派生 Stream 的实现 —— 而它完全可能重写成基于内容的哈希，
                // 于是"哈希相等但 Equals 为假"的比例失控（字典退化成链表）。
                return (17 * 397) ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(stream);
            }

            return 0;
        }
    }
}
