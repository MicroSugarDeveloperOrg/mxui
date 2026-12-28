using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.HotReload;

public sealed class HotReloadOptions
{
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(100);
    public int MaximumTreeElements { get; init; } = 20_000;
    public int MaximumPreservedTextLength { get; init; } = 65_536;
}

public sealed record HotReloadFailure(string Target, Exception Error);
public sealed record HotReloadResult(int UpdatedTargets, TimeSpan Elapsed, IReadOnlyList<HotReloadFailure> Failures)
{
    public bool Succeeded => Failures.Count == 0;
}

/// <summary>Optional stable identity. Prefer unique x:Name/StyleId for generated pages.</summary>
public static class HotReloadKey
{
    private sealed record Key(string Value);
    private static readonly ConditionalWeakTable<IDrawingElement, Key> Keys = new();
    public static void Set(IDrawingElement element, string key)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Keys.Remove(element); Keys.Add(element, new(key));
    }
    public static string? Get(IDrawingElement element) => Keys.TryGetValue(element, out var key) ? key.Value : null;
}

public static class HotReloadExtensions
{
    private static readonly ConditionalWeakTable<IMxuiApplication, HotReloadService> Services = new();

    public static ApplicationBuilder UseHotReload(this ApplicationBuilder builder, HotReloadOptions? options = null)
        => builder.UseInitialization(new ApplicationInitialization("Mxui.HotReload", (context, _) =>
        {
            if (!RuntimeFeature.IsDynamicCodeSupported && !System.Reflection.Metadata.MetadataUpdater.IsSupported) return Task.CompletedTask;
            var service = new HotReloadService(context.Application.Dispatcher, options);
            Services.Add(context.Application, service);
            context.RegisterCleanup(new Cleanup(() =>
            {
                Services.Remove(context.Application);
                service.Dispose();
            }));
            return Task.CompletedTask;
        }));

    /// <summary>Returns the initialized hot reload service for the application, if available.</summary>
    public static HotReloadService? TryGetHotReload(this IMxuiApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        return Services.TryGetValue(application, out var service) ? service : null;
    }

    public static HotReloadService GetHotReload(this IMxuiApplication application)
        => Services.TryGetValue(application, out var service) ? service
            : throw new InvalidOperationException("Register UseHotReload in the Debug application builder first.");

    internal sealed class Cleanup(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}

/// <summary>Runtime entry point; only weak references to explicitly registered services are retained.</summary>
public static class HotReloadMetadataUpdateHandler
{
    private static readonly object Gate = new();
    private static readonly List<WeakReference<HotReloadService>> Services = new();
    internal static void Add(HotReloadService service)
    {
        lock (Gate) { Services.RemoveAll(reference => !reference.TryGetTarget(out _)); Services.Add(new(service)); }
    }
    internal static void Remove(HotReloadService service)
    {
        lock (Gate) Services.RemoveAll(reference => !reference.TryGetTarget(out var target) || ReferenceEquals(target, service));
    }
    // UI caches are invalidated with the replacement, never on this runtime callback thread.
    public static void ClearCache(Type[]? updatedTypes) { }
    public static void UpdateApplication(Type[]? updatedTypes)
    {
        HotReloadService[] services;
        lock (Gate) services = Services.Select(reference => reference.TryGetTarget(out var value) ? value : null)
            .OfType<HotReloadService>().ToArray();
        foreach (var service in services) service.NotifyUpdate(updatedTypes);
    }
}
