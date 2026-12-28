using System.Runtime.InteropServices;
using System.Text;
using GObject;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// Windows 后端外部拖入的格式桥（2026-09-30 实测定案）。
///
/// <para>
/// GTK4 的 Win32 后端把外来 OLE 剪贴板格式以「as-is」名字挂进 GdkDrop 的 formats ——
/// <c>CF_UNICODETEXT</c> → <c>application/x.windows.CF_UNICODETEXT</c>
/// （<c>GDK_DEBUG=dnd</c> 可见 "Maybe add as-is format"），从不映射成
/// <c>text/plain;charset=utf-8</c>。于是 <c>Gtk.DropTarget(G_TYPE_STRING)</c> 读数据时
/// 请求的 mime 与后端记录的 pair 做精确比对失败 →
/// "Failed to receive drop data: No compatible transfer format found"，外部拖入永远收不到。
/// </para>
///
/// <para>
/// 修法：为 as-is 名字注册自定义反序列化器（<see cref="Gdk.Functions.ContentRegisterDeserializer"/>）。
/// 注册之后，对应 GType 的 DropTarget 的 formats 并集会包含该名字 —— 匹配与读取都命中。
/// <b>文本与文件分属两个 GType</b>（String / StringArray，见 <c>WindowHandler</c> 的双
/// DropTarget 注释 —— gdkdnd 读 mime 循环 quirk 只让"请求清单里最后一个 mime"的匹配结果存活，
/// 单 GType 挂两个 as-is 格式时另一个必被拒，实测）。
/// </para>
///
/// <para>
/// ⚠️ 必须在 <c>Gtk.DropTarget</c> <b>构造之前</b>注册 —— formats 的 mime 并集发生在
/// 构造时刻。见 <c>WindowHandler</c> 的接线顺序。
/// </para>
/// </summary>
internal static class Win32DropFormats
{
    static bool _registered;

    internal static void EnsureRegistered()
    {
        if (_registered) return;
        _registered = true;

        // 平台版本门写成独立 if —— 三元假分支的类型引用照样触发 CA1416（铁律）。
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return;

        // 文本通道：CF_UNICODETEXT（UTF-16LE）→ G_TYPE_STRING。
        // 只用它做文本：外部文本源（WinForms/OLE）都会同时提供它；CF_TEXT 是 ANSI
        // （跟随系统代码页），.NET Core 下解码还得引入 CodePages 依赖，v1 不做。
        Gdk.Functions.ContentRegisterDeserializer("application/x.windows.CF_UNICODETEXT",
            GObject.Type.String, DeserializeUnicodeText);

        // 文件通道（v1.1）：CF_HDROP（DROPFILES 结构）→ G_TYPE_STRV（路径数组）。
        Gdk.Functions.ContentRegisterDeserializer("application/x.windows.CF_HDROP",
            GObject.Type.StringArray, DeserializeDropFiles);
    }

    // ————————————————— 文本通道 —————————————————

    static void DeserializeUnicodeText(Gdk.ContentDeserializer deserializer)
        => DeserializeText(deserializer, Encoding.Unicode);

    static void DeserializeText(Gdk.ContentDeserializer deserializer, Encoding encoding)
    {
        try
        {
            var text = Decode(ReadAll(deserializer), encoding);
            // ⚠️ 不能走 GirCore 的 deserializer.GetValue().SetString —— 它包出来的是值拷贝，
            // 写进去 GTK 读不到（实测 Drop 时拿到空值）。必须原生写穿。
            var utf8 = Marshal.StringToCoTaskMemUTF8(text);
            try { g_value_set_string(GetDeserializerValue(deserializer), utf8); }
            finally { Marshal.FreeCoTaskMem(utf8); }
            deserializer.ReturnSuccess();
        }
        catch
        {
            // 读不出来（格式不符等）比整个拖放失败更糟 —— 空文本落地，不让 Drop 挂掉。
            var empty = Marshal.StringToCoTaskMemUTF8(string.Empty);
            try { g_value_set_string(GetDeserializerValue(deserializer), empty); }
            finally { Marshal.FreeCoTaskMem(empty); }
            deserializer.ReturnSuccess();
        }
    }

