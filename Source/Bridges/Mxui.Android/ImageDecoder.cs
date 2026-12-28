using global::Android.Graphics;
using AContext = global::Android.Content.Context;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="ImageSource"/> → <c>Bitmap</c> 的解码出口，带<b>一格</b>自然尺寸缓存。
///
/// <para>
/// <b>为什么必须有缓存</b>：<c>ImageBrush</c> 的映射会在每次属性变更时重跑，
/// 而解码一张 PNG 是读文件 + 解压，比"重设一个原生属性"贵好几个数量级。
/// 缓存的键是 <see cref="ImageSource"/> —— 所以 <see cref="ImageSource"/> 的<b>值语义</b>
/// 是这里能命中的结构性前提，不是性能优化（见其类型注释）。
/// </para>
///
/// <para>
/// <b>为什么只有一格</b>：与 WinForms 的 <c>ImagePainter</c> 保持一致。
/// 实际用法是"一块区域长期贴同一张图"，一格足以命中循环里的重复访问；
/// 而多格就得引入淘汰策略（顺序？容量？），那份复杂度没有对应的收益。
/// 换图时重新解码是正确行为，不是代价。
/// </para>
///
/// <para>
/// <b>缓存放在 handler 上、而不是 <see cref="ImageDrawable"/> 上</b>：
/// <c>ImageDrawable</c> 是被 View 持有的短命对象，每次 <c>Background</c> 赋值就换代一次；
/// 把缓存放它身上等于"每换一次背景就重新解码一次"，缓存形同虚设。
/// </para>
///
/// <para>
/// <b>⚠️ 所有权：本类只借住 <c>Bitmap</c>，绝不回收它。</b>
/// <list type="bullet">
/// <item><see cref="Clear"/> 只断引用，<b>不调</b> <c>Bitmap.Recycle()</c>。
/// 同一个 <c>Bitmap</c> 同时被 <see cref="ImageDrawable"/> 引用（View 的背景），
/// 两边引用一多，回收时机就不可能与"最后一个引用消失"精确对齐 ——
/// 一旦错位就是 native 侧已回收、托管侧还在画（<c>DrawBitmap</c> 直接抛）。</item>
/// <item>不用显式回收也<b>不会泄漏</b>：Android 官方对 <c>recycle()</c> 的说明是
/// "通常不需要调用，没有引用之后 GC 会释放"（API 10 起像素数据就在 native heap，
/// 由 GC 的回调统一释放）。</item>
/// <item><b>这与 WinForms 侧刻意不同</b>：那边 <c>ImagePainter.Clear()</c> 里显式
/// <c>Dispose()</c> 位图，因为 GDI+ 的 <c>Bitmap</c> 是纯非托管句柄，不 Dispose 就是泄漏。
/// <b>两个平台各按自己的所有权模型来，不要互相照抄。</b></item>
/// </list>
/// </para>
///
/// <para>
/// <b>解码在 UI 线程同步做</b>：与 WinForms 侧一致。异步化会把"解码好了要重画"
/// 这件事变成一个跨线程的状态机，而收益只在"超大图 + 频繁换图"这个窄场景里 ——
/// 那属于将来的事，现在做是过早优化。
/// </para>
///
/// <para>
/// <b>命名遮蔽提醒</b>：必须写 <c>global::Android.*</c>。本文件在
/// <c>MicroSugar.Mxui.Android</c> 命名空间下，裸写 <c>Android.Content</c> 会被解析成
/// <c>MicroSugar.Mxui.Android.Content</c> 这个不存在的相对路径（与
/// <see cref="BrushDrawable"/> 里 <c>Rect</c> 被遮蔽是同一类问题）。
/// </para>
/// </summary>
internal sealed class ImageDecoder
{
    /// <summary>上次解码用的来源。与 <see cref="_bitmap"/> 同进同出。</summary>
    ImageSource? _key;

    /// <summary>上次解码的产物。<c>null</c> = 没解过，或上次解码失败。</summary>
    Bitmap? _bitmap;

