using Microsoft.Graphics.Canvas.Text;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Typography;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Win2D;

/// <summary>Standard FontFallbacks for Win2D text: Win2D has no fallback API, so the DirectWrite fallback is set on each layout's
/// native IDWriteTextLayout2 (through ICanvasResourceWrapperNative).</summary>
internal static unsafe class Win2DFontFallback
{
    // One fallback per font registry (an application rebuild may declare different fallbacks); released with the registry.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FontRegistry, Holder> Fallbacks = new();
    private sealed class Holder(nint value)
    {
        internal readonly nint Value = value;
        ~Holder() { var value = Value; Release(ref value); }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FontRegistry, Holder>.CreateValueCallback CreateHolder =
        static registry => new Holder(Build(registry));

    /// <summary>Build the registry's fallback ahead of the first layout. A racing build is released by its holder.</summary>
    internal static void Prewarm(FontRegistry registry) => _ = Fallbacks.GetValue(registry, CreateHolder);

    private static nint Build(FontRegistry registry)
    {
        nint factoryHandle = 0;
        var collections = new List<nint>();
        try
        {
            var id = IID.IID_IDWriteFactory5;
            IDWriteFactory5* created = null;
            HR(DirectX.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &id, (IUnknown**)&created));
            factoryHandle = (nint)created;
            return (nint)DirectWriteFontFallback.Build((IDWriteFactory2*)factoryHandle, registry, family =>
            {
                var selection = Win2DFonts.Select(FontDescriptor.ForFamily(family));
                if (selection.Family is not { } name) return null;
                if (selection.File is null) return (name, 0);
                var collection = (nint)DirectWriteFontFallback.LoadFile((IDWriteFactory5*)factoryHandle, selection.File.Path);
                if (collection == 0) return null;
                collections.Add(collection);
                return (name[(name.IndexOf('#') + 1)..], collection); // "file-uri#family"
            });
        }
        catch (System.Runtime.InteropServices.COMException) { return 0; }
        finally
        {
            for (var i = 0; i < collections.Count; i++) { var collection = collections[i]; Release(ref collection); } // the fallback holds its own
            Release(ref factoryHandle);
        }
    }

    internal static void Apply(CanvasTextLayout layout)
    {
        var fallback = Fallbacks.GetValue(FontRegistry.Current, CreateHolder).Value;
        if (fallback == 0) return;
        var native = Win2DDirectWriteLayout.GetNativeLayout(layout);
        nint layout2 = 0;
        try
        {
            layout2 = QI(native, IID.IID_IDWriteTextLayout2);
            HR(((IDWriteTextLayout2*)layout2)->SetFontFallback((IDWriteFontFallback*)fallback));
        }
        finally { Release(ref layout2); Release(ref native); GC.KeepAlive(layout); }
    }
}
