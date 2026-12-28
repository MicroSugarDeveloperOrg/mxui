using System.Runtime.CompilerServices;
using MicroSugar.Mxui.GTK4;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FrameHostRegistryTests
{
    private interface IHost { }
    // Registration must support interfaces and hosts without a default ctor.
    private sealed class Host(object key) : IHost
    {
        internal object Key { get; } = key;
    }

    [TestMethod]
    public void CallerCreatedHostsCanBeReplacedAndUnregistered()
    {
        var registry = new FrameHostRegistry<object, IHost>();
        var key = new object();
        var first = new Host(key); var replacement = new Host(key);
        registry.Register(key, first);
        Assert.AreSame(first, registry.From(key));
        registry.Register(key, replacement);
        Assert.AreSame(replacement, registry.From(key));
        Assert.ThrowsExactly<ArgumentNullException>(() => registry.Register(key, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => registry.Register(null!, replacement));
        Assert.AreSame(replacement, registry.From(key), "Invalid registration must not discard the current host.");
        registry.Unregister(key); registry.Unregister(key);
        Assert.IsNull(registry.From(key));
        Assert.IsNull(registry.From(null));
    }

    [TestMethod]
    public void AHostReferencingItsKeyDoesNotKeepTheEntryAlive()
    {
        var registry = new FrameHostRegistry<object, IHost>();
        var weak = RegisterCycle(registry);
        for (var attempt = 0; attempt < 3 && weak.IsAlive; attempt++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        }
        Assert.IsFalse(weak.IsAlive, "The wrapper must retain CWT's weak-key/ephemeron semantics.");
        GC.KeepAlive(registry);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterCycle(FrameHostRegistry<object, IHost> registry)
    {
        var key = new object(); registry.Register(key, new Host(key));
        return new WeakReference(key);
    }
}
