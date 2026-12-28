using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Notifies registered render surfaces when WinUI mounts or closes their visual subtree.</summary>
internal static class WinUIWindowSurfaceLifetime
{
    private sealed record Callbacks(Action Mount, Action Retire);
    private static readonly ConditionalWeakTable<DependencyObject, Callbacks> Surfaces = new();

    internal static void Register(FrameworkElement view, Action mount, Action retire)
        => Surfaces.Add(view, new(mount, retire));

    internal static void Unregister(FrameworkElement view) => Surfaces.Remove(view);

    internal static void Mounted(FrameworkElement root) => Notify(root, static callbacks => callbacks.Mount());

    internal static void Retire(FrameworkElement root) => Notify(root, static callbacks => callbacks.Retire());

    private static void Notify(DependencyObject root, Action<Callbacks> notify)
    {
        // Disconnecting a surface can remove overlays and other native children.
        // Capture the callbacks before changing the tree.
        var pending = new List<Callbacks>();
        Collect(root, pending);
        foreach (var callbacks in pending) notify(callbacks);
    }

    private static void Collect(DependencyObject node, List<Callbacks> pending)
    {
        var childCount = VisualTreeHelper.GetChildrenCount(node);
        for (var index = 0; index < childCount; index++)
            Collect(VisualTreeHelper.GetChild(node, index), pending);
        if (Surfaces.TryGetValue(node, out var callbacks)) pending.Add(callbacks);
    }
}
