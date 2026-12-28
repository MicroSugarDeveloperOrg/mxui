using System.Runtime.InteropServices;

namespace MicroSugar.Mxui;

public enum AdaptivePlatform { Unknown, Windows, Linux, MacOS, Android, IOS, Browser, HarmonyOS }
public enum AdaptiveIdiom { Unknown, Phone, Tablet, Desktop, TV }
public enum AdaptiveInteraction { Unknown, Pointer, Touch }

/// <summary>UI selection facts in separate dimensions. Neither DPI, theme nor render backend
/// is a device idiom. A missing observation stays Unknown; Host identifies the UI bridge.</summary>
public readonly struct AdaptiveEnvironmentSnapshot : IEquatable<AdaptiveEnvironmentSnapshot>
{
    public AdaptiveEnvironmentSnapshot(AdaptivePlatform platform = AdaptivePlatform.Unknown,
        AdaptiveIdiom idiom = AdaptiveIdiom.Unknown, AdaptiveInteraction interaction = AdaptiveInteraction.Unknown,
        string? host = null)
    {
        if (platform < AdaptivePlatform.Unknown || platform > AdaptivePlatform.HarmonyOS) throw new ArgumentOutOfRangeException(nameof(platform));
        if (idiom < AdaptiveIdiom.Unknown || idiom > AdaptiveIdiom.TV) throw new ArgumentOutOfRangeException(nameof(idiom));
        if (interaction < AdaptiveInteraction.Unknown || interaction > AdaptiveInteraction.Touch) throw new ArgumentOutOfRangeException(nameof(interaction));
        Platform = platform; Idiom = idiom; Interaction = interaction;
        Host = string.IsNullOrEmpty(host) ? null : host;
    }
    public AdaptivePlatform Platform { get; }
    public AdaptiveIdiom Idiom { get; }
    public AdaptiveInteraction Interaction { get; }
    public string? Host { get; }
    public static AdaptiveEnvironmentSnapshot Unknown => default;
    public bool Equals(AdaptiveEnvironmentSnapshot other) => Platform == other.Platform && Idiom == other.Idiom &&
        Interaction == other.Interaction && string.Equals(Host, other.Host, StringComparison.Ordinal);
    public override bool Equals(object? value) => value is AdaptiveEnvironmentSnapshot other && Equals(other);
    public override int GetHashCode() => (((int)Platform * 397 ^ (int)Idiom) * 397 ^ (int)Interaction) * 397 ^ (Host?.GetHashCode() ?? 0);
    public static bool operator ==(AdaptiveEnvironmentSnapshot left, AdaptiveEnvironmentSnapshot right) => left.Equals(right);
    public static bool operator !=(AdaptiveEnvironmentSnapshot left, AdaptiveEnvironmentSnapshot right) => !left.Equals(right);
}

/// <summary>Application selection observations. Changes must be published on the UI thread;
/// reads never perform native queries. Values do not grant native platform capabilities.</summary>
public interface IAdaptiveEnvironment
{
    AdaptiveEnvironmentSnapshot Current { get; }
    event EventHandler? Changed;
}

/// <summary>Optional application facet; custom IMxuiApplication implementations need not add it.</summary>
public interface IAdaptiveEnvironmentHost { IAdaptiveEnvironment AdaptiveEnvironment { get; } }

/// <summary>A manually updated source. Updates and synchronous notifications belong to
/// its creating UI thread. Platform providers may implement IAdaptiveEnvironment directly.</summary>
public sealed class AdaptiveEnvironment : IAdaptiveEnvironment
{
    private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
    private AdaptiveEnvironmentSnapshot _current;
    public AdaptiveEnvironment(AdaptiveEnvironmentSnapshot current = default) => _current = current;
    public AdaptiveEnvironmentSnapshot Current => _current;
    public event EventHandler? Changed;
    public bool Update(AdaptiveEnvironmentSnapshot current)
    {
        if (_thread != Thread.CurrentThread.ManagedThreadId)
            throw new InvalidOperationException("Adaptive environment updates must run on their creating UI thread.");
        if (_current == current) return false;
        _current = current; Changed?.Invoke(this, EventArgs.Empty); return true;
    }
    /// <summary>Read the optional application service, without installing a global environment.</summary>
    public static IAdaptiveEnvironment ForApplication(IMxuiApplication? application = null)
        => ((application ?? MxuiApplication.SharedApplication) as IAdaptiveEnvironmentHost)?.AdaptiveEnvironment ?? Unavailable.Instance;

    internal static AdaptiveEnvironmentSnapshot PlatformSeed(string? key)
    {
        var host = key is not null && key.StartsWith("Wasm:", StringComparison.Ordinal) ? "Wasm" : key;
        var platform = host switch
        {
            "Android" => AdaptivePlatform.Android,
            "iOS" => AdaptivePlatform.IOS,
            "macOS" => AdaptivePlatform.MacOS,
            "Wasm" => AdaptivePlatform.Browser,
            "HarmonyOS" => AdaptivePlatform.HarmonyOS,
            _ => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? AdaptivePlatform.Windows :
                RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? AdaptivePlatform.MacOS :
                RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? AdaptivePlatform.Linux : AdaptivePlatform.Unknown
        };
        return new(platform, host: host);
    }
    private sealed class Unavailable : IAdaptiveEnvironment
    {
        internal static readonly Unavailable Instance = new();
        public AdaptiveEnvironmentSnapshot Current => AdaptiveEnvironmentSnapshot.Unknown;
        public event EventHandler? Changed { add { } remove { } }
    }
}
