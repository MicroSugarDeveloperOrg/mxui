using System.Runtime.CompilerServices;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Context = Android.Content.Context;

namespace MicroSugar.Mxui.Android;

/// <summary>Refresh native defaults in place; do not recreate the Activity, edit
/// system configuration, or write theme colors to the virtual view's local values.</summary>
internal static class AndroidNativeAppearance
{
    private static readonly ConditionalWeakTable<IMxuiApplication, AndroidNativeThemeRegistry> Registries = new();
    internal sealed record TextDefaults(Drawable? Background, ColorStateList? BackgroundTint, ColorStateList Text,
        ColorStateList? Hint, int TextColor);
    private static IDisposable Subscribe(Action<ThemeVariant> apply)
    {
        var app = MxuiApplication.SharedApplication;
        if (app is null) return EmptyLease.Instance;
        return Registries.GetValue(app, static value => new(value)).Register(apply);
    }
    private static ContextThemeWrapper ContextFor(Context context, ThemeVariant variant) => new(context,
        Equals(variant, ThemeVariant.Dark) ? global::Android.Resource.Style.ThemeMaterial : global::Android.Resource.Style.ThemeMaterialLight);
    internal static IDisposable BindText(TextView view, Action<TextDefaults> apply) => Subscribe(variant => {
        if (view.Handle == 0 || view.Context is not { } context) return;
        using var themed = ContextFor(context, variant);
        using TextView probe = view is EditText ? new EditText(themed) : view is global::Android.Widget.Button ? new global::Android.Widget.Button(themed) : new TextView(themed);
        var background = probe.Background?.GetConstantState()?.NewDrawable(themed.Resources, themed.Theme) ?? probe.Background;
        var tint = probe.BackgroundTintList;
        // Material Button colors its shape inside the ripple Drawable. Its View
        // tint may be null even though the background is theme tinted. Resolve
        // that default explicitly so restoring after a local brush also works.
        if (tint is null && probe is global::Android.Widget.Button)
        {
            using var attributes = themed.ObtainStyledAttributes(new[] { global::Android.Resource.Attribute.ColorButtonNormal });
            try { tint = attributes.GetColorStateList(0); }
            finally { attributes.Recycle(); }
        }
        var text = probe.TextColors ?? ColorStateList.ValueOf(new global::Android.Graphics.Color(probe.CurrentTextColor));
        apply(new(background, tint, text, probe.HintTextColors, probe.CurrentTextColor));
        view.RefreshDrawableState(); view.Invalidate();
    });
    internal static void ApplyBackground(TextView view, Drawable? background, ColorStateList? tint)
    {
        // Calling setBackgroundTintList(null) is an explicit request to remove
        // tint, including intrinsic Drawable tint. Do not manufacture that state
        // when the native default simply has no View-level tint.
        if (tint is not null || view.BackgroundTintList is not null) view.BackgroundTintList = tint;
        view.Background = background;
    }
    internal static IDisposable BindWindow(AndroidWindow window) => Subscribe(variant => {
        if (window.Context is not { } context || window.Window is null) return;
        using var themed = ContextFor(context, variant);
        using var attributes = themed.ObtainStyledAttributes(new[] { global::Android.Resource.Attribute.WindowBackground });
        try
        {
            var original = attributes.GetDrawable(0);
            var background = original?.GetConstantState()?.NewDrawable(themed.Resources, themed.Theme) ?? original;
            window.UpdateNativeThemeBackground(background, !Equals(variant, ThemeVariant.Dark));
        }
        finally { attributes.Recycle(); }
    });
    private sealed class EmptyLease : IDisposable
    { internal static readonly EmptyLease Instance = new(); public void Dispose() { } }
}
