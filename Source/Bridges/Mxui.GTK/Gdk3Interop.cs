using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GDK3 的 pixbuf 构造互操作 —— 只为一件事：用 <c>gdk_pixbuf_new</c> 建 RGBA 缓冲并直写
/// 像素（数据归 Pixbuf 持有，无外部生命周期陷阱）。旧版 GdkSharp 未封装这条路径。
/// 库名分发的理由与 <see cref="Gtk3RegionInterop"/> 相同（各平台原生库文件名不同，
/// 不匹配的声明永远不会被 JIT 触发、也就不会尝试加载不存在的库）。
///
/// <para>
/// ★ <b>这些符号属于独立的 gdk-pixbuf 库，不属于 libgdk-3</b>（2026-09-30 实测：本机
/// <c>libgdk-3-0.dll</c> 导出 673 个符号、一个 <c>gdk_pixbuf_*</c> 都没有；
/// <c>libgdk_pixbuf-2.0-0.dll</c> 导出 136 个、三个都在）。写成 <c>libgdk-3-*</c> 的后果是
/// 每次调用抛 <c>EntryPointNotFoundException</c>，而它被
/// <see cref="GtkClipboardPlatform.SetImage"/> 的 <c>catch</c> 吞成 <c>false</c> ——
/// 症状是"文本通道一切正常、位图写入恒失败"，最容易误判成平台不支持。
/// </para>
/// </summary>
internal static class Gdk3Interop
{
    private const int GdkColorspaceRgb = 0;

    // ★ 库名必须是独立的 gdk-pixbuf 库，不是 libgdk-3（证据见类型注释）——
    // 别为了"看起来统一"改回去。
    [DllImport("libgdk_pixbuf-2.0-0.dll", EntryPoint = "gdk_pixbuf_new", ExactSpelling = true)]
    private static extern nint PixbufNewWindows(int colorspace, [MarshalAs(UnmanagedType.Bool)] bool hasAlpha, int bitsPerSample, int width, int height);

    [DllImport("libgdk_pixbuf-2.0.so.0", EntryPoint = "gdk_pixbuf_new", ExactSpelling = true)]
    private static extern nint PixbufNewLinux(int colorspace, [MarshalAs(UnmanagedType.Bool)] bool hasAlpha, int bitsPerSample, int width, int height);

    [DllImport("libgdk_pixbuf-2.0.0.dylib", EntryPoint = "gdk_pixbuf_new", ExactSpelling = true)]
    private static extern nint PixbufNewMacOS(int colorspace, [MarshalAs(UnmanagedType.Bool)] bool hasAlpha, int bitsPerSample, int width, int height);

    [DllImport("libgdk_pixbuf-2.0-0.dll", EntryPoint = "gdk_pixbuf_get_rowstride", ExactSpelling = true)]
    private static extern int PixbufGetRowstrideWindows(nint pixbuf);

    [DllImport("libgdk_pixbuf-2.0.so.0", EntryPoint = "gdk_pixbuf_get_rowstride", ExactSpelling = true)]
    private static extern int PixbufGetRowstrideLinux(nint pixbuf);

    [DllImport("libgdk_pixbuf-2.0.0.dylib", EntryPoint = "gdk_pixbuf_get_rowstride", ExactSpelling = true)]
    private static extern int PixbufGetRowstrideMacOS(nint pixbuf);

    [DllImport("libgdk_pixbuf-2.0-0.dll", EntryPoint = "gdk_pixbuf_get_pixels", ExactSpelling = true)]
    private static extern nint PixbufGetPixelsWindows(nint pixbuf);

    [DllImport("libgdk_pixbuf-2.0.so.0", EntryPoint = "gdk_pixbuf_get_pixels", ExactSpelling = true)]
    private static extern nint PixbufGetPixelsLinux(nint pixbuf);

    [DllImport("libgdk_pixbuf-2.0.0.dylib", EntryPoint = "gdk_pixbuf_get_pixels", ExactSpelling = true)]
    private static extern nint PixbufGetPixelsMacOS(nint pixbuf);

    // g_object_unref —— 由本类 new 的引用自己递减（SetPixbuf 的托管包装接管 Clipboard 的那份）。
    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_object_unref", ExactSpelling = true)]
    private static extern void ObjectUnrefWindows(nint obj);

    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_unref", ExactSpelling = true)]
    private static extern void ObjectUnrefLinux(nint obj);

    [DllImport("libgobject-2.0.0.dylib", EntryPoint = "g_object_unref", ExactSpelling = true)]
    private static extern void ObjectUnrefMacOS(nint obj);

    public static nint PixbufNew(int width, int height)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return PixbufNewWindows(GdkColorspaceRgb, true, 8, width, height);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return PixbufNewMacOS(GdkColorspaceRgb, true, 8, width, height);
        return PixbufNewLinux(GdkColorspaceRgb, true, 8, width, height);
    }

    public static int PixbufGetRowstride(nint pixbuf)
        => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? PixbufGetRowstrideWindows(pixbuf)
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? PixbufGetRowstrideMacOS(pixbuf)
            : PixbufGetRowstrideLinux(pixbuf);

    public static nint PixbufGetPixels(nint pixbuf)
        => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? PixbufGetPixelsWindows(pixbuf)
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? PixbufGetPixelsMacOS(pixbuf)
            : PixbufGetPixelsLinux(pixbuf);

    public static void PixbufUnref(nint pixbuf)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) ObjectUnrefWindows(pixbuf);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) ObjectUnrefMacOS(pixbuf);
        else ObjectUnrefLinux(pixbuf);
    }

    // 旧版 GtkSharp 未封装 gtk_clipboard_set_image / wait_for_image —— 走同样的平台分发。
    [DllImport("libgtk-3-0.dll", EntryPoint = "gtk_clipboard_set_image", ExactSpelling = true)]
    private static extern void ClipboardSetImageWindows(nint clipboard, nint pixbuf);

    [DllImport("libgtk-3.so.0", EntryPoint = "gtk_clipboard_set_image", ExactSpelling = true)]
    private static extern void ClipboardSetImageLinux(nint clipboard, nint pixbuf);

    [DllImport("libgtk-3.0.dylib", EntryPoint = "gtk_clipboard_set_image", ExactSpelling = true)]
    private static extern void ClipboardSetImageMacOS(nint clipboard, nint pixbuf);

    public static void ClipboardSetImage(nint clipboard, nint pixbuf)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) ClipboardSetImageWindows(clipboard, pixbuf);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) ClipboardSetImageMacOS(clipboard, pixbuf);
        else ClipboardSetImageLinux(clipboard, pixbuf);
    }
}
