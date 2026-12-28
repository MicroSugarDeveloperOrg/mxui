using System.Text;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Wasm;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Wasm 桥「drop 拖入文件的 JSON → <see cref="DragFile"/>」的翻译（<see cref="DroppedFilesPayload"/>）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：这是 v1.1 文件载荷里<b>唯一一份在真浏览器之外完全跑不到</b>的逻辑 ——
/// 它的输入来自 <c>FileReader</c>，而 <c>FileReader</c> 只有浏览器里有。
/// 它同时又是<b>错了不报错</b>的那一类：
/// </para>
///
/// <list type="bullet">
/// <item>把<b>读失败</b>（<c>base64: null</c>）当成<b>空文件</b>（<c>base64: ""</c>）——
/// 应用会拿到一个"存在但打不开"或"打开了却是空的"文件，两个方向都是假话；</item>
/// <item>反过来把空文件当故障丢掉 —— 一个真的 0 字节文件就这样消失了；</item>
/// <item>base64 解不开时不肯丢，构造出一个 <c>OpenRead()</c> 会抛的 <see cref="DragFile"/> ——
/// 违反 <see cref="DragFile"/> 自己"构造出来的一定打得到内容"的约定；</item>
/// <item>顺序乱掉或条目被静默吞掉 —— 拖 3 个文件只到 2 个，没有任何异常。</item>
/// </list>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：<see cref="DroppedFilesPayload"/> 刻意只碰
/// <see cref="string"/> 与 Core 的 <see cref="DragFile"/>，<b>一个 JS / DOM 类型都不碰</b>，
/// 被本工程以源码链接的方式编译进来（见 csproj 的 <c>Compile</c> 项与其中的理由）。
/// JS 那一半（<c>readDroppedFiles</c>）由仓库外的 Node 探针验，两半合起来才是完整证据。
/// </para>
/// </summary>
[TestClass]
public class DroppedFilesPayloadTests
{
    static string B64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    static string Json(params string[] entries) => "[" + string.Join(",", entries) + "]";

    static string Entry(string name, string? base64)
        => $"{{\"name\":{System.Text.Json.JsonSerializer.Serialize(name)},\"base64\":"
           + (base64 is null ? "null" : System.Text.Json.JsonSerializer.Serialize(base64)) + "}";

    /// <summary>没有任何东西可翻时如实回 <c>null</c>（"本次没带文件"）。</summary>
    [TestMethod]
    public void 空输入与空数组都回null()
    {
        Assert.IsNull(DroppedFilesPayload.Parse(null), "null 输入");
        Assert.IsNull(DroppedFilesPayload.Parse(""), "空串（JS 未收到事件）");
        Assert.IsNull(DroppedFilesPayload.Parse("[]"), "空数组（没带文件）");
    }

    /// <summary>正常条目：名字、无路径（浏览器给不了）、内容可读。</summary>
    [TestMethod]
    public void 正常条目_名字与内容都对_且没有路径()
    {
        var files = DroppedFilesPayload.Parse(Json(Entry("a.txt", B64("hello"))));

        Assert.IsNotNull(files);
        Assert.AreEqual(1, files.Count);
        Assert.AreEqual("a.txt", files[0].Name);
        Assert.IsFalse(files[0].HasPath, "Wasm 给不了路径 —— Path 必须是 null，不能编一个");
        using var stream = files[0].OpenRead();
        using var reader = new StreamReader(stream);
        Assert.AreEqual("hello", reader.ReadToEnd());
    }

    /// <summary>⚠️ 这条是整个文件的重点：空文件必须活着到应用手里。</summary>
    [TestMethod]
    public void 空文件_base64空串_照收且内容长度为0()
    {
        var files = DroppedFilesPayload.Parse(Json(Entry("empty.txt", "")));

        Assert.IsNotNull(files, "空文件不是故障，不能被丢掉");
        Assert.AreEqual(1, files.Count);
        Assert.AreEqual("empty.txt", files[0].Name);
        Assert.IsTrue(files[0].CanOpenRead);
        using var stream = files[0].OpenRead();
        Assert.AreEqual(0L, stream.Length);
    }

    /// <summary>⚠️ 与上一条成对：读失败（<c>base64: null</c>）必须整条丢掉。</summary>
    [TestMethod]
    public void 读失败_base64为null_整条丢掉()
    {
        Assert.IsNull(DroppedFilesPayload.Parse(Json(Entry("bad.txt", null))),
            "既无路径又无内容 ⇒ 不该构造 DragFile（它的 OpenRead 会抛）");
    }

