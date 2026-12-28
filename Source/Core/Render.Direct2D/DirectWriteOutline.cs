using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct2D;

// Synchronous IDWriteTextRenderer callback. No runtime-generated COM wrappers:
// the native callback object lives on the stack for TextLayout.Draw only.
internal static unsafe class DirectWriteOutline
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Renderer { internal void** Vtable; internal ID2D1Factory* Factory; internal ID2D1GeometrySink* Sink; }
    private static readonly void** Vtable = CreateVtable();
    private static void** CreateVtable()
    {
        var table = (void**)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(DirectWriteOutline),10*sizeof(nint));
        table[0]=(delegate* unmanaged[Stdcall]<Renderer*,Guid*,void**,int>)&Query;
        table[1]=(delegate* unmanaged[Stdcall]<Renderer*,uint>)&AddRef;
        table[2]=(delegate* unmanaged[Stdcall]<Renderer*,uint>)&Release;
        table[3]=(delegate* unmanaged[Stdcall]<Renderer*,void*,BOOL*,int>)&Snapping;
        table[4]=(delegate* unmanaged[Stdcall]<Renderer*,void*,DWRITE_MATRIX*,int>)&Transform;
        table[5]=(delegate* unmanaged[Stdcall]<Renderer*,void*,float*,int>)&Pixels;
        table[6]=(delegate* unmanaged[Stdcall]<Renderer*,void*,float,float,DWRITE_MEASURING_MODE,DWRITE_GLYPH_RUN*,DWRITE_GLYPH_RUN_DESCRIPTION*,IUnknown*,int>)&Glyph;
        table[7]=(delegate* unmanaged[Stdcall]<Renderer*,void*,float,float,DWRITE_UNDERLINE*,IUnknown*,int>)&Underline;
        table[8]=(delegate* unmanaged[Stdcall]<Renderer*,void*,float,float,DWRITE_STRIKETHROUGH*,IUnknown*,int>)&Strikethrough;
        table[9]=(delegate* unmanaged[Stdcall]<Renderer*,void*,float,float,IDWriteInlineObject*,BOOL,BOOL,IUnknown*,int>)&Inline;
        return table;
    }
    internal static D2DGeometry Create(D2DDevice device,IDWriteTextLayout* layout)
    {
        ID2D1PathGeometry* path=null; ID2D1GeometrySink* sink=null;
        HR(device.Factory->CreatePathGeometry(&path));
        try
        {
            HR(path->Open(&sink)); sink->SetFillMode(D2D1_FILL_MODE.D2D1_FILL_MODE_WINDING);
            var renderer=new Renderer { Vtable=Vtable,Factory=device.Factory,Sink=sink };
            HR(layout->Draw(null,(IDWriteTextRenderer*)&renderer,0,0)); HR(sink->Close());
            return new(device,(ID2D1Geometry*)path);
        }
        catch {path->Release();throw;}
        finally {if(sink!=null)sink->Release();}
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Query(Renderer* self,Guid* id,void** result)
    {
        if(result==null)return unchecked((int)0x80004003); *result=null;
        if(*id!=new Guid("00000000-0000-0000-C000-000000000046")&&*id!=new Guid("ef8a8135-5cc6-45fe-8825-c5a0724eb819")&&*id!=new Guid("eaf3a2da-ecf4-4d24-b644-b34f6842024b"))return unchecked((int)0x80004002);
        *result=self;return 0;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static uint AddRef(Renderer* self)=>1;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static uint Release(Renderer* self)=>1;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static int Snapping(Renderer* self,void* context,BOOL* disabled){*disabled=true;return 0;}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static int Transform(Renderer* self,void* context,DWRITE_MATRIX* matrix){*matrix=new(){m11=1,m22=1};return 0;}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static int Pixels(Renderer* self,void* context,float* pixels){*pixels=1;return 0;}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Glyph(Renderer* self,void* context,float x,float y,DWRITE_MEASURING_MODE mode,DWRITE_GLYPH_RUN* run,DWRITE_GLYPH_RUN_DESCRIPTION* description,IUnknown* effect)
    {
        ID2D1PathGeometry* path=null;ID2D1GeometrySink* sink=null;
        var hr=self->Factory->CreatePathGeometry(&path);if(hr<0)return hr;
        try
        {
            hr=path->Open(&sink);if(hr<0)return hr;
            hr=run->fontFace->GetGlyphRunOutline(run->fontEmSize,run->glyphIndices,run->glyphAdvances,run->glyphOffsets,run->glyphCount,run->isSideways,(run->bidiLevel&1)!=0,(ID2D1SimplifiedGeometrySink*)sink);if(hr<0)return hr;
            hr=sink->Close();if(hr<0)return hr;
            var transform=new D2D_MATRIX_3X2_F {m11=1,m22=1,dx=x,dy=y};
            return path->Simplify(D2D1_GEOMETRY_SIMPLIFICATION_OPTION.D2D1_GEOMETRY_SIMPLIFICATION_OPTION_CUBICS_AND_LINES,&transform,.25f,(ID2D1SimplifiedGeometrySink*)self->Sink);
        }
        finally {if(sink!=null)sink->Release();path->Release();}
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static int Underline(Renderer* self,void* context,float x,float y,DWRITE_UNDERLINE* line,IUnknown* effect)=>0;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static int Strikethrough(Renderer* self,void* context,float x,float y,DWRITE_STRIKETHROUGH* line,IUnknown* effect)=>0;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])] private static int Inline(Renderer* self,void* context,float x,float y,IDWriteInlineObject* obj,BOOL sideways,BOOL rtl,IUnknown* effect)=>unchecked((int)0x80004001);
}