    /// <summary>
    /// 取 <paramref name="source"/> 对应的 <c>Bitmap</c>；失败返回 <c>false</c> 且
    /// <paramref name="bitmap"/> 为 <c>null</c>，<b>不抛异常</b>
    /// （与 <c>IBackgroundSetter</c> 的"绝不抛"契约一致 —— 解码失败的常见原因是
    /// 路径写错或文件还没生成，那都是常态而非缺陷）。
    /// </summary>
    /// <param name="source">贴图来源。</param>
    /// <param name="context">
    /// 用于取 <c>AssetManager</c>（相对路径 = APK 的 assets）。
    /// 为 <c>null</c> 时相对路径解不出来 —— 那时只有绝对路径与内存态可用。
    /// </param>
    /// <param name="bitmap">解码结果；失败时为 <c>null</c>。</param>
    public bool TryGetBitmap(ImageSource source, AContext? context, out Bitmap? bitmap)
    {
        // 值语义短路：同一个来源且上次成功 → 直接给，不碰文件系统。
        // 注意比较用的是 Equals（ImageSource 已实现值语义），不是引用比较。
        if (_bitmap is not null && _key is not null && _key.Equals(source))
        {
            bitmap = _bitmap;
            return true;
        }

        _key = source;
        _bitmap = Decode(source, context);
        bitmap = _bitmap;
        return _bitmap is not null;
    }

    /// <summary>
    /// 放掉这一格缓存。<b>只断引用，不回收 <c>Bitmap</c></b> —— 理由见类型注释的所有权一节。
    /// </summary>
    public void Clear()
    {
        _key = null;
        _bitmap = null;
    }

