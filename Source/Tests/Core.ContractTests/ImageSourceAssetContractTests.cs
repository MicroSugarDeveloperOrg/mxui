using System;
using System.IO;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="ImageSource.Asset"/>（资源名形态）与
/// <see cref="ImageSource.ToLocalFilePath"/> 的<b>契约护栏</b>。
///
/// <para>
/// 资源名形态存在的唯一理由是"一次写、八个平台对"，而它是靠<b>两条约定</b>成立的：
/// 名字与工程 <c>Link=</c> 逐字一致，以及"资源根 = 可执行文件目录"的平台上
/// 用 <see cref="ImageSource.ToLocalFilePath"/> 取文件。两条都是"写错了不会抛、
/// 只会静默不画"的那种约定，所以在这里写死。
/// </para>
///
/// <para>
/// <b>为什么这些测试在桌面跑就有意义</b>：本文件锁的是 <b>Core 层语义</b> ——
/// 形态互斥、相等、哈希、以及"资源名 → 应用目录下的绝对路径"这条<b>约定</b>的实现。
/// 各平台是否真的在正确的资源根下找到了文件，是另一层的事：
/// 那由各桥自己的实现承担（Apple 走 <c>NSBundle.ResourcePath</c>、Android 走
/// <c>AssetManager</c>、Wasm 走站点 URL），本文件触及不到。
/// </para>
/// </summary>
[TestClass]
public class ImageSourceAssetContractTests
{
    // —— 1. 形态互斥 ——

    /// <summary>
    /// 资源名形态必须只填 <see cref="ImageSource.Asset"/> 一个槽，
    /// 另三个（<see cref="ImageSource.Path"/> / <see cref="ImageSource.Bytes"/> /
    /// <see cref="ImageSource.Stream"/>）都必须是 <c>null</c>。
    ///
    /// <para>
    /// 四种形态靠 <c>Equals</c> 里的<b>顺序判断 + 字段非空</b>来区分。
    /// 若哪天有人在 <c>FromAsset</c> 里顺手也填上 <c>Path</c>（"反正就差一个斜杠"），
    /// 相等语义会先从 <c>Path</c> 分支走出去，资源名形式的实例就再也认不出彼此 ——
    /// 症状是映射层的"值没变"短路失效，每趟布局重解一次图。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 资源名形态必须只填Asset一个槽()
    {
        var source = ImageSource.FromAsset("assets/a.png");

        Assert.AreEqual("assets/a.png", source.Asset, "Asset 必须原样保留资源名");
        Assert.IsNull(source.Path, "资源名形态不允许同时填 Path");
        Assert.IsNull(source.Bytes, "资源名形态不允许同时填 Bytes");
        Assert.IsNull(source.Stream, "资源名形态不允许同时填 Stream");
    }

    // —— 2. 值语义 ——

