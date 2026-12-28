using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32.SafeHandles;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Installed font selection or an explicit application-packaged font URI.</summary>
public static class WinUIFonts
{
    // System/default and packaged asset requests do not need a system-family
    // scan. Defer that work until an installed candidate is actually queried.
    private static readonly Lazy<SystemFontCollection> installed = new(SystemFontCollection.Open);

    private sealed unsafe class SystemFontCollection : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SystemFontCollection(IDWriteFontCollection* collection) : base(ownsHandle: true)
            => SetHandle((nint)collection);

        internal static SystemFontCollection Open()
        {
            IUnknown* factory;
            var id = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"); // IDWriteFactory
            if (DirectX.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &id, &factory).FAILED)
                return new(null);
            try
            {
                IDWriteFontCollection* collection;
                return ((IDWriteFactory*)factory)->GetSystemFontCollection(&collection, false).FAILED
                    ? new(null) : new(collection);
            }
            finally { factory->Release(); }
        }

        internal bool Contains(string family)
        {
            if (IsInvalid) return false;
            uint index;
            BOOL exists;
            fixed (char* name = family)
                return ((IDWriteFontCollection*)handle)->FindFamilyName(name, &index, &exists).SUCCEEDED && exists;
        }

        protected override bool ReleaseHandle()
        {
            ((IDWriteFontCollection*)handle)->Release();
            return true;
        }
    }
    /// <summary>The resolved family followed by the application fallbacks (standard FontFallbacks): XAML FontFamily takes an ordered,
    /// comma-separated list and falls back per character (Unicode ranges cannot be expressed there).</summary>
    public static string? Resolve(FontDescriptor style)
    {
        if (ResolveOne(style) is not { } primary) return null; // the platform default keeps its own fallback
        var names = new List<string> { primary };
        foreach (var family in FontFamilyResolver.AllFallbacks())
            if (ResolveOne(style.WithFamily(family)) is { } name && !name.Contains(',') && !names.Contains(name)) names.Add(name);
        return string.Join(", ", names);
    }
    private static string? ResolveOne(FontDescriptor style) => FontFamilyResolver.ResolveFirst(style,
        name => installed.Value.Contains(name) ? name : null,
        asset => asset.PackagedUri is { } uri && HasPackagedFile(uri) ? uri + "#" + asset.FamilyName : null);
    private static bool HasPackagedFile(string uri)
    {
        var path = new Uri(uri).AbsolutePath.TrimStart('/');
        var root = System.IO.Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, Uri.UnescapeDataString(path)));
        return file.StartsWith(root, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(file);
    }

    /// <summary>
    /// 把 <see cref="FontDescriptor"/> 落到任意 <see cref="Control"/> 上（<c>TextBlock</c> / <c>Button</c> …
    /// 都有这四个继承自 <see cref="Control"/> 的字体属性）。
    ///
    /// <para>
    /// <b>默认实例（= 不干预）时撤下本地值</b>（<c>ClearValue</c>）而不是写一份具体字体 ——
    /// 交还平台主题自己的默认字体，与 <c>Foreground</c> 的 "<c>null</c> = 不干预" 同一个立场。
    /// </para>
    ///
    /// <para>
    /// ★★ <b>为什么是一个共享方法而不是各写一遍</b>：按钮的固有尺寸走
    /// <see cref="IntrinsicMeasureHost"/> 的树内探针，所以"把字体写进活跃按钮"与
    /// "把字体写进量尺寸的探针"<b>必须是同一套落地</b> —— 两边各写一遍就会长歪，
    /// 而长歪的症状是"字号变了、报出来的内容尺寸还是旧字号的"。
    /// 这条约定与 <c>TextMeasurer</c> 那条"改一边必须同步另一边"同源
    ///（<see cref="IntrinsicMeasureHost"/> 的类型注释里早就写下了这个要求）。
    /// </para>
    /// </summary>
    public static void Apply(Control target, FontDescriptor style)
    {
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            target.ClearValue(Control.FontFamilyProperty);
            target.ClearValue(Control.FontSizeProperty);
            target.ClearValue(Control.FontWeightProperty);
            target.ClearValue(Control.FontStyleProperty);
            return;
        }

        if (Resolve(style) is { } family)
            target.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(family);
        else
            target.ClearValue(Control.FontFamilyProperty);

        target.FontSize = style.FontSize;
        target.FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Min(999, Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight)) };
        target.FontStyle = style.Style == FontStyle.Italic
            ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal;
    }
}
