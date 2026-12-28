using System.Runtime.InteropServices;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

public sealed class Direct3D11AdapterInfo
{
    public GraphicsAdapterIdentity Identity { get; }
    public string Description { get; }
    internal Direct3D11AdapterInfo(GraphicsAdapterIdentity identity, string description) { Identity = identity; Description = description; }
}

/// <summary>Hardware DXGI adapters only; identities come from native LUIDs, not enumeration order.</summary>
public static unsafe class Direct3D11Adapters
{
    public const string IdentityKind = "dxgi-luid";
    public static IReadOnlyList<Direct3D11AdapterInfo> Enumerate()
    {
        var result = new List<Direct3D11AdapterInfo>(); nint factory = CreateFactory(), adapter = 0;
        try
        {
            for (uint index = 0; ; index++)
            {
                var hr = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Table(factory)[12])(factory, index, &adapter);
                if (hr == unchecked((int)0x887A0002)) break;
                HR(hr);
                try
                {
                    AdapterDesc desc = default;
                    HR(((delegate* unmanaged[Stdcall]<nint, AdapterDesc*, int>)Table(adapter)[10])(adapter, &desc));
                    if ((desc.Flags & 2) == 0) result.Add(new(new(IdentityKind, BitConverter.GetBytes(desc.Luid)), new string(desc.Description)));
                }
                finally { Release(ref adapter); }
            }
            return result.AsReadOnly();
        }
        finally { Release(ref adapter); Release(ref factory); }
    }
    /// <summary>Called only after explicit selection of cross-device mode. The actual consumer
    /// adapter is excluded; no name/order assumption and no software adapter is accepted.</summary>
    public static GraphicsAdapterIdentity SelectOther(GraphicsAdapterIdentity consumer)
    {
        ArgumentNullException.ThrowIfNull(consumer);
        return Enumerate().FirstOrDefault(info => !info.Identity.Equals(consumer))?.Identity
            ?? throw new NotSupportedException("Cross-device mode requires a second physical hardware adapter.");
    }
    /// <summary>Calls use synchronously with the selected DXGI adapter. Do not retain or release the borrowed pointer.</summary>
    public static void WithAdapter(GraphicsAdapterIdentity identity, Action<nint> use)
    {
        var adapter = Open(identity);
        try { use(adapter); }
        finally { D3D11Native.Release(ref adapter); }
    }

    internal static nint Open(GraphicsAdapterIdentity identity)
    {
        if (identity.IdentityKind != IdentityKind || identity.GetNativeIdentity().Length != 8)
            throw new NotSupportedException("A Windows DXGI LUID is required.");
        nint factory = CreateFactory(), adapter = 0;
        try
        {
            for (uint index = 0; ; index++)
            {
                var hr = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Table(factory)[12])(factory, index, &adapter);
                if (hr == unchecked((int)0x887A0002)) break;
                HR(hr); AdapterDesc desc = default;
                HR(((delegate* unmanaged[Stdcall]<nint, AdapterDesc*, int>)Table(adapter)[10])(adapter, &desc));
                if ((desc.Flags & 2) == 0 && identity.Equals(new GraphicsAdapterIdentity(IdentityKind, BitConverter.GetBytes(desc.Luid))))
                { var selected = adapter; adapter = 0; return selected; }
                Release(ref adapter);
            }
            throw new NotSupportedException("The selected hardware adapter is no longer available.");
        }
        finally { Release(ref adapter); Release(ref factory); }
    }
    internal static GraphicsAdapterIdentity GetIdentity(nint nativeDevice)
    {
        nint dxgi = 0, adapter = 0;
        try
        {
            dxgi = QI(nativeDevice, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(dxgi)[7])(dxgi, &adapter));
            var adapter1 = QI(adapter, new("29038f61-3839-4626-91fd-086879011a05"));
            try
            {
                AdapterDesc desc = default;
                HR(((delegate* unmanaged[Stdcall]<nint, AdapterDesc*, int>)Table(adapter1)[10])(adapter1, &desc));
                if ((desc.Flags & 2) != 0) throw new NotSupportedException("Software adapters cannot advertise GPU-only transport.");
                return new(IdentityKind, BitConverter.GetBytes(desc.Luid));
            }
            finally { Release(ref adapter1); }
        }
        finally { Release(ref adapter); Release(ref dxgi); }
    }
    private static nint CreateFactory()
    { nint result = 0; var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); HR(CreateDXGIFactory1(&id, &result)); return result; }
    [DllImport("dxgi.dll", ExactSpelling = true)] private static extern int CreateDXGIFactory1(Guid* id, nint* factory);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct AdapterDesc
    {
        public fixed char Description[128];
        public uint VendorId, DeviceId, SubSystemId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        // Native LUID is two DWORDs, aligned to 4 bytes even in a 32-bit process.
        // A managed long would add padding after the three x86 SIZE_T fields.
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
        public readonly long Luid => ((long)LuidHigh << 32) | LuidLow;
    }
}

public sealed unsafe partial class Direct3D11Device
{
    private GraphicsAdapterIdentity? _adapterIdentity;
    public GraphicsAdapterIdentity AdapterIdentity { get { Check(); return _adapterIdentity ??= Direct3D11Adapters.GetIdentity(_device); } }
}
