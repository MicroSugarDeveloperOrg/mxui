using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingSoftKeyboard
{
    public static readonly BindableProperty<DrawingSoftKeyboard, bool> AreCandidateAnnouncementsEnabledProperty =
        BindableProperty<DrawingSoftKeyboard, bool>.Create(nameof(AreCandidateAnnouncementsEnabled), true,
            propertyChanged: static (owner, _, _) => owner.CancelAnnouncement());
    public bool AreCandidateAnnouncementsEnabled { get => GetValue(AreCandidateAnnouncementsEnabledProperty); set => SetValue(AreCandidateAnnouncementsEnabledProperty, value); }
    private IDisposable? _announcement;
    private void CancelAnnouncement() { var lease = _announcement; _announcement = null; lease?.Dispose(); }
    private void ScheduleAnnouncement()
    {
        CancelAnnouncement();
        if (!AreCandidateAnnouncementsEnabled || Password || _scene is not { } scene || _preedit.Length == 0) return;
        var version = _queryVersion; var elapsed = 0d;
        _announcement = scene.SubscribeFrames(this, delta =>
        {
            if (!IsOpen || Password || version != _queryVersion || !ReferenceEquals(_session, ResolveTarget())) return false;
            elapsed += delta.TotalMilliseconds; if (elapsed < 300) return true;
            _announcement = null;
            var status = InputError is not null ? "候选加载失败" : _candidates.Count == 0 ? "没有候选" :
                $"第 {_page + 1} 页，{_candidates.Count} 个候选：" + string.Join("，", _candidates.Select((candidate, index) => $"{index + 1} {candidate.Text}"));
            if (status.Length > 2048) status = status.Substring(0, char.IsHighSurrogate(status[2047]) ? 2047 : 2048);
            scene.Announce(this, status); return false;
        }, () => _announcement = null, DrawingFrameOptions.CancelWhenHidden);
    }
}
