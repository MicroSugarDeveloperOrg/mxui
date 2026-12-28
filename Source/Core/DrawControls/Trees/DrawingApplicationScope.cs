using System.Collections.Specialized;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Connects a scene to an application without modifying its logical or visual ancestry.</summary>
internal sealed class DrawingApplicationScope : IDisposable
{
    private readonly DrawingScene _scene;
    private readonly IMxuiApplication _application;
    private readonly DrawingResourceDictionary _fallback = new();
    private readonly List<IDisposable> _leases = new();
    private readonly List<IDisposable> _subscriptions = new();
    private readonly object _themeToken = new();
    private bool _disposed, _refreshingStyles, _stylesPending;
    private readonly ISystemUiPreferences _preferences;
    private readonly ISystemThemeProvider _systemTheme;

    internal DrawingApplicationScope(DrawingScene scene, IMxuiApplication application)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Application.Attach", nameof(DrawingApplicationScope));
        _scene = scene;
        _application = application;
        _preferences = application.GetSystemUiPreferences();
        _systemTheme = application.SystemTheme;
        try
        {
            scene.SetValueFromProvider(Adaptive.EnvironmentProperty, AdaptiveEnvironment.ForApplication(application),
                BindableValuePriority.Theme, _themeToken);
            scene.Resources.MergedDictionaries.Insert(0, _fallback);
            _subscriptions.Add(new DrawingWeakCollectionSubscription<DrawingApplicationScope>(application.Styles, this, static (scope, sender, args) => scope.StylesChanged(sender, args)));
            _subscriptions.Add(new WeakEventSubscription<IMxuiApplication, DrawingApplicationScope>(application, this,
                static (source, handler) => source.RequestedThemeVariantChanged += handler, static (source, handler) => source.RequestedThemeVariantChanged -= handler, static (scope, sender, args) => scope.ThemeChanged(sender, args)));
            _subscriptions.Add(new WeakEventSubscription<ISystemThemeProvider, DrawingApplicationScope, ThemeChangedEventArgs>(_systemTheme, this,
                static (source, handler) => source.Changed += handler, static (source, handler) => source.Changed -= handler, static (scope, sender, args) => scope.SystemThemeChanged(sender, args)));
            _subscriptions.Add(new WeakEventSubscription<ISystemUiPreferences, DrawingApplicationScope, SystemUiPreferencesChangedEventArgs>(_preferences, this,
                static (source, handler) => source.Changed += handler, static (source, handler) => source.Changed -= handler, static (scope, sender, args) => scope.PreferencesChanged(sender, args)));
            if (application is IDrawingUiPreferencePolicyHost policy) _subscriptions.Add(new WeakEventSubscription<IDrawingUiPreferencePolicyHost, DrawingApplicationScope>(policy, this,
                static (source, handler) => source.DrawingUiPreferencePolicyChanged += handler, static (source, handler) => source.DrawingUiPreferencePolicyChanged -= handler, static (scope, sender, args) => scope.PreferencesChanged(sender, args)));
            if (application is IDrawingMotionPolicyHost motion) _subscriptions.Add(new WeakEventSubscription<IDrawingMotionPolicyHost, DrawingApplicationScope>(motion, this,
                static (source, handler) => source.DrawingAnimationsEnabledChanged += handler, static (source, handler) => source.DrawingAnimationsEnabledChanged -= handler, static (scope, sender, args) => scope.PreferencesChanged(sender, args)));
            if (application is IDrawingVisualPolicyHost visual) _subscriptions.Add(new WeakEventSubscription<IDrawingVisualPolicyHost, DrawingApplicationScope>(visual, this,
                static (source, handler) => source.DrawingVisualPolicyChanged += handler, static (source, handler) => source.DrawingVisualPolicyChanged -= handler, static (scope, sender, args) => scope.VisualPolicyChanged(sender, args)));
            RefreshTheme(); RefreshPreferences(); RefreshVisualPolicy(); RefreshStyles();
            if (DrawingSoftKeyboardRegistration.TryAttach(scene, application) is { } softKeyboard) _subscriptions.Add(softKeyboard);
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(Dispose); cleanup.ThrowIfAny(); throw;
        }
    }

    private void StylesChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshStyles();
    private void ThemeChanged(object? sender, EventArgs e) => RefreshTheme();
    private void PreferencesChanged(object? sender, EventArgs e)
    { if (_disposed) return; if (_application.Dispatcher.IsInvokeRequired) _application.Dispatcher.Invoke(RefreshPreferences); else RefreshPreferences(); }
    private void VisualPolicyChanged(object? sender, EventArgs e)
    { if (_disposed) return; if (_application.Dispatcher.IsInvokeRequired) _application.Dispatcher.Invoke(RefreshVisualPolicy); else RefreshVisualPolicy(); }
    private void RefreshVisualPolicy()
    {
        if (!_disposed && !_scene.IsDisposed)
            _scene.SetApplicationVisualPolicy((_application as IDrawingVisualPolicyHost)?.DrawingRoundedCornersEnabled != false,
                (_application as IDrawingVisualPolicyHost)?.DrawingEffectsEnabled != false);
    }
    private void RefreshPreferences()
    {
        if (_disposed || _scene.IsDisposed) return;
        var policy = (_application as IDrawingUiPreferencePolicyHost)?.DrawingUiPreferencePolicy ?? DrawingUiPreferencePolicy.None;
        var preference = _preferences.Current;
        using var update = _scene.BeginUpdate();
        _scene.SetApplicationAnimationsEnabled((_application as IDrawingMotionPolicyHost)?.DrawingAnimationsEnabled != false);
        _scene.SetValueFromProvider(DrawingElement.IsReducedMotionPreferredProperty, (policy & DrawingUiPreferencePolicy.ReducedMotion) != 0 && preference.ReducedMotion == true, BindableValuePriority.Theme, _themeToken);
        _scene.SetValueFromProvider(DrawingElement.SystemTextScaleProperty, (policy & DrawingUiPreferencePolicy.TextScale) != 0 ? preference.TextScaleFactor ?? 1d : 1d, BindableValuePriority.Theme, _themeToken);
        _scene.SetValueFromProvider(DrawingElement.IsHighContrastPreferredProperty, (policy & DrawingUiPreferencePolicy.ContrastStates) != 0 && preference.Contrast == SystemContrastPreference.More, BindableValuePriority.Theme, _themeToken);
        _scene.SetValueFromProvider(DrawingElement.IsForcedColorsPreferredProperty, (policy & DrawingUiPreferencePolicy.ContrastStates) != 0 && preference.ForcedColors == true, BindableValuePriority.Theme, _themeToken);
    }
    private void SystemThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        if (_disposed) return;
        if (_application.Dispatcher.IsInvokeRequired) _application.Dispatcher.Invoke(RefreshTheme);
        else RefreshTheme();
    }

    private void RefreshTheme()
    {
        if (_disposed || _scene.IsDisposed) return;
        // Inheritance can refresh hundreds of theme/resource setters. Publish
        // their final state before notifying input, semantics and the host once.
        using var update = _scene.BeginUpdate();
        using var styles = DrawingStyles.BeginUpdate();
        _scene.SetValueFromProvider(DrawingElement.ThemeVariantProperty,
            _application.ActualThemeVariant.Key, BindableValuePriority.Theme, _themeToken);
        _scene.RefreshNativeHostThemes();
    }

    private void RefreshStyles()
    {
        if (_disposed || _scene.IsDisposed) return;
        if (_refreshingStyles) { _stylesPending = true; return; }
        _refreshingStyles = true;
        try
        {
            var remaining = 8;
            do
            {
                _stylesPending = false; RefreshStylesCore();
                if (_disposed || _scene.IsDisposed) return;
            } while (_stylesPending && --remaining > 0);
            if (_stylesPending) throw new InvalidOperationException("Style scope changes did not converge.");
        }
        finally { _refreshingStyles = false; }
    }
    private void RefreshStylesCore()
    {
        if (_disposed || _scene.IsDisposed) return;
        var cleanup = new DrawingNotificationBatch();
        var retired = _leases.ToArray(); _leases.Clear();
        foreach (var lease in retired.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose);
        cleanup.ThrowIfAny();
        if (_disposed || _scene.IsDisposed) return;
        var styles = _application.Styles.ToArray();
        var desired = new List<DrawingResourceDictionary>();
        foreach (var style in styles)
        {
            if (style is null) throw new ArgumentException("Application styles cannot contain null.");
            if (style.Resources is { } resources) desired.Add(resources);
        }
        desired.Add(_application.Resources);
        for (var index = 0; index < desired.Count; index++)
        {
            if (index < _fallback.MergedDictionaries.Count && ReferenceEquals(_fallback.MergedDictionaries[index], desired[index])) continue;
            var existing = _fallback.MergedDictionaries.IndexOf(desired[index]);
            if (existing >= 0) _fallback.MergedDictionaries.RemoveAt(existing);
            _fallback.MergedDictionaries.Insert(index, desired[index]);
        }
        while (_fallback.MergedDictionaries.Count > desired.Count)
            _fallback.MergedDictionaries.RemoveAt(_fallback.MergedDictionaries.Count - 1);
        try
        {
            foreach (var style in styles)
            {
                if (_disposed || _scene.IsDisposed) return;
                var lease = style.Attach(_scene, applicationScope: true);
                if (_disposed || _scene.IsDisposed) { lease.Dispose(); return; }
                _leases.Add(lease);
            }
        }
        catch (Exception error)
        {
            cleanup.Run(() => throw error);
            var failed = _leases.ToArray(); _leases.Clear();
            foreach (var lease in failed.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose);
            cleanup.ThrowIfAny();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var cleanup = new DrawingNotificationBatch();
        foreach (var subscription in _subscriptions) cleanup.Run(subscription.Dispose);
        _subscriptions.Clear();
        var retired = _leases.ToArray(); _leases.Clear();
        foreach (var lease in retired.AsEnumerable().Reverse()) cleanup.Run(lease.Dispose);
        cleanup.Run(() => _scene.Resources.MergedDictionaries.Remove(_fallback));
        cleanup.Run(() => _fallback.MergedDictionaries.Clear());
        if (!_scene.IsDisposed)
        {
            cleanup.Run(() => _scene.SetApplicationAnimationsEnabled(true));
            cleanup.Run(() => _scene.SetApplicationVisualPolicy(true, true));
            foreach (var property in new BindableProperty[] { DrawingElement.IsReducedMotionPreferredProperty, DrawingElement.SystemTextScaleProperty,
                DrawingElement.IsHighContrastPreferredProperty, DrawingElement.IsForcedColorsPreferredProperty })
                cleanup.Run(() => _scene.ClearValueFromProvider(property, _themeToken));
            cleanup.Run(() => _scene.ClearValueFromProvider(DrawingElement.ThemeVariantProperty, _themeToken));
            cleanup.Run(() => _scene.ClearValueFromProvider(Adaptive.EnvironmentProperty, _themeToken));
        }
        cleanup.ThrowIfAny();
    }
}
