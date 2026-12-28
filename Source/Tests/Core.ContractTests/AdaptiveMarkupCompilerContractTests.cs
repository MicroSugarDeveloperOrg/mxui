using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Markups;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class AdaptiveMarkupCompilerContractTests
{
    [TestMethod]
    public void PlatformIdiomInteractionAndWidthGenerateTypedLazyBranches()
    {
        var result = Compile("""
            <DrawingStack xmlns="urn:mxui:drawing"
                Orientation="{OnPlatform Default=Horizontal, Android=Vertical, IOS=Vertical}"
                Spacing="{OnWidth Breakpoint=600, Default=8, Below=4, AtOrAbove=12}">
              <DrawingBorder Padding="{OnIdiom Default=8, Phone='12,16', Tablet=20}"/>
              <DrawingTextBlock Text="{OnInteraction Default='Pointer default', Touch='Touch, input'}"
                  Foreground="{OnPlatform Default=Black, Browser=#804EC9B0}"/>
            </DrawingStack>
            """);
        AssertSuccessful(result);
        StringAssert.Contains(result.Generated, "AdaptiveValue<global::MicroSugar.Mxui.Orientation>");
        StringAssert.Contains(result.Generated, "AdaptiveCase<global::MicroSugar.Mxui.Thickness>");
        StringAssert.Contains(result.Generated, "AdaptiveIdiom.Phone");
        StringAssert.Contains(result.Generated, "AdaptiveInteraction.Touch");
        StringAssert.Contains(result.Generated, "maxWidth: 600");
        StringAssert.Contains(result.Generated, "minWidth: 600");
        StringAssert.Contains(result.Generated, "() => \"Touch, input\"");
        StringAssert.Contains(result.Generated, "Color.FromArgb(128, 78, 201, 176)");
    }

    [TestMethod]
    [DataRow("<Styles xmlns='urn:mxui:application'><Style Selector='DrawingButton'><Setter Property='Padding' Value='{OnIdiom Default=8, Phone=16}'/></Style></Styles>")]
    [DataRow("<ControlTheme xmlns='urn:mxui:drawing-theme' TargetType='DrawingButton'><Setter Property='Padding' Value='{OnIdiom Default=8, Phone=16}'/></ControlTheme>")]
    [DataRow("<Styles xmlns='urn:mxui:application'><Style Selector='DrawingButton'><Setter Property='Padding'><Setter.Value>{OnIdiom Default=8, Phone=16}</Setter.Value></Setter></Style></Styles>")]
    [DataRow("<ControlTemplate xmlns='urn:mxui:drawing-template' xmlns:d='urn:mxui:drawing' TargetType='DrawingButton'><d:DrawingBorder Padding='{OnIdiom Default=8, Phone=16}'/></ControlTemplate>")]
    [DataRow("<ControlTemplate xmlns='urn:mxui:drawing-template' xmlns:d='urn:mxui:drawing' TargetType='DrawingButton'><d:DrawingBorder><d:DrawingBorder.Padding>{OnIdiom Default=8, Phone=16}</d:DrawingBorder.Padding></d:DrawingBorder></ControlTemplate>")]
    public void StyleThemeAndTemplateUseExistingLifetimeAndPriorityPaths(string xaml)
    {
        var result = Compile(xaml);
        AssertSuccessful(result);
        StringAssert.Contains(result.Generated, "AdaptiveValue<global::MicroSugar.Mxui.Thickness>");
        StringAssert.Contains(result.Generated, xaml.StartsWith("<ControlTemplate", StringComparison.Ordinal)
            ? "context.SetFactory" : "DrawingStyleSetter");
    }

    [TestMethod]
    [DataRow("<Window xmlns='urn:mxui:native' Title='{OnPlatform Default=Default, Linux=Linux}'/>")]
    [DataRow("<Window xmlns='using:MicroSugar.Mxui'><Window.Title>{OnPlatform Default=Default, Linux=Linux}</Window.Title></Window>")]
    [DataRow("<Window xmlns='urn:mxui:native' xmlns:r='urn:mxui:render' xmlns:d='urn:mxui:drawing'><r:DrawingContentView Width='{OnPlatform Default=400, Windows=640}'><d:DrawingScene/></r:DrawingContentView></Window>")]
    [DataRow("<Window xmlns='urn:mxui:native' xmlns:r='urn:mxui:render' xmlns:d='urn:mxui:drawing'><r:DrawingContentView><r:DrawingContentView.Width>{OnPlatform Default=400, Windows=640}</r:DrawingContentView.Width><d:DrawingScene/></r:DrawingContentView></Window>")]
    public void NativeMixedPropertiesRetainLiveBindableDeclarations(string xaml)
    {
        var result = Compile(xaml);
        AssertSuccessful(result);
        StringAssert.Contains(result.Generated, "BindableValueSubscription.ApplyLocal");
        StringAssert.Contains(result.Generated, "AdaptiveValue<");
    }

    [TestMethod]
    [DataRow("DrawingBorder", "urn:mxui:drawing", "Padding", "{OnWidth Breakpoint=600, Default=4, AtOrAbove=12}")]
    [DataRow("Window", "urn:mxui:native", "Title", "{OnIdiom Default=Default, Tablet=Tablet}")]
    public void DiscoveredAttachedScopesCompileForDrawingAndNativeTargets(string type, string ns, string property, string choice)
    {
        var previous = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized();
        try
        {
        var result = Compile("<" + type + " xmlns='" + ns + "' xmlns:ui='using:MicroSugar.Mxui' " +
            "ui:Adaptive.Platform='Windows' ui:Adaptive.Idiom='Tablet' ui:Adaptive.Interaction='Pointer' " +
            "ui:Adaptive.ViewportWidth='640' " + property + "=\"" + choice + "\"/>");
        AssertSuccessful(result);
        foreach (var name in new[] { "Platform", "Idiom", "Interaction", "ViewportWidth" })
            StringAssert.Contains(result.Generated, "global::MicroSugar.Mxui.Adaptive." + name + "Property");
        StringAssert.Contains(result.Generated, "global::MicroSugar.Mxui.AdaptiveIdiom.Tablet");
        using var inputs = new Inputs();
        var target = inputs.CreateRuntime(result.Generated);
        using var lifetime = (IDisposable)target;
        Assert.AreEqual(AdaptivePlatform.Windows, Adaptive.GetPlatform(target));
        Assert.AreEqual(AdaptiveIdiom.Tablet, Adaptive.GetIdiom(target));
        Assert.AreEqual(AdaptiveInteraction.Pointer, Adaptive.GetInteraction(target));
        Assert.AreEqual(640d, Adaptive.GetViewportWidth(target));
        if (target is DrawingBorder border) Assert.AreEqual(new Thickness(12), border.Padding);
        else Assert.AreEqual("Tablet", ((Window)target).Title);
        }
        finally { MxuiApplication.SharedApplication = previous!; }
    }

    [TestMethod]
    public void ResourceAndTemplateReferencesStayInsideSelectedBranchFactories()
    {
        var drawing = Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing"
                Text="{OnPlatform Default=Default, Windows={StaticResource windowsCaption}, Browser={DynamicResource browserCaption}}"/>
            """);
        AssertSuccessful(drawing);
        StringAssert.Contains(drawing.Generated, "DrawingStyleValueFactory.StaticResource(\"windowsCaption\")");
        StringAssert.Contains(drawing.Generated, "DrawingStyleValueFactory.DynamicResource(\"browserCaption\")");
        Assert.IsFalse(drawing.Generated.Contains("MicroSugar.Mxui.Markups", StringComparison.Ordinal),
            "Built-in drawing conditional resources must not require the optional markup library.");
        Assert.IsFalse(drawing.Generated.Contains("MarkupRuntime.Resource<", StringComparison.Ordinal),
            "Resources must not resolve while constructing an unselected branch.");
        var template = Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" TargetType="DrawingButton">
              <Setter Property="Template" Value="{OnPlatform Default={StaticResource defaultTemplate}, Browser={StaticResource browserTemplate}}"/>
            </ControlTheme>
            """);
        AssertSuccessful(template);
        StringAssert.Contains(template.Generated, "DrawingStyleValueFactory.StaticResource(\"defaultTemplate\")");
        var native = Compile("""
            <Window xmlns="urn:mxui:native" Title="{OnPlatform Default=Default, Windows={StaticResource caption}}"/>
            """);
        AssertSuccessful(native);
        StringAssert.Contains(native.Generated, ".WithRoot(this)");
    }

    [TestMethod]
    public void TypedResourceKeysArePreservedWithoutRuntimeReflection()
    {
        var result = Compile("""
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                Theme="{OnPlatform Default={x:Null}, Windows={StaticResource {x:Type DrawingButton}}}"/>
            """);
        AssertSuccessful(result);
        StringAssert.Contains(result.Generated, "DrawingStyleValueFactory.StaticResource(typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton))");
    }

    [TestMethod]
    public void ThirdPartyEnumsAndNullablePropertiesUseDiscoveredTargetKinds()
    {
        using var inputs = new Inputs();
        var result = Compile("""
            <e:AdaptiveCard xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                Density="{OnIdiom Default=Compact, Phone=Comfortable}"
                OptionalDensity="{OnInteraction Default={x:Null}, Touch=Comfortable}"
                OptionalCaption="{OnPlatform Default={x:Null}, Browser='Browser value'}"/>
            """, inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "AdaptiveValue<global::Example.CardDensity>");
        StringAssert.Contains(result.Generated, "AdaptiveValue<global::Example.CardDensity?>");
        StringAssert.Contains(result.Generated, "AdaptiveValue<string?>");
        StringAssert.Contains(result.Generated, "() => null");
    }

    [TestMethod]
    public void StaticMemberBranchesRemainLazyAndAreNeverExecutedDuringDiscovery()
    {
        var result = Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                Text="{OnPlatform Default=Default, Windows={x:Static e:Words.Caption}}"/>
            """);
        AssertSuccessful(result);
        StringAssert.Contains(result.Generated, "() => global::Example.Words.Caption");
    }

    [TestMethod]
    [DataRow("{OnPlatform Windows=Hello}")]
    [DataRow("{OnPlatform Hello, Default=World}")]
    [DataRow("{OnPlatform Default=Hello, Windows=One, Windows=Two}")]
    [DataRow("{OnPlatform Default=Hello, Win=One}")]
    [DataRow("{OnPlatform Default=Hello, Unknown=One}")]
    [DataRow("{OnIdiom Default=Hello, Windows=One}")]
    [DataRow("{OnInteraction Default=Hello, Pen=One}")]
    [DataRow("{OnWidth Default=Hello, Below=One}")]
    [DataRow("{OnWidth Breakpoint=0, Default=Hello, Below=One}")]
    [DataRow("{OnWidth Breakpoint=-1, Default=Hello, Below=One}")]
    [DataRow("{OnWidth Breakpoint=NaN, Default=Hello, Below=One}")]
    [DataRow("{OnWidth Breakpoint=600, Default=Hello, Above=One}")]
    [DataRow("{OnPlatform Default=Hello, Windows={Binding Caption}}")]
    [DataRow("{OnPlatform Default=Hello, Windows={OnIdiom Default=World, Phone=Hello}}")]
    public void InvalidConditionsAndUnsupportedNestingReportLocatedErrors(string expression)
    {
        var result = Compile("<DrawingTextBlock xmlns='urn:mxui:drawing' Text=\"" + expression + "\"/>");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "MXUI1003");
        StringAssert.Contains(result.Errors, "Input.mxaml(1,");
    }

    [TestMethod]
    public void InvalidTypedBranchFailsAtBuildTime()
    {
        var result = Compile("<DrawingBorder xmlns='urn:mxui:drawing' Padding='{OnPlatform Default=8, Windows=invalid}'/>");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "Thickness");
    }

    [TestMethod]
    public void NativeClrOnlyTargetReportsReactiveContractRequirement()
    {
        var result = Compile("<Window xmlns='urn:mxui:native' xmlns:e='using:Example'><e:NativeCard Hint='{OnPlatform Default=Default, Windows=Windows}'/></Window>");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "requires a registered BindableProperty");
    }

    [TestMethod]
    public void DrawingResourceBranchesAreLazyAndDynamicScopesRetarget()
    {
        var environment = new AdaptiveEnvironment(new(AdaptivePlatform.Windows, AdaptiveIdiom.Desktop, AdaptiveInteraction.Pointer));
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var target = new DrawingTextBlock { Theme = null };
        first.Resources["caption"] = "first"; second.Resources["caption"] = "second";
        first.Children.Add(target); Adaptive.SetEnvironment(target, environment);
        BindableValueSubscription.ApplyLocal(target, DrawingTextBlock.TextProperty,
            new AdaptiveValue<string>(() => "desktop",
                new(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), DrawingStyleValueFactory.DynamicResource("caption")),
                new(new AdaptiveCondition(idiom: AdaptiveIdiom.TV), DrawingStyleValueFactory.StaticResource("missing-unselected"))));
        Assert.AreEqual("desktop", target.Text);
        first.Resources["caption"] = "before selected"; Assert.AreEqual("desktop", target.Text);
        environment.Update(new(AdaptivePlatform.Android, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch));
        Assert.AreEqual("before selected", target.Text);
        first.Resources["caption"] = "live"; Assert.AreEqual("live", target.Text);
        first.Children.Remove(target); second.Children.Add(target); Assert.AreEqual("second", target.Text);
        first.Resources["caption"] = "old scope"; Assert.AreEqual("second", target.Text);
        environment.Update(new(AdaptivePlatform.Windows, AdaptiveIdiom.Desktop, AdaptiveInteraction.Pointer));
        second.Resources["caption"] = "retired"; Assert.AreEqual("desktop", target.Text);
        target.ClearValue(DrawingTextBlock.TextProperty);
        environment.Update(new(AdaptivePlatform.Android, AdaptiveIdiom.Phone, AdaptiveInteraction.Touch));
        Assert.IsNull(target.Text);
    }

    [TestMethod]
    public void DrawingDynamicResourcesObserveThemeTypeKeysAndLeaseDisposal()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingTextBlock { Theme = null };
        root.Children.Add(target);
        var key = typeof(DrawingButton);
        root.Resources[key] = "default";
        root.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary { [key] = "dark" };
        using var lease = BindableValueSubscription.Attach(target, DrawingTextBlock.TextProperty,
            DrawingStyleValueFactory.DynamicResource(key), BindableValuePriority.Theme);
        Assert.AreEqual("default", target.Text);
        root.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreEqual("dark", target.Text);
        root.Resources.ThemeDictionaries["dark"][key] = "changed"; Assert.AreEqual("changed", target.Text);
        root.Resources.ThemeDictionaries["dark"].Remove(key); Assert.AreEqual("default", target.Text);
        lease.Dispose(); Assert.IsNull(target.Text);
        root.Resources[key] = "after release"; Assert.IsNull(target.Text);
    }

    [TestMethod]
    public void DrawingConditionalResourcesBorrowTheirValues()
    {
        using var root = new DrawingPanel { Theme = null };
        using var target = new DrawingContentControl { Theme = null };
        var resource = new BorrowedResource(); root.Resources["borrowed"] = resource; root.Children.Add(target);
        var environment = new AdaptiveEnvironment(new(AdaptivePlatform.Android, AdaptiveIdiom.Phone));
        Adaptive.SetEnvironment(target, environment);
        var lease = BindableValueSubscription.Attach(target, DrawingContentControl.ContentProperty,
            new AdaptiveValue<object>(() => "desktop",
                new AdaptiveCase<object>(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), DrawingStyleValueFactory.DynamicResource("borrowed"))), BindableValuePriority.Theme);
        Assert.AreSame(resource, target.Content);
        environment.Update(new(AdaptivePlatform.Windows, AdaptiveIdiom.Desktop));
        Assert.AreEqual(0, resource.Disposals);
        environment.Update(new(AdaptivePlatform.Android, AdaptiveIdiom.Phone));
        lease.Dispose(); target.Dispose(); Assert.AreEqual(0, resource.Disposals);
    }

    private sealed class BorrowedResource : IDisposable
    { internal int Disposals; public void Dispose() => Disposals++; }

    private static (int Code, string Generated, string Errors) Compile(string xaml, string? context = null)
    {
        if (context is not null) return BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: context);
        // Match normal projects: native BindableProperty fields and third-party
        // value kinds come from source/reference metadata, never runtime reflection.
        using var inputs = new Inputs();
        return BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: inputs.Context);
    }

    private static void AssertSuccessful((int Code, string Generated, string Errors) result)
    {
        Assert.AreEqual(0, result.Code, result.Errors);
        using var inputs = new Inputs();
        inputs.AssertCompiles(result.Generated);
    }

    private sealed class Inputs : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "mxui-adaptive-markup-" + Guid.NewGuid().ToString("N"));
        private readonly string[] references;
        public string Context { get; }
        public Inputs()
        {
            Directory.CreateDirectory(root);
            references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(AdaptiveMarkupCompilerContractTests).Assembly.Location)
                .Concat([typeof(DrawingButton).Assembly.Location, typeof(MarkupValueFactory).Assembly.Location,
                    typeof(Window).Assembly.Location, typeof(AdaptiveValue<>).Assembly.Location,
                    typeof(MicroSugar.Mxui.Rendering.Hosting.DrawingContentView).Assembly.Location])
                .Distinct().ToArray();
            var source = Path.Combine(root, "Controls.cs");
            Context = Path.Combine(root, "types.txt");
            File.WriteAllText(source, Code);
            File.WriteAllLines(Context, references.Select(path => "R|" + path).Append("S|" + source));
        }
        public void AssertCompiles(string generated)
        {
            var errors = Compilation(generated).GetDiagnostics().Where(error => error.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.AreEqual(0, errors.Length, string.Join('\n', errors.Select(error => error.ToString())));
        }
        private CSharpCompilation Compilation(string generated) => CSharpCompilation.Create("AdaptiveGenerated" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Code), CSharpSyntaxTree.ParseText(generated)],
            references.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        public BindableObject CreateRuntime(string generated)
        {
            using var bytes = new MemoryStream();
            var emitted = Compilation(generated).Emit(bytes);
            Assert.IsTrue(emitted.Success, string.Join('\n', emitted.Diagnostics));
            var type = System.Reflection.Assembly.Load(bytes.ToArray()).GetType("Example.Generated", throwOnError: true)!;
            if (type.GetMethod("Create", Type.EmptyTypes) is { } create) return (BindableObject)create.Invoke(null, null)!;
            var instance = (BindableObject)Activator.CreateInstance(type)!;
            type.GetMethod("InitializeModule", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(instance, null);
            return instance;
        }
        public void Dispose() => Directory.Delete(root, recursive: true);
    }

    private const string Code = """
        #nullable enable
        using MicroSugar.Mxui.Data;
        using MicroSugar.Mxui.DrawControls;
        using MicroSugar.Mxui.Markup;
        namespace Example {
          [XamlValue("card-density")] public enum CardDensity { Compact, Comfortable }
          public class AdaptiveCard : DrawingBorder {
            public static readonly BindableProperty<AdaptiveCard, CardDensity> DensityProperty = BindableProperty<AdaptiveCard, CardDensity>.Create("Density", default);
            public CardDensity Density { get => GetValue(DensityProperty); set => SetValue(DensityProperty, value); }
            public static readonly BindableProperty<AdaptiveCard, CardDensity?> OptionalDensityProperty = BindableProperty<AdaptiveCard, CardDensity?>.Create("OptionalDensity", null);
            public CardDensity? OptionalDensity { get => GetValue(OptionalDensityProperty); set => SetValue(OptionalDensityProperty, value); }
            public static readonly BindableProperty<AdaptiveCard, string?> OptionalCaptionProperty = BindableProperty<AdaptiveCard, string?>.Create("OptionalCaption", null);
            public string? OptionalCaption { get => GetValue(OptionalCaptionProperty); set => SetValue(OptionalCaptionProperty, value); }
          }
          public class NativeCard : MicroSugar.Mxui.TextBlock { public string Hint { get; set; } = ""; }
          public static class Words { public static string Caption => throw new System.InvalidOperationException("Build must not execute a conditional branch"); }
        }
        """;
}
