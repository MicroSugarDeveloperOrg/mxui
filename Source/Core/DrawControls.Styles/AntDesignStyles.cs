namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>
/// Optional Ant Design-inspired default appearance for drawing controls. Nothing is installed by
/// DrawControls itself; applications opt in per subtree and may shadow any token in local resources.
/// </summary>
public static class AntDesignStyles
{
    private static readonly DrawingDataTemplate TextBoxMenu = new(static _ => CreateMenu(true));
    private static readonly DrawingDataTemplate TextBlockMenu = new(static _ => CreateMenu(false));

    private static DrawingContextMenu CreateMenu(bool editable)
    {
        var menu = new DrawingContextMenu();
        if (editable) menu.Items.Add(new DrawingMenuItem { Command = Input.ApplicationCommands.Cut });
        menu.Items.Add(new DrawingMenuItem { Command = Input.ApplicationCommands.Copy });
        if (editable)
        {
            menu.Items.Add(new DrawingMenuItem { Command = Input.ApplicationCommands.Paste });
            menu.Items.Add(new DrawingSeparator());
        }
        menu.Items.Add(new DrawingMenuItem { Command = Input.ApplicationCommands.SelectAll });
        return menu;
    }

    /// <summary>Create an independent token dictionary so applications can customize a single installation.</summary>
    public static DrawingResourceDictionary CreateResources()
    {
        DrawingResourceDictionary resources;
        using (Rendering.RenderPerformanceDiagnostics.Begin("Theme.Defaults.Create", nameof(AntDesignStyles)))
            resources = AntDesignResources.Create();
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Theme.Defaults.Install", nameof(AntDesignStyles));
        // Preserve the public dictionary's local-token/indexer and ThemeDictionaries contract.
        // The palette remains authored/generated once; flatten its installation, not its source.
        var palette = resources.MergedDictionaries[0];
        foreach (var entry in palette) resources[entry.Key] = entry.Value;
        foreach (var variant in palette.ThemeDictionaries) resources.ThemeDictionaries.Add(variant.Key, variant.Value);
        resources.MergedDictionaries.RemoveAt(0);
        resources["TextBox.ContextMenu"] = TextBoxMenu;
        resources["TextBlock.ContextMenu"] = TextBlockMenu;
        resources["DataGrid.DistinctEditor"] = AntDistinctEditor.Selection;
        resources["DataGrid.DistinctMatchesEditor"] = AntDistinctEditor.Matches;
        resources["antd.touch-target.android"] = 48d;
        resources["antd.touch-target.ios"] = 44d;
        resources["antd.touch-target.coarse"] = 44d;
        resources["antd.touch-target.compact"] = 48d;
        foreach (var entry in new DrawingThemeTokenMapper().Map(AntDesignMetrics.Default.Tokens(), ThemeVariant.Light)) resources[entry.Key] = entry.Value;
        return resources;
    }

    /// <summary>Install tokens and type-keyed control themes until the returned lease is disposed.</summary>
    public static IDisposable Attach(DrawingElement root)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
        var resources = CreateResources();
        root.Resources.MergedDictionaries.Add(resources);
        IDisposable? metrics = null;
        try { metrics = RootMetricStyles().AttachScope(root); return new Lease(root, resources, metrics); }
        catch { metrics?.Dispose(); root.Resources.MergedDictionaries.Remove(resources); throw; }
    }
    internal static DrawingStyleSheet RootMetricStyles() => new([new(DrawingStyleSelector.Scope,
        [new(DrawingElement.FontSizeProperty, new DrawingStyleResourceReference(AntDesignTokens.FontSize.Name))], MicroSugar.Mxui.Data.BindableValuePriority.Theme)]);

    private sealed class Lease : IDisposable
    {
        private DrawingElement? _root;
        private readonly DrawingResourceDictionary _resources;
        private IDisposable? _metrics;
        internal Lease(DrawingElement root, DrawingResourceDictionary resources, IDisposable metrics)
        { _root = root; _resources = resources; _metrics = metrics; }
        public void Dispose()
        {
            var root = _root;
            if (root is null) return;
            _root = null;
            _metrics?.Dispose(); _metrics = null;
            root.Resources.MergedDictionaries.Remove(_resources);
        }
    }
}
