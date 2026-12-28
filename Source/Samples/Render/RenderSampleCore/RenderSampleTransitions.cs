using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Backend-independent transitions generated from XAML with optional CSS state setters.</summary>
public partial class RenderSampleTransitions
{
    private AnimationGroup? _playback;
    public RenderSampleTransitions()
    {
        InitializeModule();
        StartPlayback.Click += (_, _) =>
        {
            ReleasePlayback();
            if (VisualRoot is not DrawingScene scene) { PlaybackStatus.Text = "Waiting for scene mount."; return; }
            _playback = new(scene.Animations.StartRotation(PlaybackTarget, new DrawingRotationTimeline(0, Math.PI * 2, TimeSpan.FromSeconds(2), repeatCount: 0)),
                scene.Animations.Start(PlaybackTarget, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(1, .4, TimeSpan.FromSeconds(1), repeatCount: 0, autoReverse: true)));
            PlaybackStatus.Text = "Looping angle + opacity; layout remains unchanged.";
        };
        PausePlayback.Click += (_, _) => { if (_playback is not { } group) return; if (group.IsPaused) group.Resume(); else group.Pause(); PlaybackStatus.Text = group.IsPaused ? "Paused; no continuous frame requests." : "Resumed."; };
        SeekPlayback.Click += (_, _) => { _playback?.Seek(TimeSpan.FromSeconds(1)); PlaybackStatus.Text = "Seek to 1 second (rotation 180 degrees)."; };
        SpeedPlayback.Click += (_, _) => { if (_playback is not { } group) return; group.SpeedRatio = group.SpeedRatio == 1 ? 2 : 1; PlaybackStatus.Text = $"Speed: {group.SpeedRatio}x."; };
        CancelPlayback.Click += (_, _) => { ReleasePlayback(); PlaybackStatus.Text = "Canceled; original values restored."; };
        ToggleXamlTimeline.Click += (_, _) =>
        {
            if (XamlTimelineTarget.StyleClasses.Contains("timeline-enabled")) XamlTimelineTarget.StyleClasses.Remove("timeline-enabled");
            else XamlTimelineTarget.StyleClasses.Add("timeline-enabled");
        };
        // 3D card: the sliders drive the Rotate3DTransform; the button inside stays clickable on the projected plane.
        if (FlipTarget.RenderTransformSource is MicroSugar.Mxui.Rendering.Rotate3DTransform flip)
        {
            void Update() { flip.AngleY = FlipAngleY.Value; flip.AngleX = FlipAngleX.Value; FlipStatus.Text = $"AngleY {FlipAngleY.Value:0}, AngleX {FlipAngleX.Value:0}"; }
            FlipAngleY.ValueChanged += (_, _) => Update(); FlipAngleX.ValueChanged += (_, _) => Update();
        }
        FlipButton.Click += (_, _) => FlipStatus.Text = "Clicked the projected button.";
        // A full turn of the card as a timeline animation: published to the platform compositor when it projects exactly
        // (the button stays clickable on the presented plane), otherwise played on the shared clock. The status shows which.
        XamlFlip.Click += (_, _) =>
        {
            if (FlipTarget.StyleClasses.Contains("xaml-flip")) FlipTarget.StyleClasses.Remove("xaml-flip");
            else FlipTarget.StyleClasses.Add("xaml-flip");
        };
        FlipPlay.Click += (_, _) =>
        {
            if (VisualRoot is not DrawingScene scene || FlipTarget.RenderTransformSource is not MicroSugar.Mxui.Rendering.Rotate3DTransform flip) return;
            var from = flip.AngleY;
            var turn = DrawingStyleAnimation.ForProjection(MicroSugar.Mxui.Rendering.Rotate3DTransform.AngleYProperty,
                new DrawingDoubleKeyframeTimeline(new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, from + 360) },
                    TimeSpan.FromSeconds(1.2), easing: DrawingEasing.EaseInOut)).WithFillMode(DrawingAnimationFillMode.None);
            // A new flip replaces the previous session; unloading the card ends it (framework-owned lifetime).
            var session = scene.Decorations.StartSubtree(FlipTarget, new[] { turn });
            void Show(object? sender, EventArgs args) => FlipStatus.Text = $"Flip: {session.Route} / {session.State}. {session.Reason}";
            session.StateChanged += Show; Show(null, EventArgs.Empty);
        };
        // The flip only changes the projection: the cached subtree is replayed instead of repainted while the sliders move.
        // Blend card: cycle the cyan square's blend mode over the yellow backdrop.
        var blendModes = new[] { MicroSugar.Mxui.Rendering.DrawingBlendMode.Multiply, MicroSugar.Mxui.Rendering.DrawingBlendMode.Screen,
            MicroSugar.Mxui.Rendering.DrawingBlendMode.Difference, MicroSugar.Mxui.Rendering.DrawingBlendMode.SourceOver };
        var blendIndex = 0;
        NextBlendMode.Click += (_, _) => { blendIndex = (blendIndex + 1) % blendModes.Length; BlendSquare.BlendMode = blendModes[blendIndex]; BlendStatus.Text = blendModes[blendIndex].ToString(); };
        Unloaded += (_, _) => ReleasePlayback(); Disposed += (_, _) => ReleasePlayback();
        var transitions = LocalMotion.Transitions;
        var alternate = false;
        ChangeMotion.Click += (_, _) =>
        {
            alternate = !alternate;
            LocalMotion.Background = new SolidColorBrush(alternate ? Color.FromRgb(0x52, 0xc4, 0x1a) : Color.FromRgb(0x16, 0x77, 0xff));
            LocalMotion.Margin = alternate ? new Thickness(12, 0, 0, 0) : Thickness.Zero;
            // MotionStatus binds this non-animated source; its own Transitions animates the binding write.
            LocalMotion.Opacity = alternate ? 0.5 : 1;
        };
        EnableMotion.Click += (_, _) =>
        {
            LocalMotion.Transitions = LocalMotion.Transitions is null ? transitions : null;
            MotionStatus.Text = LocalMotion.Transitions is null ? "Disabled; base values revealed." : "Enabled; rapid changes retarget.";
        };
    }
    private void ReleasePlayback() { _playback?.Dispose(); _playback = null; }
}
