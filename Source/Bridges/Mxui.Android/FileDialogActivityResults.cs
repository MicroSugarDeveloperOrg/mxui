using System.Collections.Concurrent;
using Android.App;
using Android.Content;
using Uri = Android.Net.Uri;
// ⚠️ 这里**不能**写 `using NAndroid.App;`。`NAndroid` 是一个 **using 别名**
// （`Properties/_globalusing.cs` 里的 `global using NAndroid = Android;`），
// 而 C# 规定 **using 指令的名字解析不经过别名** —— 别名的名字查找只覆盖
// "用在哪里"，不包括 "using 指令里"。所以那种写法报的是
// `CS0246: 未能找到类型或命名空间名"NAndroid"`，一眼看不出真因。
// 正确姿势是直接写真实命名空间（编译单元级的 using 在**全局**命名空间里解析，
// 不会被本文件的 `namespace MicroSugar.Mxui.Android;` 截走），
// 要躲 `System.Uri` 就再加一条同名别名（别名优先于命名空间导入）。

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 文件对话框的 Activity 结果路由器。继承 MxuiActivity 时自动转发；
/// 其他 Activity 基类的宿主应在 OnActivityResult 中调用本入口。
/// 返回 true 只表示本桥消费了已登记请求，不应再交给业务结果处理。
/// 未转发时，文件选择结束后等待结果的任务不能完成。
/// </summary>
/// <remarks>
/// <para>
/// <b>请求码怎么分配</b>：在 <c>0x4E00</c>–<c>0x4EFF</c> 这 256 个值里轮转，
/// 且<b>只挑当前没被占用的</b>。轮转是因为请求码在 <c>startActivityForResult</c> 上
/// 只有低 16 位可靠；256 个并发文件对话框不是真实场景，所以撞满时如实交
/// "这次呈现起不来"（返回 <c>null</c>），而不是覆盖别人的等待位。
/// </para>
/// </remarks>
public static class FileDialogActivityResults
{
    /// <summary>本桥请求码的起点。<c>0x4D58</c> 已被托盘的通知权限请求占用，所以避开它。</summary>
    private const int BaseRequestCode = 0x4E00;

    private const int RequestCodeRange = 0x100;

    private static int _sequence;

    private sealed record Request(Activity Owner, TaskCompletionSource<FileDialogPickResult> Source);
    private static readonly ConcurrentDictionary<int, Request> Pending = new();

    /// <summary>
    /// 登记一次等待并给出要用的请求码。
    /// 返回 <c>false</c> 表示<b>256 个请求码全被占用</b>（不可能是真实场景），调用方按"起不来"收场。
    /// </summary>
    internal static bool TryRegister(Activity owner, out int requestCode, out Task<FileDialogPickResult> completion)
    {
        var source = new TaskCompletionSource<FileDialogPickResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new Request(owner, source);

        for (var attempt = 0; attempt < RequestCodeRange; attempt++)
        {
            var candidate = BaseRequestCode + (Interlocked.Increment(ref _sequence) & (RequestCodeRange - 1));
            if (!Pending.TryAdd(candidate, request)) continue;

            requestCode = candidate;
            completion = source.Task;
            return true;
        }

        requestCode = 0;
        completion = Task.FromResult(FileDialogPickResult.NotRegistered);
        return false;
    }

    /// <summary>
    /// 宿主 <c>OnActivityResult</c> 的转发口。
    /// 返回 <c>true</c> 表示这个请求码是本桥的（宿主应据此分流，不要再往下判）。
    /// </summary>
    public static bool OnActivityResult(int requestCode, Result resultCode, Intent? data)
        => OnActivityResult(null, requestCode, resultCode, data);

    internal static bool OnActivityResult(Activity? owner, int requestCode, Result resultCode, Intent? data)
    {
        if (!Pending.TryGetValue(requestCode, out var request) ||
            (owner is not null && !ReferenceEquals(owner, request.Owner)) ||
            !Pending.TryRemove(new KeyValuePair<int, Request>(requestCode, request)))
            return false;

        try { request.Source.TrySetResult(FileDialogPickResult.From(resultCode, data)); }
        catch (Exception error) { request.Source.TrySetException(error); }
        return true;
    }

    internal static void Abandon(int requestCode, Task<FileDialogPickResult> completion)
    {
        if (Pending.TryGetValue(requestCode, out var request) &&
            ReferenceEquals(request.Source.Task, completion) &&
            Pending.TryRemove(new KeyValuePair<int, Request>(requestCode, request)))
            request.Source.TrySetResult(FileDialogPickResult.NotRegistered);
    }

    /// <summary>
    /// 把结果里的 Uri 全部取出来（单选走 <c>Data</c>，多选走 <c>ClipData</c>，
    /// 两者<b>可能同时有且重复</b>，所以按字符串去重）。
    ///
    /// <para>只做"取出"，不做任何解释 —— 解释那一步需要知道模式，是 Handler 的事。</para>
    /// </summary>
    private static IReadOnlyList<Uri> CollectUris(Intent data)
    {
        var uris = new List<Uri>(1);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(Uri? uri)
        {
            if (uri is null) return;
            var key = uri.ToString();
            if (key is null || !seen.Add(key)) return;
            uris.Add(uri);
        }

        Add(data.Data);

        if (data.ClipData is { } clip)
        {
            for (var index = 0; index < clip.ItemCount; index++)
                Add(clip.GetItemAt(index)?.Uri);
        }

        return uris;
    }

    /// <summary>
    /// 一次 Activity 回传的结果，已归一成"成没成 + 拿到了哪些 Uri"。
    /// </summary>
    internal readonly struct FileDialogPickResult
    {
        private FileDialogPickResult(bool registered, bool succeeded, IReadOnlyList<Uri> uris, ActivityFlags grantFlags = 0)
        {
            Registered = registered;
            Succeeded = succeeded;
            Uris = uris;
            GrantFlags = grantFlags;
        }

        /// <summary>这个结果有没有对应的等待者。<c>false</c> 只可能出现在登记失败那条路上。</summary>
        public bool Registered { get; }

        /// <summary>用户有没有真的选。取消（<c>Result.Canceled</c>）也是"有答案"，只是答案是空。</summary>
        public bool Succeeded { get; }
        public ActivityFlags GrantFlags { get; }

        /// <summary>选中的 Uri（可能为空 —— 那就是取消）。</summary>
        public IReadOnlyList<Uri> Uris { get; }

        /// <summary>
        /// 由系统回传的原始结果构造。
        ///
        /// <para>
        /// ⚠️ <c>Result.Ok</c> 却带着 <c>null</c> 数据（理论上不该发生，但它是别的进程给的）
        /// 按"没选"处理，而不是当成"没拿到结果" —— 契约把这两档分得很开，
        /// 而"系统说成功了却没给东西"更接近"用户没选成"，报成"起不来"会把
        /// 一次可解释的收场变成一次故障。
        /// </para>
        /// </summary>
        public static FileDialogPickResult From(Result resultCode, Intent? data)
        {
            if (resultCode != Result.Ok || data is null)
                return new FileDialogPickResult(true, false, Array.Empty<Uri>());

            return new FileDialogPickResult(true, true, CollectUris(data), data.Flags);
        }

        /// <summary>登记失败（请求码撞满）时的占位结果 —— 它只会让调用方返回 <c>null</c>。</summary>
        public static FileDialogPickResult NotRegistered
            => new(false, false, Array.Empty<Uri>());
    }
}
