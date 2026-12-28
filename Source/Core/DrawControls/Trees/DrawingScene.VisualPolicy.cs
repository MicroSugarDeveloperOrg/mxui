using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    public static readonly BindableProperty<DrawingScene, bool> RoundedCornersEnabledProperty =
        BindableProperty<DrawingScene, bool>.Create(nameof(RoundedCornersEnabled), true,
            propertyChanged: static (scene, _, _) => scene.RefreshVisualPolicy());
    public static readonly BindableProperty<DrawingScene, bool> EffectsEnabledProperty =
        BindableProperty<DrawingScene, bool>.Create(nameof(EffectsEnabled), true,
            propertyChanged: static (scene, _, _) => scene.RefreshVisualPolicy());
    public bool RoundedCornersEnabled { get => GetValue(RoundedCornersEnabledProperty); set => SetValue(RoundedCornersEnabledProperty, value); }
    public bool EffectsEnabled { get => GetValue(EffectsEnabledProperty); set => SetValue(EffectsEnabledProperty, value); }
    private bool _applicationRoundedCornersEnabled = true, _applicationEffectsEnabled = true;
    internal void SetApplicationVisualPolicy(bool corners, bool effects)
    {
        _applicationRoundedCornersEnabled = corners;
        _applicationEffectsEnabled = effects;
        RefreshVisualPolicy();
    }
    private void RefreshVisualPolicy()
    {
        using var update = BeginUpdate();
        SetValue(AreRoundedCornersEnabledKey, RoundedCornersEnabled && _applicationRoundedCornersEnabled);
        SetValue(AreEffectsEnabledKey, EffectsEnabled && _applicationEffectsEnabled);
        if (!AreEffectsEnabled)
        {
            _boxShadowCache?.Clear();
            if (_glassInputs is { Count: > 0 })
            {
                foreach (var glass in _glassInputs.Keys) glass.CachedBackdrop = null;
                _glassInputs.Clear();
            }
        }
    }
}
