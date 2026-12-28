namespace MicroSugar.Mxui.DrawControls.Styles;

public static class AntDesignThemeRegistration
{
    public const string StyleKey = "mxui.ant-design";
    /// <summary>Use from shared App.OnConfigureApplication or from the host builder. Each app gets a fresh theme.</summary>
    public static ApplicationBuilder UseAntDesignTheme(this ApplicationBuilder builder, AntDesignSeed? seed = null,
        IThemeAlgorithm<AntDesignSeed>? algorithm = null)
        => builder.UseDrawingStyles(options => options.Register(StyleKey, _ => new AntDesignTheme(seed ?? AntDesignSeed.Default, algorithm)));
    public static AntDesignTheme GetAntDesignTheme(this IMxuiApplication app)
        => app.GetDrawingStyle<AntDesignTheme>(StyleKey);
}
