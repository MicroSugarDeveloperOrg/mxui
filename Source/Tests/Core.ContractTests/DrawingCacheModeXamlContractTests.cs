using System.ComponentModel;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCacheModeXamlContractTests
{
    private const string Prefix = "<DrawingBorder xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">";
    private static readonly Dictionary<string, DrawingXamlObjectSymbol> Objects = new()
    { ["DrawingBorder"] = new("global::MicroSugar.Mxui.DrawControls.DrawingBorder", DrawingXamlContentKind.Content, ["CacheMode"]) };
    private static readonly Dictionary<string, DrawingCssPropertySymbol> Properties = new()
    { ["CacheMode"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.CacheModeProperty", DrawingCssValueKind.CacheMode, true) };
    private static string Tree(string xaml, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources = null) =>
        DrawingXamlObjectCompiler.Compile(xaml, "Generated", "CacheFactory", Objects, Properties, bindingSources: sources);

    private static Func<DrawingBorder> Factory(string source) => Factory<DrawingBorder>(source);
    private static Func<T> Factory<T>(string source, string type = "Generated.CacheFactory")
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat([typeof(DrawingBorder).Assembly.Location, typeof(BindableObject).Assembly.Location, typeof(DrawingCacheModeXamlContractTests).Assembly.Location])
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CacheXaml" + Guid.NewGuid().ToString("N"), [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var bytes = new MemoryStream(); var result = compilation.Emit(bytes);
        Assert.IsTrue(result.Success, string.Join("\n", result.Diagnostics));
        return System.Reflection.Assembly.Load(bytes.ToArray()).GetType(type)!
            .GetMethod("Create", Type.EmptyTypes)!.CreateDelegate<Func<T>>();
    }

    [TestMethod]
    public void StaticFactoryConstructsTypedImmutableCacheOptions()
    {
        var source = Tree(Prefix + """
            <DrawingBorder.CacheMode><BitmapCache RenderAtScale="1.5" EnableClearType="True">
              <BitmapCache.SnapsToDevicePixels><x:Boolean>True</x:Boolean></BitmapCache.SnapsToDevicePixels>
            </BitmapCache></DrawingBorder.CacheMode></DrawingBorder>
            """);
        using var border = Factory(source)(); var cache = (BitmapCache)border.CacheMode!;
        Assert.AreEqual(1.5, cache.RenderAtScale); Assert.IsTrue(cache.EnableClearType); Assert.IsTrue(cache.SnapsToDevicePixels);
        Assert.AreEqual(DrawingCompositionCacheMode.Commands, DrawingComposition.GetCacheMode(border), "Element CacheMode must not change composition command caching.");
        Assert.IsFalse(source.Contains("Reflection", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("BitmapCache", true)] [DataRow("None", false)] [DataRow("{x:Null}", false)]
    public void AttributeShorthandAndNullCompileToTheElementProperty(string value, bool enabled)
    {
        using var border = Factory(Tree($"<DrawingBorder xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" CacheMode=\"{value}\" />"))();
        Assert.AreEqual(enabled, border.CacheMode is BitmapCache);
    }

    [TestMethod]
    public void BoundCacheModeFollowsReplacementAndNull()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Cache"] = new("global::MicroSugar.Mxui.ContractTests.DrawingCacheModeXamlContractTests.Settings", "Cache", DrawingCssValueKind.CacheMode, IsNullable: true) };
        var factory = Factory(Tree("<DrawingBorder xmlns=\"urn:mxui:drawing\" CacheMode=\"{Binding Cache}\" />", sources));
        using var border = factory(); var model = new Settings(); border.DataContext = model;
        var first = new BitmapCache { RenderAtScale = 2 }; model.Cache = first; Assert.AreSame(first, border.CacheMode);
        model.Cache = null; Assert.IsNull(border.CacheMode);
        var next = new BitmapCache(); model.Cache = next; Assert.AreSame(next, border.CacheMode);
    }
    public sealed class Settings : INotifyPropertyChanged
    {
        private CacheMode? _cache;
        public CacheMode? Cache { get => _cache; set { _cache = value; PropertyChanged?.Invoke(this, new(nameof(Cache))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void LocalResourcesAndDynamicResourcesCanReplaceTheSettings()
    {
        var code = Tree(Prefix + """
            <DrawingBorder.Resources><BitmapCache x:Key="cache" RenderAtScale="2" /></DrawingBorder.Resources>
            <DrawingBorder.CacheMode>{DynamicResource cache}</DrawingBorder.CacheMode></DrawingBorder>
            """);
        using var border = Factory(code)(); Assert.AreEqual(2d, ((BitmapCache)border.CacheMode!).RenderAtScale);
        var next = new BitmapCache { RenderAtScale = 3 }; border.Resources["cache"] = next; Assert.AreSame(next, border.CacheMode);
        var statically = Tree(Prefix + """
            <DrawingBorder.Resources><BitmapCache x:Key="cache" /></DrawingBorder.Resources>
            <DrawingBorder.CacheMode>{StaticResource cache}</DrawingBorder.CacheMode></DrawingBorder>
            """);
        using var other = Factory(statically)(); Assert.IsInstanceOfType<BitmapCache>(other.CacheMode);
    }

    [TestMethod]
    [DataRow("<BitmapCache RenderAtScale='0' />")] [DataRow("<BitmapCache RenderAtScale='-1' />")]
    [DataRow("<BitmapCache RenderAtScale='16.1' />")] [DataRow("<BitmapCache RenderAtScale='NaN' />")]
    [DataRow("<BitmapCache RenderAtScale='Infinity' />")] [DataRow("<BitmapCache EnableClearType='yes' />")]
    [DataRow("<BitmapCache Unknown='1' />")] [DataRow("<BitmapCache RenderAtScale='1'><BitmapCache.RenderAtScale>2</BitmapCache.RenderAtScale></BitmapCache>")]
    [DataRow("<BitmapCache><BitmapCache.EnableClearType><x:Double>1</x:Double></BitmapCache.EnableClearType></BitmapCache>")]
    [DataRow("<BitmapCache><DrawingBorder /></BitmapCache>")] [DataRow("<BitmapCache/><BitmapCache/>")]
    [DataRow("<BitmapCache xmlns='urn:wrong' />")] [DataRow("<BitmapCache x:Name='invalid' />")]
    [DataRow("<BitmapCache><BitmapCache.RenderAtScale>{Binding Scale}</BitmapCache.RenderAtScale></BitmapCache>")]
    public void InvalidSettingsFailDuringXamlCompilation(string cache)
        => Assert.Throws<FormatException>(() => Tree(Prefix + "<DrawingBorder.CacheMode>" + cache + "</DrawingBorder.CacheMode></DrawingBorder>"));

    [TestMethod]
    public void DuplicateAndWrongPropertyAssignmentsAreRejected()
    {
        Assert.Throws<FormatException>(() => Tree(Prefix.Replace(">", " CacheMode='BitmapCache'>") +
            "<DrawingBorder.CacheMode><BitmapCache /></DrawingBorder.CacheMode></DrawingBorder>"));
        var invalid = BuiltInCompilerMetadataContractTests.Compile("<DrawingBorder xmlns='urn:mxui:drawing'><DrawingBorder.Width><BitmapCache /></DrawingBorder.Width></DrawingBorder>");
        Assert.AreNotEqual(0, invalid.Code);
    }

    [TestMethod]
    [DataRow("<StyleSheet xmlns='urn:mxui:drawing-style' xmlns:d='using:MicroSugar.Mxui.DrawControls'><Style Selector='DrawingBorder'><Setter Property='CacheMode'><d:BitmapCache RenderAtScale='2'/></Setter></Style></StyleSheet>")]
    [DataRow("<ControlTemplate xmlns='urn:mxui:drawing-template' xmlns:d='urn:mxui:drawing' TargetType='DrawingButton'><d:DrawingBorder CacheMode='BitmapCache'/></ControlTemplate>")]
    [DataRow("<ControlTemplate xmlns='urn:mxui:drawing-template' xmlns:d='urn:mxui:drawing' TargetType='DrawingButton'><d:DrawingBorder CacheMode='{TemplateBinding CacheMode}'/></ControlTemplate>")]
    [DataRow("<ResourceDictionary xmlns='urn:mxui:drawing-resources' xmlns:d='using:MicroSugar.Mxui.DrawControls' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><d:BitmapCache x:Key='cache' RenderAtScale='16'/></ResourceDictionary>")]
    [DataRow("<ControlTheme xmlns='urn:mxui:drawing-theme' xmlns:d='using:MicroSugar.Mxui.DrawControls' TargetType='DrawingBorder'><Setter Property='CacheMode'><d:BitmapCache /></Setter></ControlTheme>")]
    public void StylesTemplatesThemesAndStandaloneDictionariesUseTheSameValueContract(string xaml)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(xaml); Assert.AreEqual(0, result.Code, result.Errors);
        if (!xaml.Contains("TemplateBinding", StringComparison.Ordinal))
            StringAssert.Contains(result.Generated, "new global::MicroSugar.Mxui.DrawControls.BitmapCache");
        var value = Factory<object>(result.Generated, "Example.Generated")(); Assert.IsNotNull(value);
        if (value is DrawingControlTemplate template)
        {
            using var owner = new DrawingButton { Template = template, CacheMode = new BitmapCache { RenderAtScale = 2 } }; owner.ApplyTemplate();
            var root = (DrawingElement)owner.TemplateRoot!; Assert.IsInstanceOfType<BitmapCache>(root.CacheMode);
            if (xaml.Contains("TemplateBinding", StringComparison.Ordinal))
            {
                var next = new BitmapCache { RenderAtScale = 3 }; owner.CacheMode = next; Assert.AreSame(next, root.CacheMode);
                owner.CacheMode = null; Assert.IsNull(root.CacheMode);
            }
        }
    }

    [TestMethod]
    public void RealTypeDiscoveryFindsCacheModeWithoutConfusingTheAttachedProperty()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingBorder xmlns="http://www.microsugar.com/mxui" CacheMode="BitmapCache" DrawingComposition.CacheMode="None" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors); StringAssert.Contains(result.Generated, "DrawingElement.CacheModeProperty");
        StringAssert.Contains(result.Generated, "DrawingComposition.CacheModeProperty");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void GeneratedCacheDeclarationHasABoundedConstructionCost()
    {
        var create = Factory(Tree("<DrawingBorder xmlns='urn:mxui:drawing' CacheMode='BitmapCache' />"));
        var plain = Factory(Tree("<DrawingBorder xmlns='urn:mxui:drawing' />"));
        for (var i = 0; i < 50; i++) { create().Dispose(); plain().Dispose(); }
        var plainBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) plain().Dispose();
        var plainBytes = GC.GetAllocatedBytesForCurrentThread() - plainBefore;
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) { using var border = create(); Assert.IsInstanceOfType<BitmapCache>(border.CacheMode); }
        watch.Stop(); var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"Generated cache factory 1000x: {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} allocated bytes (CPU contract; includes element construction/disposal).");
        Console.WriteLine($"Plain factory allocated {plainBytes} bytes; cache declaration delta {(allocated - plainBytes) / 1000d:F1} bytes/element.");
        Assert.IsTrue(allocated - plainBytes < 2_048_000, "A cache declaration must not build an unbounded runtime parser/object graph.");
    }
}
