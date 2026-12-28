using System.Diagnostics;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.HotReload;

namespace HotReloadTests;

public sealed partial class ReloadTests
{
    public sealed class PageModel { public string Text { get; set; } = "initial"; }
    private delegate IDisposable RegisterGenerated(HotReloadService service, DrawingDecorator host,
        PageModel model, Action<DrawingScrollViewer, PageModel> initialize, string? key);

    private const string PageMarkup = """
        <DrawingScrollViewer xmlns="http://www.microsugar.com/mxui"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Name="scroll" Height="250">
            <DrawingStack>
                <DrawingTextBox x:Name="editor" Text="initial" Height="40" />
                <DrawingTextBlock x:Name="readonly" Text="selectable text" IsSelectable="True" />
                <DrawingBorder Height="3000" />
            </DrawingStack>
        </DrawingScrollViewer>
        """;

    private static Assembly CompileGeneratedPage(bool debug, string markup = PageMarkup, string? codeBehind = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-generated-page-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "Page.mxaml");
            var output = Path.Combine(directory, "Page.g.cs");
            var context = Path.Combine(directory, "types.txt");
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(DrawingElement).Assembly.Location).Append(typeof(HotReloadService).Assembly.Location)
                .Where(path => debug || path != typeof(HotReloadService).Assembly.Location).Distinct().ToArray();
            File.WriteAllText(source, markup);
            File.WriteAllLines(context, references.Select(path => "R|" + path));
            Assert.AreEqual(0, DrawingCompilerDriver.Run([source, "-", output, "Example", "Page", "", "", "", context]));
            var options = new CSharpParseOptions(preprocessorSymbols: debug ? ["MXUI_HOT_RELOAD", "DEBUG"] : []);
            var trees = new List<SyntaxTree> { CSharpSyntaxTree.ParseText(File.ReadAllText(output), options) };
            if (codeBehind is not null) trees.Add(CSharpSyntaxTree.ParseText(codeBehind, options));
            var compilation = CSharpCompilation.Create("GeneratedPage" + Guid.NewGuid().ToString("N"), trees,
                references.Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
            Assert.IsTrue(emitted.Success, string.Join('\n', emitted.Diagnostics));
            return Assembly.Load(bytes.ToArray());
        }
        finally { Directory.Delete(directory, true); }
    }

    private static RegisterGenerated Registration(Assembly assembly) => assembly.GetType("Example.Page")!
        .GetMethods().Single(method => method.Name == "RegisterHotReload" && method.IsGenericMethodDefinition)
        .MakeGenericMethod(typeof(PageModel)).CreateDelegate<RegisterGenerated>();

    [TestMethod]
    public async Task GeneratedRegistrationPreservesModelFocusSelectionAndScrollWithCustomInitialization()
    {
        var register = Registration(CompileGeneratedPage(debug: true));
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null);
            using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            var model = new PageModel(); var initialized = 0;
            DrawingScrollViewer scroll = null!; DrawingTextBox editor = null!;
            using var page = register(service, host, model, (root, value) =>
            {
                Assert.AreSame(model, value); Assert.AreSame(model, root.DataContext);
                scroll = root; editor = DrawingTree.GetNameScope(root)!.Find<DrawingTextBox>("editor")!;
                editor.Text = value.Text; initialized++;
            }, null);
            using var tracked = service.TrackScene(scene);
            scene.Arrange(new Rect(0, 0, 900, 600)); host.Measure(900, 600); host.Arrange(new Rect(0, 0, 900, 600)); scene.UpdateLayout();
            editor.Text = "user edited"; Assert.IsTrue(editor.SetSemanticSelection(9, 2));
            Assert.IsTrue(scene.RestoreLogicalFocus(editor)); scroll.ScrollTo(500);
            var offset = scroll.VerticalOffset; Assert.IsTrue(offset > 0);
            var old = host.Child; var oldEditor = editor;
            var watch = Stopwatch.StartNew();
            for (var index = 0; index < 20; index++) Refresh(service);
            watch.Stop();
            Console.WriteLine($"20 generated page replacements: {watch.Elapsed.TotalMilliseconds:F1} ms; budget 2500 ms");
            Assert.IsTrue(old!.IsDisposed); Assert.IsTrue(oldEditor.IsDisposed);
            Assert.AreEqual(21, initialized); Assert.AreSame(model, host.Child!.DataContext);
            Assert.AreEqual("user edited", editor.Text); Assert.AreEqual(2, editor.SemanticTextState.Caret);
            Assert.AreEqual(9, editor.Selection.End); Assert.AreSame(editor, scene.FocusedElement);
            Assert.AreEqual(offset, scroll.VerticalOffset);
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromMilliseconds(2500), $"20 generated page replacements: {watch.Elapsed.TotalMilliseconds:F1} ms");
        });
    }

    [TestMethod]
    public async Task GeneratedInitializerFailureDisposesNewDeclarationsAndRetainsTheLivePage()
    {
        var register = Registration(CompileGeneratedPage(debug: true));
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var scene = new DrawingScene(null); using var service = new HotReloadService(dispatcher);
            var host = new DrawingDecorator(); scene.Children.Add(host);
            var fail = false; DrawingScrollViewer? candidate = null; DrawingTextBox? editor = null;
            using var page = register(service, host, new PageModel(), (root, _) =>
            {
                if (!fail) return;
                candidate = root; editor = DrawingTree.GetNameScope(root)!.Find<DrawingTextBox>("editor");
                throw new InvalidOperationException("initializer failed");
            }, "failure-test");
            using var tracked = service.TrackScene(scene);
            var previous = host.Child; fail = true;
            var result = service.ReloadAsync().GetAwaiter().GetResult();
            Assert.IsFalse(result.Succeeded); Assert.AreSame(previous, host.Child); Assert.IsFalse(previous!.IsDisposed);
            Assert.IsTrue(candidate!.IsDisposed); Assert.IsTrue(editor!.IsDisposed);
            fail = false; Refresh(service); Assert.AreNotSame(previous, host.Child); Assert.IsTrue(previous.IsDisposed);
        });
    }

    [TestMethod]
    public void GeneratedCreationWithoutHotReloadReferencesSupportsModelAndInitializer()
    {
        var assembly = CompileGeneratedPage(debug: false); var type = assembly.GetType("Example.Page")!;
        Assert.IsFalse(type.GetMethods().Any(method => method.Name == "RegisterHotReload"));
        Assert.IsFalse(assembly.GetReferencedAssemblies().Any(reference => reference.Name == "Mxui.HotReload"));
        var create = type.GetMethods().Single(method => method.Name == "CreateWithContext" && method.IsGenericMethodDefinition)
            .MakeGenericMethod(typeof(PageModel))
            .CreateDelegate<Func<PageModel, Action<DrawingScrollViewer, PageModel>?, DrawingScrollViewer>>();
        var model = new PageModel(); var initialized = false;
        using var root = create(model, (page, value) => { Assert.AreSame(value, page.DataContext); initialized = true; });
        Assert.IsTrue(initialized); Assert.AreSame(model, root.DataContext);
        var plain = type.GetMethod("CreateInitialized", [typeof(Action<DrawingScrollViewer>)])!
            .CreateDelegate<Func<Action<DrawingScrollViewer>, DrawingScrollViewer>>();
        using var withoutModel = plain(page => page.Height = 350);
        Assert.AreEqual(350d, withoutModel.Height);
    }

    [TestMethod]
    public async Task GeneratedCodeBehindRegistrationDoesNotRequireAParameterlessConstructor()
    {
        var assembly = CompileGeneratedPage(true, """
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Page">
                <DrawingTextBox x:Name="editor" />
            </DrawingUserControl>
            """, """
            namespace Example;
            public partial class Page
            {
                public Page(string model) { InitializeModule(); DataContext = model; editor.Text = model; }
            }
            public static class Entry
            {
                public static System.IDisposable Register(MicroSugar.Mxui.HotReload.HotReloadService reload,
                    MicroSugar.Mxui.DrawControls.DrawingDecorator host, string model) =>
                    Page.RegisterHotReload(reload, host, () => new Page(model));
            }
            """);
        Assert.IsNull(assembly.GetType("Example.Page")!.GetConstructor(Type.EmptyTypes));
        var register = assembly.GetType("Example.Entry")!.GetMethod("Register")!
            .CreateDelegate<Func<HotReloadService, DrawingDecorator, string, IDisposable>>();
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var service = new HotReloadService(dispatcher); using var host = new DrawingDecorator();
            var model = "same model"; using var lease = register(service, host, model);
            var previous = host.Child; Refresh(service);
            Assert.IsTrue(previous!.IsDisposed); Assert.AreSame(model, host.Child!.DataContext);
            var editor = DrawingTree.GetNameScope(host.Child)!.Find<DrawingTextBox>("editor")!;
            Assert.AreEqual(model, editor.Text);
        });
    }
}