    /// <summary>
    /// 三种来源形态收敛到"一个 <c>Bitmap</c>"。
    ///
    /// <para>
    /// <b>⚠️ 刻意不传 <c>BitmapFactory.Options</c></b>（这是本文件里唯一一处
    /// "少写代码反而更正确"的地方）：
    /// <c>inScaled</c> 默认是 <c>true</c>，但它<b>只在 <c>inDensity</c> 与
    /// <c>inTargetDensity</c> 都非 0 且不相等时才生效</b>；新建的 <c>Options</c> 两个都是 0，
    /// 所以传与不传对缩放都没有影响。而一旦我们显式传了 <c>Options</c> 又顺手填了那两个旋钮，
    /// Android 就会<b>按 density 把位图本身缩掉</b> —— 那与
    /// "图像像素 = 逻辑单位"（由 <c>ImageProjection</c> 保证）直接打架，
    /// 而且**不可逆**（位图已经被改小，后面再乘 density 也补不回来）。
    /// <b>不给旋钮，就没有拧错的机会。</b>
    /// </para>
    ///
    /// <para>
    /// <c>inPreferredConfig</c> 同理不必设：它的默认值就是 <c>ARGB_8888</c>，alpha 不丢。
    /// </para>
    ///
    /// <para>
    /// <b>为什么 <c>Stream</c> 形态要先读进 <c>byte[]</c></b>：与 WinForms 侧对齐。
    /// 流是一次性的、带游标位置，读一次就过去了；而解码失败/重试、或同一个流被两处消费时，
    /// "流已经被上次解读空"会表现为一个极难查的 <c>null</c>。
    /// 读一次成字节再解，把不确定性收在一处。
    /// 路径与字节两条形态则不额外复制（那两处的数据已经在内存/文件里）。
    /// </para>
    /// </summary>
    static Bitmap? Decode(ImageSource source, AContext? context)
    {
        try
        {
            if (source.Path is { Length: > 0 } path)
            {
                // 绝对路径 → 文件系统。受 Android 存储权限约束，读不到就返回 null 降级。
                if (System.IO.Path.IsPathRooted(path))
                    return BitmapFactory.DecodeFile(path);

                // 相对路径 → APK 的 assets。
                //
                // ⚠️ 传的是<b>不含</b> "assets/" 前缀的相对名：AssetManager 的根
                // 就已经是 APK 里的 assets/ 目录（本工程用
                // <AndroidAsset Link="assets\x.png" /> 打进 APK，Link 决定的是 APK 内的
                // 完整路径，所以清单里带前缀、而这里不带）。这条已用日志探针实测确认，
                // 见 App/平台约定记录 —— 猜错的症状是"代码看着对、图就是不出现"。
                //
                // 用 using 把流交还给 AssetManager：解码是同步读完的，之后不再需要它。
                if (context?.Assets is { } assets)
                {
                    // 名字刻意不与下面那个模式变量 stream 重合 —— 模式变量的作用域是
                    // "所在的那个块"（方法体），嵌套块里再叫 stream 会 CS0136。
                    using var assetStream = assets.Open(path);
                    return BitmapFactory.DecodeStream(assetStream);
                }

                return null;
            }

            // 资源名形态（ImageSource.Asset）。
            if (source.Asset is { Length: > 0 } asset) return DecodeAsset(asset, context);

            if (source.Bytes is { Length: > 0 } bytes)
                return BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);

            if (source.Stream is { CanRead: true } stream)
            {
                using var buffer = new System.IO.MemoryStream();
                stream.CopyTo(buffer);
                var data = buffer.ToArray();
                return BitmapFactory.DecodeByteArray(data, 0, data.Length);
            }

            return null;
        }
        catch
        {
            // 吞掉一切：解码器的异常类型跨版本不稳定（IllegalArgumentException /
            // OutOfMemoryError / 绑定层的转换异常），而调用方对每一种的反应都是同一个"降级不画"。
            // 逐个 catch 只会让这个 catch 在某个新版上漏掉一种。
            return null;
        }
    }

    /// <summary>
    /// 资源名 → <c>Bitmap</c>。
    ///
    /// <para>
    /// <b>⚠️ 本平台是八个平台里唯一"不能直接拼"的一处，也是最容易写错的一处。</b>
    /// 资源名的契约（见 <see cref="ImageSource.Asset"/>）是"与工程 <c>Link=</c> 逐字一致"，
    /// 所以典型值是 <c>"assets/image-demo.png"</c>；而 Android 上
    /// <c>AssetManager</c> 的根<b>就是</b> APK 里的 <c>assets/</c> 目录，
    /// 于是名字里的<b>第一段必须去掉</b>：清单里带前缀（<c>Link="assets\x.png"</c> 决定 APK 内完整路径），
    /// 读的时候不带。猜错的表现是<b>代码看着对、图就是不出现</b>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是"去掉第一段"而不是"去掉字面量 assets/"</b>：第一段在 Android 上
    /// <b>按定义就是</b>那个容器目录 —— 能被 <c>AssetManager</c> 读到的资源，
    /// 其 APK 内路径必然以它开头。写死字面量反而会在别人换容器名时静默错位。
    /// </para>
    ///
    /// <para>
    /// <b>反过来说：把资源声明在容器之外（例如 <c>Link="x.png"</c>）在 Android 上是无效的</b> ——
    /// 那样文件落在 APK 根目录，而 <c>AssetManager</c> 只认它自己那棵子树。
    /// 本方法对此无力，只能返回 <c>null</c> 降级不画；这是声明方式的问题，不是解析的问题。
    /// </para>
    /// </summary>
    static Bitmap? DecodeAsset(string asset, AContext? context)
    {
        // 没有 Context 就没有 AssetManager（见 TryGetBitmap 的参数说明）。
        if (context?.Assets is not { } assets) return null;

        int slash = asset.IndexOf('/');
        string name = slash >= 0 ? asset.Substring(slash + 1) : asset;
        if (name.Length == 0) return null;

        // using 把流交还给 AssetManager：解码是同步读完的，之后不再需要它。
        using var assetStream = assets.Open(name);
        return BitmapFactory.DecodeStream(assetStream);
    }
}
