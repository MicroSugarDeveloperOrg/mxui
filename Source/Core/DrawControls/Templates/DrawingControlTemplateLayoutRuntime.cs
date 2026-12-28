using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reuses the passive layout lifecycle without skipping arbitrary control hooks or template parts.</summary>
internal static class DrawingControlTemplateLayoutRuntime
{
    private static readonly (BindableProperty Owner, BindableProperty Text)[] Inherited =
    [
        (DrawingElement.FontFamilyProperty, DrawingElement.FontFamilyProperty),
        (DrawingElement.FontSizeProperty, DrawingElement.FontSizeProperty),
        (DrawingElement.SystemTextScaleProperty, DrawingElement.SystemTextScaleProperty),
        (DrawingElement.FontWeightProperty, DrawingElement.FontWeightProperty),
        (DrawingElement.FontStyleProperty, DrawingElement.FontStyleProperty),
        (DrawingTemplatedControl.ForegroundProperty, DrawingTextBlock.ForegroundProperty),
        (DrawingElement.FlowDirectionProperty, DrawingElement.FlowDirectionProperty)
    ];
    internal static bool CanUse(DrawingTemplatedControl owner)
    {
        var type = owner.GetType();
        if (type != typeof(DrawingButton) && type != typeof(DrawingContentControl) && type != typeof(DrawingTemplatedControl)) return false;
        if (!PlainScope(owner)) return false;
        if (DrawingTree.GetVisualTreeRoot(owner) is DrawingScene scene)
        {
            if (scene.ControlTemplateLayoutFeature is not null) return true;
            if (scene.HasLayoutSurface) return false;
        }
        return MxuiApplication.IsInitialized && RenderApplication.TryFor(MxuiApplication.SharedApplication, out var application) &&
            application!.SupportsControlTemplateLayout;
    }
    // Sharing is confined to direct siblings. Owner-specific styles/resources and alternate logical ancestry
    // must use real parts; common page/application resources remain available to the real prototype.
    private static bool PlainScope(DrawingTemplatedControl owner) =>
        (owner.ExistingStyles is null || owner.ExistingStyles.Count == 0) &&
        (owner.ExistingResources is null || owner.ExistingResources.Count == 0 && owner.ExistingResources.ExistingMergedDictionaries.All(owner.ThemeResourceScopes.Contains) && !owner.ExistingResources.HasThemeDictionaries) &&
        (owner.LogicalParent is null || ReferenceEquals(owner.LogicalParent, owner.VisualParent));
    internal static IDrawingElement Create(DrawingControlTemplate template, DrawingTemplatedControl owner)
        => owner.VisualParent is { } scope && CanUse(owner) && template.LayoutPlan!.Bindings.All(binding =>
                binding.SourceProperty is { } source && source.IsValidOwner(owner.GetType()))
            ? DrawingDataTemplateLayoutRuntime.Create(template.LayoutAdapter, owner, scope) : template.Create(owner);
    internal static bool Matches(DrawingDataTemplateLayoutPlan plan, IDrawingElement? prototype, DrawingTemplatedControl owner, IDrawingElement scope)
    {
        if (!ReferenceEquals(owner.VisualParent, scope) || !PlainScope(owner) ||
            prototype?.TemplatedParent is not DrawingTemplatedControl first || !PlainScope(first) ||
            !Equals(first.ActualThemeVariant, owner.ActualThemeVariant) ||
            !ThemeResources(first).SequenceEqual(ThemeResources(owner))) return false;
        foreach (var pair in Inherited)
        {
            var original = first.GetValue(pair.Owner); var current = owner.GetValue(pair.Owner);
            if (DrawingStyleSnapshot.SameValue(original, current) ||
                pair.Owner == DrawingElement.FontFamilyProperty && original is MicroSugar.Mxui.Typography.FontFamily family &&
                current is MicroSugar.Mxui.Typography.FontFamily other && family.Equals(other)) continue;
            for (var index = 0; index < plan.Nodes.Count; index++)
                if (plan.Nodes[index].ElementType == typeof(DrawingTextBlock) && !plan.Bindings.Any(binding =>
                    binding.Node == index && binding.Property == pair.Text && binding.SourceProperty == pair.Owner)) return false;
        }
        return true;
    }
    // Theme attachment creates one private wrapper per control around shared declaration dictionaries.
    // Compare those ordered declarations, never the wrapper identity or resource values.
    private static IEnumerable<DrawingResourceDictionary> ThemeResources(DrawingTemplatedControl owner) =>
        owner.ExistingResources?.ExistingMergedDictionaries.Where(owner.ThemeResourceScopes.Contains)
            .SelectMany(scope => scope.ExistingMergedDictionaries) ?? Enumerable.Empty<DrawingResourceDictionary>();
    internal static bool Observes(DrawingDataTemplateLayoutPlan plan, string? name) => string.IsNullOrEmpty(name) ||
        plan.Bindings.Any(binding => binding.SourceProperty?.Name == name) || Inherited.Any(pair => pair.Owner.Name == name);
}
