namespace SampleCore;

using MicroSugar.Mxui;

/// <summary>
/// 示例图片资源的定位。
///
/// <para>
/// <b>2026-09-19 起大大缩小了</b>：这里原来有一整套"八个平台各自的路径怎么拼"的分支，
/// 现在那部分已经搬进核心 —— 见 <see cref="ImageSource.Asset"/> 与
/// <c>ImageSource.FromAsset</c>。搬走的理由是那些内容是<b>框架知识</b>：
/// macOS 包里的 <c>AppContext.BaseDirectory</c> 指向 <c>Contents/MonoBundle</c>、
/// Android 的 <c>AssetManager</c> 根就是 <c>assets/</c> 那一层 ——
/// 这些来自平台自身与 SDK 的物理约束，不属于某个示例，
/// 却会被每个用图片的应用重新推一遍，而推错的表现是<b>静默不画</b>
///（macOS 上更狠：曾经启动即崩）。
/// </para>
///
/// <para>
/// <b>本文件仍然存在，是因为"资源怎么打进各平台工程"这件事还得逐工程声明</b>：
/// 图片放在 <c>Source/Samples/Sample/Assets/</c>，由各 <c>Sample.*.csproj</c> 各自声明
/// 复制目标 —— 桌面四平台复制到输出目录的 <c>assets/</c>，Wasm 复制到 <c>wwwroot/assets/</c>，
/// Android 用 <c>AndroidAsset</c> 打进 APK 的 <c>assets/</c>，
/// macOS / iOS 用 <c>BundleResource</c> 进 <c>.app</c> 包的资源目录。
/// 资源不会跟着 <c>ProjectReference</c> 自动流到各平台工程，所以那份声明省不掉，
/// 而下面两个方法就是"声明了什么名字"在代码侧的对应物。
/// </para>
///
/// <para>
/// <b>⚠️ 名字两侧必须一致</b>：<see cref="Image"/> 给的名字（含 <c>assets/</c> 前缀）
/// 与各工程 <c>Link=</c> 的值是<b>同一份契约的两半</b>（见 <see cref="ImageSource.Asset"/>）。
/// 改了 <c>Link</c> 就要改这里，反之亦然 —— 这就是为什么它仍然值得一个带注释的类，
/// 而不是被内联到调用点。
/// </para>
/// </summary>
internal static class SampleAssets
{
    /// <summary>
    /// 图片（含扩展名），如 <c>"image-demo.png"</c>。
    ///
    /// <para>
    /// 前缀 <c>assets/</c> 与工程 <c>Link="assets\image-demo.png"</c> 逐字对应；
    /// 各平台去哪找它、要不要丢掉这一层前缀，由各桥按自己的物理约束决定
    /// （Android 丢第一段，其余原样拼）—— 调用方不必也不该知道。
    /// </para>
    /// </summary>
    public static ImageSource Image(string fileName) => ImageSource.FromAsset("assets/" + fileName);

    /// <summary>
    /// 同一张图的<b>内存态</b>来源（<see cref="ImageSource.FromBytes"/>），从<b>嵌入资源</b>读。
    ///
    /// <para>
    /// <b>为什么走嵌入资源而不是文件</b>：内存态来源的验收要求"八个平台拿到同一份字节"，
    /// 而 <see cref="Image"/> 那条路做不到 —— 即使资源名已经统一，
    /// 各平台仍然是"从三种不同的容器里各读一份"（站点 / APK / .app 包），
    /// 只有嵌进程序集才真正绕开全部平台差异：这一行代码在八个平台上等价。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 嵌入资源缺失时返回<b>空字节</b>而不是退回 <see cref="Image"/>：
    /// 后者会让"资源没打进程序集"这种打包错误看起来一切正常（Row 7 照常出图），
    /// 而这里的目标恰恰是"内存态通路坏了要看得见"。空字节 = 不画，一眼可辨。
    /// </para>
    /// </summary>
    public static ImageSource ImageBytes(string fileName)
    {
        using var stream = typeof(SampleAssets).Assembly.GetManifestResourceStream(fileName);
        if (stream is null) return ImageSource.FromBytes(System.Array.Empty<byte>());

        using var buffer = new System.IO.MemoryStream();
        stream.CopyTo(buffer);
        return ImageSource.FromBytes(buffer.ToArray());
    }
}
