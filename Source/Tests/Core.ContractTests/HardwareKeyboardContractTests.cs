using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class HardwareKeyboardContractTests
{
    private sealed class Keys : IKeyboardProvider
    {
        public bool IsSupported => true;
        public bool IsKeyDown(Key key) => key == Key.A;
    }
    private sealed class Hardware : IKeyboardProvider, IHardwareKeyboardSource
    {
        private EventHandler? _changed;
        public HardwareKeyboardPresence Value;
        public bool Fail;
        public int Subscriptions;
        public bool IsSupported => true;
        public bool IsKeyDown(Key key) => false;
        public HardwareKeyboardPresence HardwareKeyboard => Fail ? throw new InvalidOperationException("Native query failed.") : Value;
        public event EventHandler? HardwareKeyboardChanged
        { add { _changed += value; Subscriptions++; } remove { _changed -= value; Subscriptions--; } }
        public void Update(HardwareKeyboardPresence value) { Value = value; _changed?.Invoke(this, EventArgs.Empty); }
    }

    [TestMethod]
    public void MissingFacetIsUnknownEvenWhenKeyQueriesWork()
    {
        var service = new KeyboardService();
        Assert.AreEqual(HardwareKeyboardPresence.Unknown, service.HardwareKeyboard);
        service.Attach(new Keys());
        Assert.IsTrue(service.IsSupported);
        Assert.IsTrue(service.IsKeyDown(Key.A));
        Assert.AreEqual(HardwareKeyboardPresence.Unknown, service.HardwareKeyboard);
    }

    [TestMethod]
    public void HardwareConnectionNotificationsForwardCurrentNativeFact()
    {
        var provider = new Hardware { Value = HardwareKeyboardPresence.Absent };
        var service = new KeyboardService(); service.Attach(provider);
        var observations = new List<HardwareKeyboardPresence>();
        service.HardwareKeyboardChanged += (_, _) => observations.Add(service.HardwareKeyboard);
        Assert.AreEqual(HardwareKeyboardPresence.Absent, service.HardwareKeyboard);
        provider.Update(HardwareKeyboardPresence.Present);
        provider.Update(HardwareKeyboardPresence.Absent);
        CollectionAssert.AreEqual(new[] { HardwareKeyboardPresence.Present, HardwareKeyboardPresence.Absent }, observations);
        Assert.IsFalse(service.IsKeyDown(Key.A), "Hardware connection does not synthesize key state.");
    }

    [TestMethod]
    public void ReplacingProviderDetachesOldObserverAndDoesNotOwnTheSource()
    {
        var first = new Hardware(); var second = new Hardware { Value = HardwareKeyboardPresence.Present };
        var service = new KeyboardService(); service.Attach(first);
        Assert.AreEqual(1, first.Subscriptions);
        var changes = 0; service.HardwareKeyboardChanged += (_, _) => changes++;
        service.Attach(second);
        Assert.AreEqual(0, first.Subscriptions); Assert.AreEqual(1, second.Subscriptions);
        first.Update(HardwareKeyboardPresence.Absent);
        Assert.AreEqual(0, changes);
        second.Update(HardwareKeyboardPresence.Absent);
        Assert.AreEqual(1, changes);
        service.Attach(null);
        Assert.AreEqual(0, second.Subscriptions);
        Assert.AreEqual(HardwareKeyboardPresence.Unknown, service.HardwareKeyboard);
        Assert.IsFalse(service.IsSupported);
    }

    [TestMethod]
    public void UnsupportedOrFailedNativeProbeDoesNotEstablishAbsence()
    {
        var provider = new Hardware { Value = (HardwareKeyboardPresence)99 };
        var service = new KeyboardService(); service.Attach(provider);
        Assert.AreEqual(HardwareKeyboardPresence.Unknown, service.HardwareKeyboard);
        provider.Value = HardwareKeyboardPresence.Absent; provider.Fail = true;
        Assert.AreEqual(HardwareKeyboardPresence.Unknown, service.HardwareKeyboard);
        provider.Fail = false;
        Assert.AreEqual(HardwareKeyboardPresence.Absent, service.HardwareKeyboard);
    }
}
