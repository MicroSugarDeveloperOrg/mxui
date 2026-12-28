namespace MicroSugar.Mxui;

/// <summary>Rebuild only bridge-owned presentation resources after every surface
/// has released its old targets. Input identity and application views remain owned by the window.</summary>
public sealed class WindowPresentationRecoveryRequest : RetrievePlatformValueRequest<bool>
{
    public const string Command = "RecoverWindowPresentation";
}