    internal static string Decode(byte[] raw, Encoding encoding)
    {
        if (raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE)
            raw = raw[2..];   // UTF-16 LE BOM
        return encoding.GetString(raw).TrimEnd('\0');
    }

    // ————————————————— 文件通道（v1.1） —————————————————

    static void DeserializeDropFiles(Gdk.ContentDeserializer deserializer)
    {
        string[] paths;
        try
        {
            paths = ParseDropFilesPaths(ReadAll(deserializer));
        }
        catch
        {
            paths = Array.Empty<string>();
        }
        SetValueStrv(deserializer, paths);
        deserializer.ReturnSuccess();
    }

    /// <summary>解析 OLE <c>CF_HDROP</c> 的 HGLOBAL 为本地路径数组：头部 20 字节 DROPFILES
    /// （pFiles 偏移 + POINT + fWide），其后是 NUL 结尾的路径串（fWide=1 宽字符）。</summary>
    internal static string[] ParseDropFilesPaths(byte[] raw)
    {
        if (raw.Length < 20) return Array.Empty<string>();
        var listOffset = BitConverter.ToInt32(raw, 0);
        var wide = BitConverter.ToInt32(raw, 16) != 0;
        if (listOffset < 20 || listOffset >= raw.Length) return Array.Empty<string>();

        string body = wide
            ? Encoding.Unicode.GetString(raw, listOffset, raw.Length - listOffset)
            : Encoding.Default.GetString(raw, listOffset, raw.Length - listOffset);

        // 每个路径 NUL 结尾，列表以额外一个 N0 收尾。
        return body.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>把路径数组写成 G_TYPE_STRV 值。内存全部用 glib 分配器（g_malloc/g_strdup），
    /// <c>g_value_take_boxed</c> 之后所有权归 GTK（g_free 才不会踩堆）。</summary>
    static void SetValueStrv(Gdk.ContentDeserializer deserializer, string[] paths)
    {
        var strv = g_malloc0((nuint)((paths.Length + 1) * IntPtr.Size));
        for (var i = 0; i < paths.Length; i++)
        {
            var utf8 = Marshal.StringToCoTaskMemUTF8(paths[i]);
            try { Marshal.WriteIntPtr(strv, i * IntPtr.Size, g_strdup(utf8)); }
            finally { Marshal.FreeCoTaskMem(utf8); }
        }
        g_value_take_boxed(GetDeserializerValue(deserializer), strv);
    }

    // ————————————————— 共用 —————————————————

    static byte[] ReadAll(Gdk.ContentDeserializer deserializer)
    {
        var stream = deserializer.GetInputStream();
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        while (true)
        {
            stream.ReadAll(chunk, out nuint read, null);
            if (read == 0) break;
            buffer.Write(chunk, 0, (int)read);
            if (read < (nuint)chunk.Length) break;   // EOF
        }
        return buffer.ToArray();
    }

    // —— 原生写穿通道（GirCore 的 Value 包装是拷贝语义，写不回 GTK 的原值）——

    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_content_deserializer_get_value")]
    static extern IntPtr gdk_content_deserializer_get_value(IntPtr deserializer);

    static IntPtr GetDeserializerValue(Gdk.ContentDeserializer deserializer)
        => gdk_content_deserializer_get_value(deserializer.Handle.DangerousGetHandle());

    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_value_set_string")]
    static extern void g_value_set_string(IntPtr value, IntPtr text);

    [DllImport("libglib-2.0-0.dll", EntryPoint = "g_malloc0")]
    static extern IntPtr g_malloc0(nuint size);

    [DllImport("libglib-2.0-0.dll", EntryPoint = "g_strdup")]
    static extern IntPtr g_strdup(IntPtr str);

    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_value_take_boxed")]
    static extern void g_value_take_boxed(IntPtr value, IntPtr boxed);
}
