using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// drop 拖入文件的「JS 交回的 JSON → <see cref="DragFile"/>」翻译 —— <b>只碰 BCL 与 Core</b> 的那一半。
///
/// <para>
/// <b>为什么单独成一个类型</b>：与 <see cref="PickStatus"/> / <see cref="PendingJsCallbacks"/> 同一条理由 ——
/// 用它的地方（<c>WindowHandler</c> + <c>DomDragDropInterop</c>）满是 JS / DOM 类型，
/// 在开发机上跑不起来；而"这段 JSON 怎么翻"<b>恰恰是错了不报错</b>的那一类：
/// 读失败与空文件混起来、条目顺序乱掉、base64 解不开却不丢。
/// 抽成只碰 <see cref="string"/> 与 <see cref="DragFile"/> 的形状，就能在没有浏览器的机器上钉住，
/// 并被 <c>Wasm.ContractTests</c> <b>源码链接</b>进去（清单见该测试工程的 <c>Compile</c> 项）。
/// </para>
///
/// <para>
/// <b>形状</b>：<c>[{ "name": "a.png", "base64": "aGk=" }]</c>。
/// ⚠️ <c>base64</c> 的 <b><c>null</c> 与空串必须分开</b>：空串是"文件本来就是空的"（照收），
/// <c>null</c> 是读失败（整条丢掉）—— 混起来就会把空文件误判成故障，或把读失败伪装成空文件。
/// </para>
/// </summary>
internal static class DroppedFilesPayload
{
    /// <summary>
    /// 解析 JS 交回的文件 JSON。没有可用文件（空串 / <c>[]</c> / 全部条目不可用 / 文本损坏）时
    /// 返回 <c>null</c> —— 与"桥如实表示本次没带文件"同一件事（<c>RouteSurfaceDrop</c> 的
    /// <c>files</c> 参数本就是"没带就 null"）。
    /// </summary>
    internal static IReadOnlyList<DragFile>? Parse(string? json)
    {
        if (json is null || json.Length == 0) return null;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Array) return null;

            var files = new List<DragFile>();
            foreach (var entry in root.EnumerateArray())
            {
                var file = ReadEntry(entry);
                if (file is not null) files.Add(file);
            }
            return files.Count > 0 ? files : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;   // 状态串损坏：当作没有文件（不抛，与全局"绝不抛"一致）
        }
    }

    /// <summary>一条条目 → 一个文件；<b>拿不到内容的条目整条丢掉</b> —— <see cref="DragFile"/>
    /// 的约定是"构造出来的一定打得到内容"，给个名字却打不开流等于骗消费方。</summary>
    private static DragFile? ReadEntry(System.Text.Json.JsonElement entry)
    {
        if (entry.ValueKind != System.Text.Json.JsonValueKind.Object) return null;

        var name = entry.TryGetProperty("name", out var nameElement)
            && nameElement.ValueKind == System.Text.Json.JsonValueKind.String
                ? nameElement.GetString()
                : null;
        var base64 = entry.TryGetProperty("base64", out var dataElement)
            && dataElement.ValueKind == System.Text.Json.JsonValueKind.String
                ? dataElement.GetString()
                : null;
        // base64 为 null = 读失败；空串 = 空文件（仍要收）。
        if (string.IsNullOrEmpty(name) || base64 is null) return null;

        byte[] content;
        try { content = Convert.FromBase64String(base64); }
        catch (FormatException) { return null; }

        // 浏览器给不了路径 —— 内容已经在手上（drop 那一刻读进来的），给个只读内存流。
        return new DragFile(name, path: null, openRead: () => new MemoryStream(content, writable: false));
    }
}