    /// <summary>
    /// 同名的两个实例必须相等、且哈希一致。
    ///
    /// <para>
    /// 与 <see cref="ImageSource.FromFile"/> 同一条理由：这是
    /// <c>ImageBrush</c> 的相等短路与各桥"自然尺寸缓存"能命中的<b>结构性前提</b>。
    /// 用户写 <c>Background = new ImageBrush(ImageSource.FromAsset("assets/a.png"))</c> 时，
    /// 每次布局都可能构造出<b>新的</b>实例。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 同名资源名必须相等且同哈希()
    {
        var a = ImageSource.FromAsset("assets/a.png");
        var b = ImageSource.FromAsset("assets/a.png");

        Assert.AreNotSame(a, b, "前提：这必须是两个不同的实例，否则测不到值语义");
        Assert.IsTrue(a.Equals(b), "同名的两个实例必须相等");
        Assert.IsTrue(b.Equals(a), "相等必须是对称的");
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode(), "相等对象的哈希必须一致（否则放进字典会找不到）");
        Assert.IsTrue(a == b, "== 必须走值比较而不是引用比较");
    }

    /// <summary>
    /// 资源名比较必须是<b>序数</b>的（区分大小写），与 <see cref="ImageSource.Path"/> 取同一条规则 ——
    /// 名字最终会落到某个平台的文件系统上，而大小写敏感性由那个文件系统决定，猜不得。
    /// </summary>
    [TestMethod]
    public void 资源名比较必须是序数的()
    {
        var lower = ImageSource.FromAsset("assets/a.png");
        var upper = ImageSource.FromAsset("Assets/A.PNG");

        Assert.IsFalse(lower.Equals(upper), "大小写不同必须判为不同的资源");
        Assert.IsFalse(ImageSource.FromAsset("assets/a.png").Equals(ImageSource.FromAsset("assets/a.PNG")),
            "只差扩展名大小写也必须判为不同");
    }

    /// <summary>
    /// <b>字符串完全相同的资源名与路径必须判为不等。</b>
    ///
    /// <para>
    /// 这是本文件里最容易被人"顺手优化掉"的一条：两个形态的字段都是
    /// <c>string</c>，看起来"字符串相等就是相等"。但它们的<b>语义不同</b> ——
    /// <see cref="ImageSource.Path"/> 是按平台路径语义解析的（桌面按当前工作目录、
    /// Apple 按包内资源），<see cref="ImageSource.Asset"/> 是按平台资源根解析的。
    /// 一旦混为一谈，就会出现"在 Apple 上恰好解到同一个文件，于是掩盖了桌面上解不出来"
    /// 这种<b>只在某个平台上复现</b>的差异。
    /// </para>
    ///
    /// <para>
    /// 同时它也是"哈希要用不同的盐"的依据：同名不同形态若同哈希，这一对会长期
    /// "哈希相同但不等"，让字典退化成链表。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 同名不同形态必须判为不等()
    {
        var asAsset = ImageSource.FromAsset("assets/a.png");
        var asPath = ImageSource.FromFile("assets/a.png");

        Assert.IsFalse(asAsset.Equals(asPath), "资源名与路径语义不同，即使字符串相同也不许相等");
        Assert.IsFalse(asPath.Equals(asAsset), "不等必须是对称的");
        Assert.IsFalse(asAsset == asPath, "== 也必须判为不等");
    }

    /// <summary>四种形态的 <c>ToString</c> 必须能区分开 —— 排查"图没画出来"时全靠它。</summary>
    [TestMethod]
    public void ToString必须能区分四种形态()
    {
        StringAssert.StartsWith(ImageSource.FromAsset("assets/a.png").ToString(), "ImageSource(Asset=",
            "资源名形态的 ToString 必须自报家门，否则排查时分不清是路径还是资源名");
        StringAssert.StartsWith(ImageSource.FromFile("assets/a.png").ToString(), "ImageSource(Path=");
        StringAssert.StartsWith(ImageSource.FromBytes(new byte[] { 1 }).ToString(), "ImageSource(Bytes=");
        StringAssert.StartsWith(
            ImageSource.FromStream(new MemoryStream(new byte[] { 1 })).ToString(), "ImageSource(Stream=");
    }

    // —— 3. ToLocalFilePath："资源根 = 可执行文件目录"的平台怎么取文件 ——

    /// <summary>
    /// <see cref="ImageSource.Path"/> 形态必须<b>原样</b>返回。
    ///
    /// <para>
    /// 不做补全是有意的：调用方给的路径可能本来就是绝对路径（最常见），
    /// 也可能是精心构造的相对路径。这里替它 <c>GetFullPath</c> 一次，
    /// 会让"相对当前工作目录"与"相对应用目录"两种意图悄悄合流 ——
    /// 而这两件事在桌面上恰好是同一个函数的不同基准，最难查。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 路径形态必须原样返回()
    {
        const string given = "relative/from/cwd.png";
        Assert.AreEqual(given, ImageSource.FromFile(given).ToLocalFilePath(),
            "Path 形态必须原样返回，不许补全成绝对路径");
    }

    /// <summary>
    /// <see cref="ImageSource.Asset"/> 形态必须解析成<b>应用目录</b>下的绝对路径。
    ///
    /// <para>
    /// 断言写成"与 <c>Path.Combine(BaseDirectory, "assets", "a.png")</c> 的完整路径相等"
    /// 而不是拼一个字符串字面量，是因为这样同时锁住了<b>分隔符归一化</b>：
    /// 资源名按约定用 <c>'/'</c>（与工程 <c>Link</c> 一致），
    /// 而 Windows 上 <c>Path.Combine</c> 只认 <c>'\'</c> —— 不归一化的话
    /// <c>"assets/a.png"</c> 会被当成一个<b>含斜杠的文件名</b>。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 资源名必须解析成应用目录下的绝对路径()
    {
        var resolved = ImageSource.FromAsset("assets/a.png").ToLocalFilePath();

        Assert.IsNotNull(resolved, "资源名形态必须能给出本地文件路径");
        Assert.IsTrue(Path.IsPathRooted(resolved!), "结果必须是绝对路径（原生 API 通常只吃绝对路径）");
        Assert.AreEqual(
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "assets", "a.png")),
            resolved,
            "必须是「应用目录 + 资源名」，且分隔符要归一化");
    }

    /// <summary>
    /// 内存态两形态必须返回 <c>null</c> —— 它们不是文件。
    ///
    /// <para>
    /// 返回 <c>null</c> 而不是"偷偷落个临时文件再给路径"：落盘那件事有它自己的规矩
    /// （寿命必须活过首帧，见共享的 <c>ImageBytes</c>），
    /// 在这里顺手做一次等于把那条硬约束藏进一个看不出副作用的属性调用里。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 内存态形态必须返回空()
    {
        Assert.IsNull(ImageSource.FromBytes(new byte[] { 1, 2, 3 }).ToLocalFilePath(),
            "字节形态不是文件，必须返回 null（要落盘请走 ImageBytes.ToTempFile）");
        Assert.IsNull(ImageSource.FromStream(new MemoryStream(new byte[] { 1 })).ToLocalFilePath(),
            "流形态不是文件，必须返回 null");
    }

    /// <summary>
    /// 与 <see cref="ImageSource.FromFile"/> 对照：路径形态即使指到资源，
    /// 也必须<b>保持原样</b>，不能因为"看起来像资源名"就被换算出应用目录下的路径。
    ///
    /// <para>
    /// 这条挡的是"把两种情况合并成一条分支"的简化冲动：桌面相对路径的基准是
    /// <b>当前工作目录</b>，资源名的基准是<b>应用目录</b>，两者不通用。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 路径形态不得被当成资源名重算()
    {
        var asPath = ImageSource.FromFile("assets/a.png").ToLocalFilePath();

        Assert.AreEqual("assets/a.png", asPath,
            "Path 形态即使长得像资源名也不许重算 —— 那会改变它原本的基准");
    }
}
