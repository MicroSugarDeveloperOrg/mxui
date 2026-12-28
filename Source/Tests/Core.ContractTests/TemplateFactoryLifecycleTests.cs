using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

[TestClass, DoNotParallelize]
public sealed class TemplateFactoryLifecycleTests
{
    [TestMethod]
    public void GeneratedFactoriesReleaseOwnedElementsAndPreserveExceptions()
    {
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingBorder"] = new("global::MicroSugar.Mxui.DrawControls.DrawingBorder", DrawingXamlContentKind.None, ["Width"]),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl", DrawingXamlContentKind.Content, [],
                "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty", ContentNullable: true)
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double) };
        var xaml = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingContentControl\"><d:DrawingPanel>" +
            string.Concat(Enumerable.Repeat("<d:DrawingBorder Width=\"37\" />", 12)) + "</d:DrawingPanel></ControlTemplate>";
        var source = DrawingXamlTemplateCompiler.Compile(xaml, "Probe", "Factory", objects, properties);
        Check(source.Contains("Factory.Construct") && source.Contains("Factory.Properties") && source.Contains("Factory.Attach"), "Missing factory phases");

        Assembly CompileAssembly(bool diagnostics, string code)
        {
            var tree = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Preview,
                preprocessorSymbols: diagnostics ? ["MXUI_FACTORY_DIAGNOSTICS"] : []));
            var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Concat(new[] { typeof(DrawingPanel).Assembly.Location, typeof(RenderPerformanceDiagnostics).Assembly.Location,
                    typeof(MicroSugar.Mxui.IView).Assembly.Location }).Distinct();
            var compilation = CSharpCompilation.Create("Factory" + Guid.NewGuid().ToString("N"), [tree],
                paths.Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
            using var stream = new MemoryStream();
            var result = compilation.Emit(stream);
            Check(result.Success, string.Join("\n", result.Diagnostics.Where(item => item.Severity == DiagnosticSeverity.Error)));
            return Assembly.Load(stream.ToArray());
        }

        DrawingControlTemplate Compile(bool diagnostics, string code) =>
            (DrawingControlTemplate)CompileAssembly(diagnostics, code).GetType("Probe.Factory")!.GetMethod("Create")!.Invoke(null, null)!;

        // Exercise both object/page-factory emission and exceptional ownership cleanup.
        foreach (var enabled in new[] { false, true })
        {
            var regular = DrawingXamlObjectCompiler.Compile("<DrawingBorder xmlns=\"urn:mxui:drawing\" Width=\"37\" />",
                "Probe", "Factory", objects, properties);
            using var root = (DrawingBorder)CompileAssembly(enabled, regular).GetType("Probe.Factory")!.GetMethod("Create")!.Invoke(null, null)!;
            Check(root.Width == 37, "Object factory changed property initialization");
            var faultyObjects = new Dictionary<string, DrawingXamlObjectSymbol> {
                ["ThrowingBorder"] = new("global::ProbeSupport.ThrowingBorder", DrawingXamlContentKind.None, ["Fault"]) };
            var faultyProperties = new Dictionary<string, DrawingCssPropertySymbol> {
                ["Fault"] = new("global::ProbeSupport.ThrowingBorder.FaultProperty", DrawingCssValueKind.Boolean) };
            var faulty = DrawingXamlObjectCompiler.Compile("<ThrowingBorder xmlns=\"urn:mxui:drawing\" Fault=\"true\" />",
                "Probe", "Factory", faultyObjects, faultyProperties);
            try
            {
                CompileAssembly(enabled, faulty).GetType("Probe.Factory")!.GetMethod("Create")!.Invoke(null, null);
                throw new InvalidOperationException("Expected factory failure");
            }
            catch (TargetInvocationException error)
            {
                Check(error.InnerException is InvalidOperationException { Message: "factory failure" }, "Probe hid the original factory exception");
                Check(ProbeSupport.ThrowingBorder.Last?.IsDisposed == true, "Failed factory left its generated node alive");
            }
            faultyObjects["DrawingContentControl"] = objects["DrawingContentControl"];
            var failedTemplate = DrawingXamlTemplateCompiler.Compile(
                "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingContentControl\"><d:ThrowingBorder Fault=\"true\" /></ControlTemplate>",
                "Probe", "Factory", faultyObjects, faultyProperties);
            using var failedOwner = new DrawingContentControl { Theme = null };
            try
            {
                failedOwner.Template = Compile(enabled, failedTemplate);
                failedOwner.ApplyTemplate();
                throw new InvalidOperationException("Expected template contribution failure");
            }
            catch (InvalidOperationException error)
            {
                Check(error.Message == "factory failure", "Template contribution changed the original failure");
                Check(ProbeSupport.ThrowingBorder.Last?.IsDisposed == true, "Failed contribution retained its generated root");
            }
        }

        var normal = Compile(false, source);
        var unreserved = Compile(false, source.Replace("List<global::MicroSugar.Mxui.DrawControls.IDrawingElement>(13)", "List<global::MicroSugar.Mxui.DrawControls.IDrawingElement>()"));

        var measured = Compile(true, source);
        var samples = new List<RenderPerformanceSample>();
        RenderPerformanceDiagnostics.AllocationCounter = GC.GetAllocatedBytesForCurrentThread;
        void Exercise(DrawingControlTemplate template)
        {
            using var owner = new DrawingContentControl { Theme = null, Template = template };
            owner.ApplyTemplate();
            Check(owner.TemplateRoot is DrawingPanel panel && panel.Children.Count == 12 && panel.Children.All(child => ((DrawingElement)child).Width == 37),
                "Generated factory changed structure or property initialization");
        }
        using (RenderPerformanceDiagnostics.Subscribe(samples.Add)) Exercise(normal);
        Check(!samples.Any(item => item.Stage.StartsWith("Factory.")), "Disabled generated probes executed");
        samples.Clear();
        using (RenderPerformanceDiagnostics.Subscribe(samples.Add)) Exercise(measured);
        Check(samples.Any(item => item.Stage == "Factory.Construct") && samples.Any(item => item.Stage == "Factory.Attach") &&
            samples.Any(item => item.Stage == "Factory.Properties"), "Enabled generated probes did not execute");
        var switches = 0;
        using (RenderPerformanceDiagnostics.Subscribe(item => { if (item.Subject == "switch-test") switches++; }))
        {
            var tracker = new RenderPerformanceDiagnostics.FactoryPhases("switch-test");
            tracker.Switch("one"); tracker.Switch("one"); tracker.Switch("two"); tracker.Dispose(); tracker.Dispose(); tracker.Switch("three");
        }
        Check(switches == 2, "Repeated phase or disposal published duplicate samples");

        // The opt-in path must preserve live TwoWay binding and generated-tree retirement.
        var bindingSource = DrawingXamlTemplateCompiler.Compile(xaml.Replace("Width=\"37\"", "Width=\"{Binding Width, Mode=TwoWay}\""),
            "Probe", "Factory", objects, properties,
            bindingSources: new Dictionary<string, DrawingXamlBindingSourceSymbol> {
                ["Width"] = new("global::WidthModel", "Width", DrawingCssValueKind.Double, IsWritable: true) });
        foreach (var enabled in new[] { false, true })
        {
            var model = new WidthModel { Width = 41 };
            DrawingElement child;
            using (var owner = new DrawingContentControl { Theme = null, DataContext = model, Template = Compile(enabled, bindingSource) })
            {
                owner.ApplyTemplate(); child = (DrawingElement)((DrawingPanel)owner.TemplateRoot!).Children[0];
                Check(child.Width == 41, "Initial binding failed");
                model.Width = 52; Check(child.Width == 52, "Source notification failed");
                child.Width = 63; Check(model.Width == 63, "TwoWay writeback failed");
                child.ClearValue(DrawingElement.WidthProperty); // Withdraw the explicit local override before checking template-priority updates.
                using var host = new DrawingPanel { Theme = null };
                host.Children.Add(owner); host.Children.Remove(owner); host.Children.Add(owner);
                model.Width = 74; Check(child.Width == 74, "Remount lost binding");
                host.Children.Remove(owner);
            }
            Check(child.IsDisposed, "Generated subtree was not retired");
            model.Width = 85;
        }

        // RebuildOnce is intentionally destructive for RefreshItems/Reset; indexed changes retain unaffected rows.
        var rows = new ObservableCollection<object> { new(), new(), new() };
        var factories = 0;
        using (var control = new DrawingItemsControl { Theme = null,
            ItemTemplate = new DrawingDataTemplate(_ => { factories++; return new DrawingBorder { Theme = null }; }), ItemsSource = rows })
        {
            var first = control.ItemContainers[0];
            var before = factories; rows.Add(new());
            Check(ReferenceEquals(first, control.ItemContainers[0]) && factories == before + 1, "Add rebuilt unaffected containers");
            rows.Move(0, 2);
            Check(ReferenceEquals(first, control.ItemContainers[2]) && factories == before + 1, "Move recreated retained content");
            control.RefreshItems();
            Check(first.IsDisposed && !ReferenceEquals(first, control.ItemContainers[2]), "RefreshItems lost explicit recreate semantics");
        }
        long Allocations(DrawingControlTemplate template)
        {
            for (var i = 0; i < 10; i++) Exercise(template);
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 95; i++) Exercise(template);
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
        var capacityBaseline = Allocations(unreserved);
        var capacityUpdated = Allocations(normal);
        Check(capacityBaseline - capacityUpdated >= 95 * 120, "Known-size factory tracking did not reduce allocation");
    }
}

public sealed class WidthModel : System.ComponentModel.INotifyPropertyChanged
{
    private double _width;
    public double Width { get => _width; set { if (_width == value) return; _width = value; PropertyChanged?.Invoke(this, new(nameof(Width))); } }
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

namespace ProbeSupport
{
public sealed class ThrowingBorder : DrawingBorder
{
    public static ThrowingBorder? Last;
    public static readonly MicroSugar.Mxui.Data.BindableProperty<ThrowingBorder, bool> FaultProperty =
        MicroSugar.Mxui.Data.BindableProperty<ThrowingBorder, bool>.Create("Fault", false,
            propertyChanged: static (_, _, value) => { if (value) throw new InvalidOperationException("factory failure"); });
    public ThrowingBorder() => Last = this;
}

}
