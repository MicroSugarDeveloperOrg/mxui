namespace MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles;

/// <summary>Ant Design appearance for <see cref="DrawingTreeDataGrid"/>; reads the <c>antd.*</c> tokens of the Ant Design theme.</summary>
public sealed class AntDesignTreeDataGridTheme : IDrawingPassiveLayoutStyle
{
    public DrawingResourceDictionary Resources { get; } = DrawingTreeDataGridResources.Create();

    public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
    {
        var styles = new DrawingStyles();
        styles.Resources.MergedDictionaries.Add(Resources);
        return styles.Attach(root, applicationScope, scopeDepth);
    }
}

public static class AntDesignTreeDataGridThemeRegistration
{
    public static ApplicationBuilder UseAntDesignTreeDataGrid(this ApplicationBuilder builder)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UseDrawingStyles(options => options.Register("mxui.ant-design.tree-data-grid", _ => new AntDesignTreeDataGridTheme()));
}
