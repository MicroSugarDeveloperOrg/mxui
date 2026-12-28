#if MXUI_WINDOWS_LOCALE_WIN2D
extern alias WinUIBridge;
#endif
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

#if MXUI_WINDOWS_LOCALE_WIN2D
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering.Win2D;
using SoftwareLayout = WinUIBridge::MicroSugar.Mxui.Rendering.Win2D.WinUITextLayout;
using SoftwareLine = WinUIBridge::MicroSugar.Mxui.Rendering.Win2D.WinUITextLine;
using SoftwareInterop = WinUIBridge::MicroSugar.Mxui.Rendering.Win2D.Win2DDirectWriteLayout;
#else
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;
#endif

namespace MicroSugar.Mxui.Graphics.Tests;

[System.Runtime.Versioning.SupportedOSPlatform("windows10.0")]
[TestClass, DoNotParallelize]
public sealed unsafe class WindowsTextLocaleTests
{
    [TestMethod]
    public void DefaultHanAndExplicitEastAsianLanguagesKeepTheirExpectedGlyphFamilies()
    {
        using var fonts = new System.Drawing.Text.InstalledFontCollection();
        foreach (var required in new[] { "Microsoft YaHei UI", "Microsoft JhengHei UI", "Yu Gothic UI", "Malgun Gothic" })
            if (!fonts.Families.Any(font => font.GetName(1033) == required))
                Assert.Inconclusive($"The Windows optional font {required} is required for this glyph-family contract.");

        var cases = new (string Label, string Text, string? Language)[]
        {
            ("simple-default", "软件／GPU 共用几何，文字由当前后端测量与绘制", null),
            ("mixed-default", "Mxui 预览版 Preview 3 文字测量", null),
            ("simple-zh-CN", "软件／GPU 共用几何，文字由当前后端测量与绘制", "zh-CN"),
            ("traditional", "軟體測量與繪製", "zh-Hant"),
            ("japanese", "ソフトウェアの文字測定", "ja"),
            ("korean", "소프트웨어 문자 측정", "ko"),
        };

        var owner = new object();
#if MXUI_WINDOWS_LOCALE_WIN2D
        using var device = new CanvasDevice();
#else
        using var gpu = new Direct3D11Device();
        using var device = new D2DDevice(gpu);
#endif
        foreach (var (label, text, language) in cases)
        {
            var request = new TextLayoutRequest(text, new FontDescriptor("Segoe UI", 16),
                new MicroSugar.Mxui.Size(800, 200), language: language);
#if MXUI_WINDOWS_LOCALE_WIN2D
            using var layout = WinUITextLayout.Create(device, request, owner, 1);
            var native = Win2DDirectWriteLayout.GetNativeLayout(Lines(layout).Single().Layout);
            string?[] families;
            try { families = ReadFamilies((IDWriteTextLayout*)native, text.Length); }
            finally { ((IDWriteTextLayout*)native)->Release(); }
#else
            using var layout = DirectWriteTextLayout.Create(device, request, owner, 1);
            var families = ReadFamilies(Lines(layout).Single().Layout.Native, text.Length);
#endif
#if MXUI_WINDOWS_LOCALE_WIN2D
            using var software = SoftwareLayout.Create(device, request, owner, 1);
            var softwareNative = SoftwareInterop.GetNativeLayout(SoftwareLines(software).Single().Layout);
            string?[] softwareFamilies;
            try { softwareFamilies = ReadFamilies((IDWriteTextLayout*)softwareNative, text.Length); }
            finally { ((IDWriteTextLayout*)softwareNative)->Release(); }
            CollectionAssert.AreEqual(families, softwareFamilies, label);
            Assert.AreEqual(layout.Metrics.Lines.Single(), software.Metrics.Lines.Single(), label);
#endif
            var expected = language switch
            {
                "zh-Hant" => "Microsoft JhengHei UI",
                "ja" => "Yu Gothic UI",
                "ko" => "Malgun Gothic",
                _ => "Microsoft YaHei UI"
            };
            for (var offset = 0; offset < text.Length; offset++)
            {
                var character = text[offset];
                if (character is >= '\u4e00' and <= '\u9fff'
                    or >= '\u3040' and <= '\u30ff'
                    or >= '\uac00' and <= '\ud7a3')
                    Assert.AreEqual(expected, families[offset], $"{label}: U+{(int)character:X4} at {offset}");
            }
        }
    }

#if MXUI_WINDOWS_LOCALE_WIN2D
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_lines")]
    private static extern ref WinUITextLine[] Lines(WinUITextLayout layout);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_lines")]
    private static extern ref SoftwareLine[] SoftwareLines(SoftwareLayout layout);
#else
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_lines")]
    private static extern ref DirectWriteTextLine[] Lines(DirectWriteTextLayout layout);
#endif

