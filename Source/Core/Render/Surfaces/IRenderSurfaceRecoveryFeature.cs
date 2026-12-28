namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional GPU host recovery. The generic controller does not choose a
/// backend or replace a borrowed device. False retry preserves the failure.</summary>
public interface IRenderSurfaceRecoveryFeature : IRenderSurfaceFeature
{
    bool IsRecovering { get; }
    bool IsRecoveryReady { get; }
    bool RequestRecovery();
}

/// <summary>Recovers only host-owned drawing/presentation resources, not a
/// renderer's independently owned producer. The controller also recovers that
/// producer before reattachment. Combined engine hosts keep the base contract.</summary>
public interface IRenderSurfaceResourceRecoveryFeature : IRenderSurfaceRecoveryFeature { }
