using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using TerraFX.Interop.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

// A device-independent factory per input count. Each draw creates an immutable transform.
// Native draws can outlive the managed session, so the transform owns its constants and draw info.
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0")]
internal static unsafe class D2DShaderEffect
{
    private struct Obj
    {
        public void** impl, transform;
        public int refs;
        public ID2D1DrawInfo* info;
        public Guid shader;
        public uint count, length;
        public RECT source, image1, image2, image3;
    }

    private static readonly void** impl, transform;
    private static readonly Guid[] Classes = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

    private sealed record Configuration(D2DShaderProgram Program, RECT[] Bounds, float[] Constants);
    // CreateEffect invokes the registered factory and Initialize synchronously on the caller.
    [ThreadStatic] private static Configuration? pending;

    internal static void Draw(ID2D1DeviceContext* context, D2DShaderProgram program, ReadOnlySpan<nint> images, float[] data)
    {
        var bounds = new RECT[images.Length];
        for (int i = 0; i < bounds.Length; i++)
        {
            var size = ((ID2D1Bitmap*)images[i])->GetPixelSize();
            bounds[i] = new RECT { right = (int)size.width, bottom = (int)size.height };
        }
        Guid id = Classes[images.Length - 1];
        Register(context, id, images.Length);
        ID2D1Effect* effect = null;
        var previous = pending;
        pending = new(program, bounds, data);
        try { HR(context->CreateEffect(&id, &effect)); }
        finally { pending = previous; }
        try
        {
            for (uint i = 0; i < images.Length; i++) effect->SetInput(i, (ID2D1Image*)images[(int)i], 1);
            ID2D1Image* image;
            effect->GetOutput(&image);
            try { context->DrawImage(image, null, null, D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR, D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER); }
            finally { image->Release(); }
        }
        finally { effect->Release(); }
    }

    private static void Register(ID2D1DeviceContext* context, Guid id, int count)
    {
        ID2D1Factory* factory;
        context->GetFactory(&factory);
        try
        {
            var f = (ID2D1Factory1*)QI((nint)factory, typeof(ID2D1Factory1).GUID);
            try
            {
                lock (Classes)
                {
                    ID2D1Properties* properties;
                    if (f->GetEffectProperties(&id, &properties) >= 0) { properties->Release(); return; }
                    var inputs = string.Concat(Enumerable.Range(0, count).Select(i => $"<Input name=\"Image{i}\"/>"));
                    var xml = $"""
                        <?xml version="1.0"?><Effect>
                        <Property name="DisplayName" type="string" value="MxuiShader{count}"/>
                        <Property name="Author" type="string" value="Mxui"/>
                        <Property name="Category" type="string" value="Filter"/>
                        <Property name="Description" type="string" value="Mxui pixel shader"/>
                        <Inputs>{inputs}</Inputs></Effect>
                        """;
                    fixed (char* value = xml) HR(f->RegisterEffectFromString(&id, value, null, 0, &Create));
                }
            }
            finally { f->Release(); }
        }
        finally { factory->Release(); }
    }

    [UnmanagedCallersOnly]
    private static HRESULT Create(IUnknown** output)
    {
        var config = pending;
        if (config == null) return unchecked((int)0x8000FFFF);
        int length = config.Constants.Length * sizeof(float);
        Obj* e;
        try { e = (Obj*)NativeMemory.AllocZeroed((nuint)(sizeof(Obj) + length)); }
        catch (OutOfMemoryException) { return unchecked((int)0x8007000E); }
        e->impl = impl;
        e->transform = transform;
        e->refs = 1;
        e->shader = config.Program.Id;
        e->count = (uint)config.Bounds.Length;
        e->length = (uint)length;
        e->source = config.Bounds[0];
        e->image1 = config.Bounds.ElementAtOrDefault(1);
        e->image2 = config.Bounds.ElementAtOrDefault(2);
        e->image3 = config.Bounds.ElementAtOrDefault(3);
        config.Constants.AsSpan().CopyTo(new Span<float>(e+1, config.Constants.Length));
        *output = (IUnknown*)e;
        return 0;
    }

    // ID2D1EffectImpl is the controlling IUnknown. The transform is the second interface pointer.
    private static Obj* Self(void* p) => *(void***)p == impl ? (Obj*)p : (Obj*)((nint*)p - 1);