    [TestMethod]
    public void LatinWrappingAndHitTestsMatchTheExplicitEnglishBaseline()
    {
        const string text = "Office café 0123 (EUR $) ™ ± © → •\nNext line 42 (USD)";
        var style = new FontDescriptor("Segoe UI", 16);
        var width = new MicroSugar.Mxui.Size(126, 300);
        var owner = new object();
#if MXUI_WINDOWS_LOCALE_WIN2D
        using var device = new CanvasDevice();
        using var actual = WinUITextLayout.Create(device, new(text, style, width, TextLayoutWrapping.Wrap), owner, 1);
        using var expected = WinUITextLayout.Create(device, new(text, style, width, TextLayoutWrapping.Wrap, language: "en-US"), owner, 1);
#else
        using var gpu = new Direct3D11Device();
        using var device = new D2DDevice(gpu);
        using var actual = DirectWriteTextLayout.Create(device, new(text, style, width, TextLayoutWrapping.Wrap), owner, 1);
        using var expected = DirectWriteTextLayout.Create(device, new(text, style, width, TextLayoutWrapping.Wrap, language: "en-US"), owner, 1);
#endif
        Assert.IsGreaterThan(1, actual.Metrics.LineCount);
        Assert.AreEqual(expected.Metrics.Size, actual.Metrics.Size);
        CollectionAssert.AreEqual(expected.Metrics.Lines.ToArray(), actual.Metrics.Lines.ToArray());
        foreach (var line in actual.Metrics.Lines)
            foreach (var x in new[] { 0d, 14, 42, 90, 125 })
            {
                var p = new MicroSugar.Mxui.Point(x, line.Top + line.Height / 2);
                Assert.AreEqual(expected.HitTestText(device, owner, 1, p), actual.HitTestText(device, owner, 1, p));
            }
    }

    private static string?[] ReadFamilies(IDWriteTextLayout* layout, int length)
    {
        var families = new string?[length];
        var handle = GCHandle.Alloc(families);
        try
        {
            var renderer = new GlyphRunProbe { Vtable = GlyphVtable.Value, Families = GCHandle.ToIntPtr(handle) };
            Marshal.ThrowExceptionForHR(layout->Draw(null, (IDWriteTextRenderer*)&renderer, 0, 0));
            return families;
        }
        finally { handle.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GlyphRunProbe { internal void** Vtable; internal nint Families; }

    private static class GlyphVtable
    {
        internal static readonly void** Value = Create();

        private static void** Create()
        {
            var table = (void**)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(GlyphVtable), 10 * sizeof(nint));
            table[0] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, Guid*, void**, int>)&Query;
            table[1] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, uint>)&Reference;
            table[2] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, uint>)&Reference;
            table[3] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, BOOL*, int>)&Snapping;
            table[4] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, DWRITE_MATRIX*, int>)&Transform;
            table[5] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, float*, int>)&Pixels;
            table[6] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, float, float, DWRITE_MEASURING_MODE, DWRITE_GLYPH_RUN*, DWRITE_GLYPH_RUN_DESCRIPTION*, IUnknown*, int>)&Glyph;
            table[7] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, float, float, DWRITE_UNDERLINE*, IUnknown*, int>)&Underline;
            table[8] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, float, float, DWRITE_STRIKETHROUGH*, IUnknown*, int>)&Strikethrough;
            table[9] = (delegate* unmanaged[Stdcall]<GlyphRunProbe*, void*, float, float, IDWriteInlineObject*, BOOL, BOOL, IUnknown*, int>)&Inline;
            return table;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Query(GlyphRunProbe* self, Guid* id, void** result)
        {
            if (result == null) return unchecked((int)0x80004003);
            *result = null;
            if (*id != IID.IID_IUnknown && *id != IID.IID_IDWriteTextRenderer && *id != IID.IID_IDWritePixelSnapping)
                return unchecked((int)0x80004002);
            *result = self;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static uint Reference(GlyphRunProbe* self) => 1;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Snapping(GlyphRunProbe* self, void* context, BOOL* disabled) { *disabled = true; return 0; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Transform(GlyphRunProbe* self, void* context, DWRITE_MATRIX* matrix)
        { *matrix = new() { m11 = 1, m22 = 1 }; return 0; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Pixels(GlyphRunProbe* self, void* context, float* pixels) { *pixels = 1; return 0; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Glyph(GlyphRunProbe* self, void* context, float x, float y, DWRITE_MEASURING_MODE mode,
            DWRITE_GLYPH_RUN* run, DWRITE_GLYPH_RUN_DESCRIPTION* description, IUnknown* effect)
        {
            if (run == null || run->fontFace == null || description == null) return 0;
            IDWriteFontFace3* face = null;
            var id = IID.IID_IDWriteFontFace3;
            var status = run->fontFace->QueryInterface(&id, (void**)&face);
            if (status < 0) return status;
            try
            {
                IDWriteLocalizedStrings* names = null;
                status = face->GetFamilyNames(&names);
                if (status < 0) return status;
                try
                {
                    uint index = 0;
                    BOOL found = default;
                    fixed (char* locale = "en-US") names->FindLocaleName(locale, &index, &found);
                    if (!found) index = 0;
                    uint length = 0;
                    status = names->GetStringLength(index, &length);
                    if (status < 0) return status;
                    var buffer = stackalloc char[(int)length + 1];
                    status = names->GetString(index, buffer, length + 1);
                    if (status < 0) return status;
                    var family = new string(buffer, 0, (int)length);
                    var output = (string?[])GCHandle.FromIntPtr(self->Families).Target!;
                    for (var i = description->textPosition;
                         i < description->textPosition + description->stringLength && i < output.Length; ++i)
                        output[i] = family;
                    return 0;
                }
                finally { names->Release(); }
            }
            finally { face->Release(); }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Underline(GlyphRunProbe* self, void* context, float x, float y, DWRITE_UNDERLINE* line, IUnknown* effect) => 0;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Strikethrough(GlyphRunProbe* self, void* context, float x, float y, DWRITE_STRIKETHROUGH* line, IUnknown* effect) => 0;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Inline(GlyphRunProbe* self, void* context, float x, float y, IDWriteInlineObject* item, BOOL sideways, BOOL rtl, IUnknown* effect) => 0;
    }

}





