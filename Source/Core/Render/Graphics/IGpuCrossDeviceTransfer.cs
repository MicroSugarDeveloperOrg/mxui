using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Native physical adapter identity. Logical DeviceId/QueueId still identify resources.
/// The namespace matters: a Vulkan UUID is not comparable to a Windows DXGI LUID.</summary>
public sealed class GraphicsAdapterIdentity : IEquatable<GraphicsAdapterIdentity>
{
    private readonly byte[] _value;
    public string IdentityKind { get; }
    public GraphicsAdapterIdentity(string identityKind, byte[] value)
    {
        if (string.IsNullOrWhiteSpace(identityKind)) throw new ArgumentException("An identity namespace is required.", nameof(identityKind));
        if (value is null || value.Length == 0 || value.All(v => v == 0)) throw new ArgumentException("A native adapter identity is required.", nameof(value));
        IdentityKind = identityKind; _value = (byte[])value.Clone();
    }
    public byte[] GetNativeIdentity() => (byte[])_value.Clone();
    public bool Equals(GraphicsAdapterIdentity? other) => other is not null && IdentityKind == other.IdentityKind && _value.SequenceEqual(other._value);
    public override bool Equals(object? obj) => obj is GraphicsAdapterIdentity other && Equals(other);
    public override int GetHashCode() { unchecked { var hash = IdentityKind.GetHashCode(); foreach (var value in _value) hash = hash * 31 + value; return hash; } }
}

/// <summary>Optional, verified physical identity. Its absence means unknown, never same-device.</summary>
public interface IGraphicsAdapterIdentityFeature
{
    GraphicsAdapterIdentity AdapterIdentity { get; }
}

/// <summary>Explicit, optional GPU-only cross-physical-adapter transport. Source and destination
/// remain separately owned devices/queues/generations. No software renderer initializes this feature.
/// Scope access follows the graphics owners' thread rules; false means bounded backpressure.
/// True enqueues waits, GPU copies and signals; the caller can publish the destination on its
/// ordered consumer queue without waiting for IsComplete. Never maps or converts CPU pixels.</summary>
public interface IGpuCrossDeviceTransfer : IDisposable
{
    GraphicsDeviceIdentity SourceIdentity { get; }
    GraphicsDeviceIdentity DestinationIdentity { get; }
    GraphicsAdapterIdentity SourceAdapter { get; }
    GraphicsAdapterIdentity DestinationAdapter { get; }
    bool TryTransfer(GpuSurfaceReadFrame source, GpuSurfaceWriteFrame destination, out GpuCrossDeviceTransferPoint? point);
    bool IsComplete(GpuCrossDeviceTransferPoint point);
    /// <summary>Dispose stops acceptance immediately; this completes after all accepted GPU copies
    /// retire and native allocations are released. Await away from the graphics thread.</summary>
    Task Retirement { get; }
}

/// <summary>Transport-bound timeline token. It does not grant access to a foreign texture or queue.</summary>
public sealed class GpuCrossDeviceTransferPoint
{
    public IGpuCrossDeviceTransfer Transfer { get; }
    public ulong Value { get; }
    public GpuCrossDeviceTransferPoint(IGpuCrossDeviceTransfer transfer, ulong value)
    { Transfer = transfer ?? throw new ArgumentNullException(nameof(transfer)); if (value == 0 || value == ulong.MaxValue) throw new ArgumentOutOfRangeException(nameof(value)); Value = value; }
}