    static D2DShaderEffect()
    {
        impl = (void**)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(D2DShaderEffect), 6 * sizeof(void*));
        transform = (void**)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(D2DShaderEffect), 8 * sizeof(void*));
        transform[0] = impl[0] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&Query;
        transform[1] = impl[1] = (delegate* unmanaged[Stdcall]<void*, uint>)&Add;
        transform[2] = impl[2] = (delegate* unmanaged[Stdcall]<void*, uint>)&Drop;
        impl[3] = (delegate* unmanaged[Stdcall]<void*, ID2D1EffectContext*, ID2D1TransformGraph*, int>)&Initialize;
        impl[4] = (delegate* unmanaged[Stdcall]<void*, uint, int>)&Prepare;
        impl[5] = (delegate* unmanaged[Stdcall]<void*, void*, int>)&Graph;
        transform[3] = (delegate* unmanaged[Stdcall]<void*, uint>)&Count;
        transform[4] = (delegate* unmanaged[Stdcall]<void*, RECT*, RECT*, uint, int>)&ToInputs;
        transform[5] = (delegate* unmanaged[Stdcall]<void*, RECT*, RECT*, uint, RECT*, RECT*, int>)&ToOutput;
        transform[6] = (delegate* unmanaged[Stdcall]<void*, uint, RECT, RECT*, int>)&Invalid;
        transform[7] = (delegate* unmanaged[Stdcall]<void*, ID2D1DrawInfo*, int>)&Info;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Query(void* p, Guid* id, void** result)
    {
        var e = Self(p);
        *result = null;
        if (*id == typeof(IUnknown).GUID || *id == typeof(ID2D1EffectImpl).GUID) *result = e;
        else if (*id == typeof(ID2D1DrawTransform).GUID || *id == typeof(ID2D1Transform).GUID ||
                 *id == typeof(ID2D1TransformNode).GUID) *result = &e->transform;
        else return unchecked((int)0x80004002);
        Interlocked.Increment(ref e->refs);
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Add(void* p) => (uint)Interlocked.Increment(ref Self(p)->refs);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Drop(void* p)
    {
        var e = Self(p);
        int count = Interlocked.Decrement(ref e->refs);
        if (count == 0)
        {
            if (e->info != null) e->info->Release();
            NativeMemory.Free(e);
        }
        return (uint)count;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Initialize(void* p, ID2D1EffectContext* context, ID2D1TransformGraph* graph)
    {
        var e = Self(p);
        if (pending?.Program is not { } program || e->shader != program.Id) return unchecked((int)0x8000FFFF);
        if (!context->IsShaderLoaded(&e->shader))
        {
            fixed (byte* bytes = program.Code)
            {
                int hr = context->LoadPixelShader(&e->shader, bytes, (uint)program.Code.Length);
                if (hr < 0) return hr;
            }
        }
        return graph->SetSingleTransformNode((ID2D1TransformNode*)&e->transform);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Prepare(void* p, uint change)
    {
        var e = Self(p);
        return e->info->SetPixelShaderConstantBuffer((byte*)(e + 1), e->length);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Graph(void* p, void* graph) => unchecked((int)0x80004001);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Count(void* p) => Self(p)->count;

    // Arbitrary UV sampling can require the entire source, even for a small dirty rectangle.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ToInputs(void* p, RECT* output, RECT* inputs, uint count)
    {
        var e = Self(p);
        if (count != e->count) return unchecked((int)0x80070057);
        for (int i = 0; i < count; i++) inputs[i] = (&e->source)[i];
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ToOutput(void* p, RECT* inputs, RECT* opaqueInputs, uint count, RECT* output, RECT* opaque)
    {
        var e = Self(p);
        if (count != e->count) return unchecked((int)0x80070057);
        *output = e->source;
        *opaque = default;
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Invalid(void* p, uint index, RECT input, RECT* output)
    {
        *output = Self(p)->source;
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Info(void* p, ID2D1DrawInfo* info)
    {
        var e = Self(p);
        info->AddRef();
        if (e->info != null) e->info->Release();
        e->info = info;
        for (uint i = 0; i < e->count; i++)
        {
            int hr = info->SetInputDescription(i, new D2D1_INPUT_DESCRIPTION { filter = D2D1_FILTER.D2D1_FILTER_MIN_MAG_MIP_LINEAR });
            if (hr < 0) return hr;
        }
        return info->SetPixelShader(&e->shader, 0);
    }
}
