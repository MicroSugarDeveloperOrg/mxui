using MicroSugar.Mxui.PlatformPreferences;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class PortalUiPreferenceStateTests
{
    [TestMethod]
    public void MissingAndMalformedKeysRemainUnknownNotNormal()
    {
        var state = new PortalUiPreferenceState();
        state.Read(null, null, state.Revision);
        Assert.AreEqual(SystemUiPreferenceCapabilities.None, state.Capabilities);
        Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, state.Snapshot);
        state.Read(1, 1, state.Revision);
        Assert.AreEqual(SystemContrastPreference.More, state.Snapshot.Contrast);
        Assert.AreEqual(true, state.Snapshot.ReducedMotion);
        Assert.IsTrue(state.Signal("org.freedesktop.appearance", "contrast", null));
        Assert.AreEqual(SystemContrastPreference.Unknown, state.Snapshot.Contrast);
        Assert.AreEqual(SystemUiPreferenceCapabilities.ReducedMotion, state.Capabilities);
    }
    [TestMethod]
    public void DelayedReadCannotOverwriteNewerSignalButCanSupplyOtherField()
    {
        var state = new PortalUiPreferenceState(); var revision = state.Revision;
        state.Signal("org.freedesktop.appearance", "reduced-motion", 1);
        state.Read(1, 0, revision);
        Assert.AreEqual(true, state.Snapshot.ReducedMotion);
        Assert.AreEqual(SystemContrastPreference.More, state.Snapshot.Contrast);
        Assert.IsFalse(state.Signal("other", "contrast", 0));
        Assert.IsFalse(state.Signal("org.freedesktop.appearance", "other", 0));
    }
    [TestMethod]
    public void PortalRestartInvalidatesPendingReadAndUnknownFutureValuesFollowProtocol()
    {
        var state = new PortalUiPreferenceState(); var revision = state.Revision;
        state.Reset(); state.Read(1, 1, revision);
        Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, state.Snapshot);
        state.Read(99, 99, state.Revision);
        Assert.AreEqual(SystemContrastPreference.NoPreference, state.Snapshot.Contrast);
        Assert.AreEqual(false, state.Snapshot.ReducedMotion);
        Assert.IsNull(state.Snapshot.ForcedColors);
        Assert.IsNull(state.Snapshot.TextScaleFactor);
    }
}