    /// <summary>一坏一好：坏的丢掉、好的留下，且<b>顺序不乱</b>。</summary>
    [TestMethod]
    public void 混合条目_只丢坏的_且保序()
    {
        var files = DroppedFilesPayload.Parse(
            Json(Entry("bad.txt", null), Entry("good.txt", B64("ok")), Entry("also.txt", B64("2"))));

        Assert.IsNotNull(files);
        CollectionAssert.AreEqual(new[] { "good.txt", "also.txt" },
            files.Select(f => f.Name).ToArray());
    }

    /// <summary>base64 解不开也必须丢，而不是构造一个 <c>OpenRead()</c> 会抛的对象。</summary>
    [TestMethod]
    public void base64非法_整条丢掉()
    {
        Assert.IsNull(DroppedFilesPayload.Parse(Json(Entry("broken.txt", "这不是 base64 !!"))));
    }

    /// <summary>名字缺失或为空：没有名字就不是一个能给的文件。</summary>
    [TestMethod]
    public void 名字缺失或空_整条丢掉()
    {
        Assert.IsNull(DroppedFilesPayload.Parse("[{\"base64\":\"aGk=\"}]"), "没有 name 键");
        Assert.IsNull(DroppedFilesPayload.Parse(Json(Entry("", B64("hi")))), "name 为空串");
    }

    /// <summary>条目不是对象（数组里混进标量）—— 跳过，不影响其余条目。</summary>
    [TestMethod]
    public void 条目不是对象_跳过其余照收()
    {
        var files = DroppedFilesPayload.Parse(
            "[\"垃圾\"," + Entry("only.txt", B64("1")) + ",42]");

        Assert.IsNotNull(files);
        Assert.AreEqual(1, files.Count);
        Assert.AreEqual("only.txt", files[0].Name);
    }

    /// <summary>顶层不是数组：不是本桥约定的形状，如实回 null。</summary>
    [TestMethod]
    public void 顶层不是数组_回null()
    {
        Assert.IsNull(DroppedFilesPayload.Parse("{\"name\":\"a\"}"));
        Assert.IsNull(DroppedFilesPayload.Parse("\"字符串\""));
    }

    /// <summary>JSON 损坏：当作没有文件，<b>不抛</b>（与全局"绝不抛"一致）。</summary>
    [TestMethod]
    public void JSON损坏_回null而不抛()
    {
        Assert.IsNull(DroppedFilesPayload.Parse("[{\"name\":"));
        Assert.IsNull(DroppedFilesPayload.Parse("这不是 JSON"));
    }

    /// <summary>中文文件名与内容走 UTF-8 字节，不能被当成乱码。</summary>
    [TestMethod]
    public void 中文名与中文内容_都正确()
    {
        var files = DroppedFilesPayload.Parse(Json(Entry("测试文档.txt", B64("内容"))));

        Assert.IsNotNull(files);
        Assert.AreEqual("测试文档.txt", files[0].Name);
        using var reader = new StreamReader(files[0].OpenRead());
        Assert.AreEqual("内容", reader.ReadToEnd());
    }

    /// <summary>多个文件全都要在，且逐个都能读（数量与顺序一起钉）。</summary>
    [TestMethod]
    public void 多个文件_数量与顺序都保留()
    {
        var files = DroppedFilesPayload.Parse(
            Json(Entry("1.txt", B64("a")), Entry("2.txt", B64("bb")), Entry("3.txt", B64("ccc"))));

        Assert.IsNotNull(files);
        CollectionAssert.AreEqual(new[] { "1.txt", "2.txt", "3.txt" },
            files.Select(f => f.Name).ToArray());
        var lengths = new List<long>();
        foreach (var file in files)
            using (var stream = file.OpenRead())
                lengths.Add(stream.Length);
        CollectionAssert.AreEqual(new long[] { 1, 2, 3 }, lengths);
    }

    /// <summary>内容流必须可重复打开（<c>Func&lt;Stream&gt;</c> 不是"一次性"）。</summary>
    [TestMethod]
    public void 内容流可以重复打开()
    {
        var files = DroppedFilesPayload.Parse(Json(Entry("a.txt", B64("hello"))));
        Assert.IsNotNull(files);

        using (var first = files[0].OpenRead())
        using (var reader = new StreamReader(first))
            Assert.AreEqual("hello", reader.ReadToEnd());
        using var second = files[0].OpenRead();
        using var secondReader = new StreamReader(second);
        Assert.AreEqual("hello", secondReader.ReadToEnd());
    }
}
