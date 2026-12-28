using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Win2D;

internal static unsafe class Win2DDirectWriteLayout
{
    private static readonly Guid ResourceWrapperNative = new("5F10688D-EA55-4D55-A3B0-4DDB55C0C20A");
    private const int InsufficientBuffer = unchecked((int)0x8007007A);

    internal static nint GetNativeLayout(CanvasTextLayout layout)
    {
        var wrapper = QI(((WinRT.IWinRTObject)layout).NativeObject.ThisPtr, ResourceWrapperNative);
        try
        {
            var id = IID.IID_IDWriteTextLayout;
            nint native = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, nint, float, Guid*, nint*, int>)Table(wrapper)[3])(wrapper, 0, 0, &id, &native));
            return native;
        }
        finally
        {
            Release(ref wrapper);
            GC.KeepAlive(layout);
        }
    }

    // TextLayout.Draw visits the resolved fallback runs; the requested family on
    // CanvasTextLayout alone cannot distinguish fallback emoji from normal text.
    internal static bool HasColorGlyphs(CanvasTextLayout layout)
    {
        var native = GetNativeLayout(layout);
        try
        {
            var renderer = new ColorRunProbe { Vtable = ColorVtable.Value };
            HR(((IDWriteTextLayout*)native)->Draw(null, (IDWriteTextRenderer*)&renderer, 0, 0));
            return renderer.HasColor;
        }
        finally
        {
            Release(ref native);
            GC.KeepAlive(layout);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ColorRunProbe { internal void** Vtable; internal bool HasColor; }

    private static class ColorVtable
    {
        internal static readonly void** Value = Create();

        private static void** Create()
        {
            var table = (void**)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(ColorVtable), 10 * sizeof(nint));
            table[0] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, Guid*, void**, int>)&Query;
            table[1] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, uint>)&Reference;
            table[2] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, uint>)&Reference;
            table[3] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, BOOL*, int>)&Snapping;
            table[4] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, DWRITE_MATRIX*, int>)&Transform;
            table[5] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, float*, int>)&Pixels;
            table[6] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, float, float, DWRITE_MEASURING_MODE, DWRITE_GLYPH_RUN*, DWRITE_GLYPH_RUN_DESCRIPTION*, IUnknown*, int>)&Glyph;
            table[7] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, float, float, DWRITE_UNDERLINE*, IUnknown*, int>)&Underline;
            table[8] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, float, float, DWRITE_STRIKETHROUGH*, IUnknown*, int>)&Strikethrough;
            table[9] = (delegate* unmanaged[Stdcall]<ColorRunProbe*, void*, float, float, IDWriteInlineObject*, BOOL, BOOL, IUnknown*, int>)&Inline;
            return table;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Query(ColorRunProbe* self, Guid* id, void** result)
        {
            if (result == null) return unchecked((int)0x80004003);
            *result = null;
            if (*id != IID.IID_IUnknown && *id != IID.IID_IDWriteTextRenderer && *id != IID.IID_IDWritePixelSnapping)
                return unchecked((int)0x80004002);
            *result = self;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static uint Reference(ColorRunProbe* self) => 1;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Snapping(ColorRunProbe* self, void* context, BOOL* disabled) { *disabled = true; return 0; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Transform(ColorRunProbe* self, void* context, DWRITE_MATRIX* matrix)
        { *matrix = new() { m11 = 1, m22 = 1 }; return 0; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Pixels(ColorRunProbe* self, void* context, float* pixels) { *pixels = 1; return 0; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Glyph(ColorRunProbe* self, void* context, float x, float y, DWRITE_MEASURING_MODE mode,
            DWRITE_GLYPH_RUN* run, DWRITE_GLYPH_RUN_DESCRIPTION* description, IUnknown* effect)
        {
            if (self->HasColor || run == null || run->fontFace == null || run->glyphCount == 0) return 0;
            IDWriteFontFace2* face = null;
            var id = IID.IID_IDWriteFontFace2;
            if (run->fontFace->QueryInterface(&id, (void**)&face) >= 0)
            {
                self->HasColor = face->IsColorFont();
                face->Release();
            }
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Underline(ColorRunProbe* self, void* context, float x, float y, DWRITE_UNDERLINE* line, IUnknown* effect) => 0;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Strikethrough(ColorRunProbe* self, void* context, float x, float y, DWRITE_STRIKETHROUGH* line, IUnknown* effect) => 0;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Inline(ColorRunProbe* self, void* context, float x, float y, IDWriteInlineObject* item, BOOL sideways, BOOL rtl, IUnknown* effect) => 0;
    }

    internal static CanvasLineMetrics[] GetLineMetrics(CanvasTextLayout layout)
    {
        if (RuntimeFeature.IsDynamicCodeSupported) return layout.LineMetrics;

        // Win2D's projection cannot marshal CanvasLineMetrics[] with NativeAOT.
        // Read the same metrics from the DirectWrite layout that Win2D owns.
        var native = GetNativeLayout(layout);
        try
        {
            var textLayout = (IDWriteTextLayout*)native;
            uint count = 0;
            var result = textLayout->GetLineMetrics(null, 0, &count);
            if (result != InsufficientBuffer) HR(result);
            if (count == 0) return [];

            var values = new DWRITE_LINE_METRICS[count];
            fixed (DWRITE_LINE_METRICS* data = values)
                HR(textLayout->GetLineMetrics(data, count, &count));

            var lines = new CanvasLineMetrics[count];
            for (var i = 0; i < lines.Length; i++)
            {
                var line = values[i];
                lines[i] = new CanvasLineMetrics
                {
                    CharacterCount = checked((int)line.length),
                    Height = line.height,
                    Baseline = line.baseline,
                    IsTrimmed = line.isTrimmed,
                };
            }
            return lines;
        }
        finally
        {
            Release(ref native);
            GC.KeepAlive(layout);
        }
    }
}
