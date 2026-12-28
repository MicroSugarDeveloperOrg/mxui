namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Portal appearance values are uint32, not localized theme names or strings.
/// Per-field revisions prevent a slow initial ReadAll from overwriting a newer signal.</summary>
internal sealed class PortalUiPreferenceState
{
    uint? _contrast, _motion;
    long _contrastRevision, _motionRevision;
    internal (long Contrast, long Motion) Revision => (_contrastRevision, _motionRevision);
    internal SystemUiPreferenceCapabilities Capabilities => (_contrast.HasValue ? SystemUiPreferenceCapabilities.Contrast : 0) |
        (_motion.HasValue ? SystemUiPreferenceCapabilities.ReducedMotion : 0);
    internal SystemUiPreferencesSnapshot Snapshot => new(_contrast.HasValue ? _contrast == 1 ? SystemContrastPreference.More : SystemContrastPreference.NoPreference : SystemContrastPreference.Unknown,
        _motion.HasValue ? _motion == 1 : null);
    internal void Read(uint? contrast, uint? motion, (long Contrast, long Motion) revision)
    {
        if (revision.Contrast == _contrastRevision) _contrast = contrast;
        if (revision.Motion == _motionRevision) _motion = motion;
    }
    internal bool Signal(string ns, string key, uint? value)
    {
        if (ns != "org.freedesktop.appearance") return false;
        if (key == "contrast") { _contrast = value; _contrastRevision++; return true; }
        if (key == "reduced-motion") { _motion = value; _motionRevision++; return true; }
        return false;
    }
    internal void Reset() { _contrast = _motion = null; _contrastRevision++; _motionRevision++; }
}
