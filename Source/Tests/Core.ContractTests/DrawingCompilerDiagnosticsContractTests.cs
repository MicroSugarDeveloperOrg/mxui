using MicroSugar.Mxui.Drawing.Css.Compiler;
using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCompilerDiagnosticsContractTests
{
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    {
        ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton"
    };

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String),
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double)
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["content", "width"]),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.Content, [])
        };

    [TestMethod]
    public void CssStyleObjectTemplateAndIncludeUseStableDiagnosticCodes()
    {
        void HasCode(Action action, string code, string detail)
        {
            var error = Assert.ThrowsExactly<FormatException>(action);
            StringAssert.StartsWith(error.Message, code + ": ");
            StringAssert.Contains(error.Message, detail);
            Assert.AreEqual(code, error.Data["Mxui.DiagnosticCode"]);
        }

        HasCode(() => DrawingCssCompiler.Compile("Unknown { width: 1; }", "Generated", "Factory", Types, Properties),
            DrawingCompilerDiagnostics.Selector, "line 1, column 1");
        HasCode(() => DrawingCssCompiler.Compile("broken", "Generated", "Factory", Types, Properties),
            DrawingCompilerDiagnostics.Syntax, "CSS error at line 1");
        var cssPath = Path.GetFullPath(Path.Combine("fixtures", "main.mxcss"));
        HasCode(() => DrawingCssCompiler.Compile("broken", "Generated", "Factory", Types, Properties, cssPath),
            DrawingCompilerDiagnostics.Syntax, cssPath);
        HasCode(() => DrawingCssCompiler.Compile("DrawingButton { width: bad; }", "Generated", "Factory", Types, Properties),
            DrawingCompilerDiagnostics.Property, "CSS error at line 1");
        HasCode(() => DrawingCssCompiler.Compile("DrawingButton, { width: 1; }", "Generated", "Factory", Types, Properties),
            DrawingCompilerDiagnostics.Selector, "CSS error at line 1");
        HasCode(() => DrawingCssCompiler.Compile("DrawingButton { width: var(--missing, bad); }", "Generated", "Factory", Types, Properties),
            DrawingCompilerDiagnostics.Property, "Expected a CSS number");
        HasCode(() => DrawingXamlStyleCompiler.Compile(
            "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\"><Setter Property=\"width\" Value=\"bad\" /></Style></StyleSheet>",
            "Generated", "Factory", Types, Properties), DrawingCompilerDiagnostics.Property, "<Setter>");
        HasCode(() => DrawingXamlStyleCompiler.Compile(
            "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"Unknown\"><Setter Property=\"width\" Value=\"1\" /></Style></StyleSheet>",
            "Generated", "Factory", Types, Properties), DrawingCompilerDiagnostics.Selector, "<Style>.Selector");
        HasCode(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Missing}\" />",
            "Generated", "Factory", Objects, Properties), DrawingCompilerDiagnostics.Binding, "<DrawingButton>.content");
        HasCode(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" unknown=\"bad\" />",
            "Generated", "Factory", Objects, Properties), DrawingCompilerDiagnostics.Property, "<DrawingButton>.unknown");
        HasCode(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{StaticResource }\" />",
            "Generated", "Factory", Objects, Properties), DrawingCompilerDiagnostics.Resource, "<DrawingButton>.content");
        HasCode(() => DrawingXamlTemplateCompiler.Compile(
            "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" TargetType=\"DrawingContentControl\"><Unknown /></ControlTemplate>",
            "Generated", "Factory", Objects, Properties), DrawingCompilerDiagnostics.Template, "Unknown template element");
        var path = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        HasCode(() => DrawingXamlIncludeExpander.Expand("<broken", path,
            _ => throw new InvalidOperationException()), DrawingCompilerDiagnostics.Syntax, path);
        HasCode(() => DrawingXamlIncludeExpander.Expand(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><x:Include Source=\"../bad.mxaml\" /></DrawingButton>",
            path, _ => throw new InvalidOperationException()), DrawingCompilerDiagnostics.Include, "<x:Include>");
        HasCode(() => DrawingXamlIncludeExpander.Expand(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><x:Include Source=\"child.mxaml\" /></DrawingButton>",
            path, _ => "<broken"), DrawingCompilerDiagnostics.Include, "child.mxaml");
    }

    [TestMethod]
    public void CommandLineReportsMsBuildDiagnosticsWithOriginalLocations()
    {
        var compiler = BuiltCompiler.Value;
        Assert.IsTrue(File.Exists(compiler), $"Compiler executable is missing: {compiler}");
        var directory = Path.Combine(Path.GetTempPath(), "mxui-diagnostics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var manifest = Path.Combine(directory, "symbols.json");
            File.WriteAllText(manifest, """
                {
                  "types": { "DrawingButton": "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
                  "properties": { "width": { "field": "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", "kind": "Double" } },
                  "objects": { "DrawingButton": { "type": "global::MicroSugar.Mxui.DrawControls.DrawingButton", "content": "None", "properties": ["width"] } }
                }
                """);

            void Check(string fileName, string source, string code, string expectedPath, int line, int column)
            {
                var input = Path.Combine(directory, fileName);
                File.WriteAllText(input, source);
                var result = RunCompiler(compiler, input, manifest, Path.Combine(directory, "output.g.cs"));
                Assert.AreEqual(1, result.ExitCode, result.Error);
                StringAssert.StartsWith(result.Error, $"{expectedPath}({line},{column}): error {code}: ");
                Assert.IsFalse(File.Exists(Path.Combine(directory, "output.g.cs")));
            }

            var css = Path.Combine(directory, "bad.mxcss");
            Check("bad.mxcss", "\nUnknown { width: 1; }", DrawingCompilerDiagnostics.Selector, css, 2, 1);
            var xaml = Path.Combine(directory, "bad.mxaml");
            Check("bad.mxaml", "<DrawingButton xmlns=\"urn:mxui:drawing\" unknown=\"1\" />",
                DrawingCompilerDiagnostics.Property, xaml, 1, 41);
            var invalidBinding = "<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{Binding Path=Width..Value}\" />";
            Check("binding.mxaml", invalidBinding, DrawingCompilerDiagnostics.Binding,
                Path.Combine(directory, "binding.mxaml"), 1, invalidBinding.IndexOf("width=", StringComparison.Ordinal) + 1);
            var unsupportedMode = "<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{Binding Path=Size, Mode=Invalid}\" />";
            Check("mode.mxaml", unsupportedMode, DrawingCompilerDiagnostics.Binding,
                Path.Combine(directory, "mode.mxaml"), 1, unsupportedMode.IndexOf("width=", StringComparison.Ordinal) + 1);
            var style = "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"DrawingButton\"><Setter Property=\"width\" Value=\"bad\" /></Style></StyleSheet>";
            Check("style.mxaml", style, DrawingCompilerDiagnostics.Property,
                Path.Combine(directory, "style.mxaml"), 1, style.IndexOf("<Setter", StringComparison.Ordinal) + 2);
            var template = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" TargetType=\"DrawingButton\"><Unknown /></ControlTemplate>";
            Check("template.mxaml", template, DrawingCompilerDiagnostics.Template,
                Path.Combine(directory, "template.mxaml"), 1, template.IndexOf("<Unknown", StringComparison.Ordinal) + 2);
            Check("foreign.mxaml", "<c:Foreign xmlns:c=\"urn:unregistered\" />",
                DrawingCompilerDiagnostics.Syntax, Path.Combine(directory, "foreign.mxaml"), 1, 2);
            var included = Path.Combine(directory, "child.mxaml");
            File.WriteAllText(included, "<broken");
            Check("main.mxaml",
                "<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><x:Include Source=\"child.mxaml\" /></DrawingButton>",
                DrawingCompilerDiagnostics.Include, included, 1, 8);

            File.WriteAllText(manifest, "{");
            var config = RunCompiler(compiler, css, manifest, Path.Combine(directory, "output.g.cs"));
            Assert.AreEqual(1, config.ExitCode);
            StringAssert.StartsWith(config.Error, $"{manifest}(1,2): error {DrawingCompilerDiagnostics.Configuration}: ");

            File.WriteAllText(manifest, """
                { "types": { "DrawingButton": "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
                  "properties": { "width": { "field": "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", "kind": "Double" } } }
                """);
            File.WriteAllText(css, "DrawingButton { width: 12; }");
            var success = RunCompiler(compiler, css, manifest, Path.Combine(directory, "output.g.cs"));
            Assert.AreEqual(0, success.ExitCode, success.Error);
            Assert.AreEqual(string.Empty, success.Error);
            StringAssert.Contains(File.ReadAllText(Path.Combine(directory, "output.g.cs")), "class Factory");
        }
        finally
        {
            var tempRoot = Path.GetFullPath(Path.GetTempPath());
            var testDirectory = Path.GetFullPath(directory);
            Assert.IsTrue(Path.GetRelativePath(tempRoot, testDirectory).StartsWith("mxui-diagnostics-", StringComparison.Ordinal));
            if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MsBuildTargetReportsSourceErrorsAndSkipsUnchangedInputs(bool batching)
    {
        var compiler = BuiltCompiler.Value;
        var targets = RepositoryFile("Build/Mxui.Drawing.Style.targets");
        Assert.IsTrue(File.Exists(compiler));
        Assert.IsTrue(File.Exists(targets));
        var targetText = File.ReadAllText(targets);
        var compilerSources = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(targets)!, "..",
            "Source", "Tools", "Mxui.Drawing.Css.Compiler"));
        StringAssert.Contains(targetText, "Source/Tools/Mxui.Drawing.Css.Compiler/*.cs");
        StringAssert.Contains(targetText, "@(_MxuiCompilerSourceInputs)",
            "The source glob must participate in incremental generation inputs.");
        var directory = Path.Combine(Path.GetTempPath(), "mxui-targets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var css = Path.Combine(directory, "style.mxcss");
            var secondCss = Path.Combine(directory, "second.mxcss");
            var symbols = Path.Combine(directory, "symbols.json");
            var output = Path.Combine(directory, "style.g.cs");
            var secondOutput = Path.Combine(directory, "second.g.cs");
            var compilerInput = Path.Combine(directory, "compiler-input.cs");
            var xmlnsAssembly = Path.Combine(directory, "xmlns-map.dll");
            var project = Path.Combine(directory, "style.proj");
            File.WriteAllText(css, "Unknown { width: 1; }");
            File.WriteAllText(secondCss, "DrawingButton { width: 24; }");
            File.WriteAllText(compilerInput, "// compiler input marker");
            File.WriteAllText(xmlnsAssembly, "assembly dependency marker");
            File.WriteAllText(symbols, """
                { "types": { "DrawingButton": "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
                  "properties": { "width": { "field": "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", "kind": "Double" } } }
                """);
            File.WriteAllText(project, $"""
                <Project>
                  <PropertyGroup>
                    <DrawingStyleCompilerCommand>dotnet &quot;{compiler}&quot;</DrawingStyleCompilerCommand>
                    <MxuiStyleCompilerBatching>{batching.ToString().ToLowerInvariant()}</MxuiStyleCompilerBatching>
                    <DrawingStyleCompilerInputs>{compiler};{compilerInput}</DrawingStyleCompilerInputs>
                    <EnableDefaultMxuiItems>false</EnableDefaultMxuiItems>
                  </PropertyGroup>
                  <ItemGroup>
                    <ReferencePath Include="{typeof(object).Assembly.Location}" />
                    <MxuiStyleXmlnsAssembly Include="{xmlnsAssembly}" />
                    <MxuiCss Include="style.mxcss">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>{output}</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>Factory</ClassName>
                    </MxuiCss>
                    <MxuiCss Include="second.mxcss">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>{secondOutput}</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>SecondFactory</ClassName>
                    </MxuiCss>
                  </ItemGroup>
                  <Import Project="{targets}" />
                </Project>
                """);

            var failed = RunMsBuild(project);
            Assert.AreNotEqual(0, failed.ExitCode);
            StringAssert.Contains(failed.Output,
                $"{css}(1,1): error {DrawingCompilerDiagnostics.Selector}: ");
            Assert.IsFalse(File.Exists(output));

            File.WriteAllText(css, "DrawingButton { width: 12; }");
            var first = RunMsBuild(project);
            Assert.AreEqual(0, first.ExitCode, first.Output);
            Assert.IsTrue(File.Exists(output));
            Assert.IsTrue(File.Exists(secondOutput));
            var firstWrite = File.GetLastWriteTimeUtc(output);
            var secondWrite = File.GetLastWriteTimeUtc(secondOutput);

            var unchanged = RunMsBuild(project);
            Assert.AreEqual(0, unchanged.ExitCode, unchanged.Output);
            Assert.AreEqual(firstWrite, File.GetLastWriteTimeUtc(output),
                "Unchanged inputs must not rerun the compiler.");
            Assert.AreEqual(secondWrite, File.GetLastWriteTimeUtc(secondOutput));

            File.WriteAllText(css, "DrawingButton { width: 13; }");
            File.SetLastWriteTimeUtc(css, firstWrite.AddSeconds(2));
            var changedOneSource = RunMsBuild(project);
            Assert.AreEqual(0, changedOneSource.ExitCode, changedOneSource.Output);
            Assert.IsTrue(File.GetLastWriteTimeUtc(output) > firstWrite);
            if (!batching)
                Assert.AreEqual(secondWrite, File.GetLastWriteTimeUtc(secondOutput),
                    "An unrelated one-file invocation must not regenerate.");
            else
                Assert.IsTrue(File.GetLastWriteTimeUtc(secondOutput) > secondWrite,
                    "The build-time batch conservatively rebuilds its outputs; changed-input filtering is a watcher contract.");
            firstWrite = File.GetLastWriteTimeUtc(output);

            File.AppendAllText(symbols, " ");
            File.SetLastWriteTimeUtc(symbols, firstWrite.AddSeconds(2));
            var changedSymbols = RunMsBuild(project);
            Assert.AreEqual(0, changedSymbols.ExitCode, changedSymbols.Output);
            var afterSymbols = File.GetLastWriteTimeUtc(output);
            Assert.IsTrue(afterSymbols > firstWrite,
                "A changed symbol table must regenerate the output.");
            var secondAfterSymbols = File.GetLastWriteTimeUtc(secondOutput);
            Assert.IsTrue(secondAfterSymbols > secondWrite,
                "A shared symbol table must regenerate every dependent output.");

            var fragment = Path.Combine(directory, "fragment.mxaml");
            File.WriteAllText(fragment,
                "<Fragment xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml\" />");
            File.SetLastWriteTimeUtc(fragment, afterSymbols.AddSeconds(2));
            var changedXaml = RunMsBuild(project);
            Assert.AreEqual(0, changedXaml.ExitCode, changedXaml.Output);
            Assert.IsTrue(File.GetLastWriteTimeUtc(output) > afterSymbols,
                "A project XAML input must conservatively regenerate the output.");
            Assert.IsTrue(File.GetLastWriteTimeUtc(secondOutput) > secondAfterSymbols,
                "A project XAML input must regenerate every source batch.");

            var afterXaml = File.GetLastWriteTimeUtc(output);
            var secondAfterXaml = File.GetLastWriteTimeUtc(secondOutput);
            File.SetLastWriteTimeUtc(compilerInput, afterXaml.AddSeconds(2));
            var changedCompiler = RunMsBuild(project);
            Assert.AreEqual(0, changedCompiler.ExitCode, changedCompiler.Output);
            Assert.IsTrue(File.GetLastWriteTimeUtc(output) > afterXaml,
                "A changed compiler input must regenerate the first output.");
            Assert.IsTrue(File.GetLastWriteTimeUtc(secondOutput) > secondAfterXaml,
                "A changed compiler input must regenerate every dependent output.");

            var beforeXmlns = File.GetLastWriteTimeUtc(output);
            var secondBeforeXmlns = File.GetLastWriteTimeUtc(secondOutput);
            File.SetLastWriteTimeUtc(xmlnsAssembly,
                (beforeXmlns > secondBeforeXmlns ? beforeXmlns : secondBeforeXmlns).AddSeconds(2));
            var changedXmlns = RunMsBuild(project);
            Assert.AreEqual(0, changedXmlns.ExitCode, changedXmlns.Output);
            Assert.IsTrue(File.GetLastWriteTimeUtc(output) > beforeXmlns,
                "A changed MxuiStyleXmlnsAssembly must regenerate the first output.");
            Assert.IsTrue(File.GetLastWriteTimeUtc(secondOutput) > secondBeforeXmlns,
                "A changed MxuiStyleXmlnsAssembly must regenerate every dependent output.");

            var duplicateProject = Path.Combine(directory, "duplicate.proj");
            File.WriteAllText(duplicateProject,
                File.ReadAllText(project).Replace(secondOutput, output, StringComparison.Ordinal));
            var duplicate = RunMsBuild(duplicateProject);
            Assert.AreNotEqual(0, duplicate.ExitCode);
            StringAssert.Contains(duplicate.Output, "MXUI1099: Mxui source OutputFile values must be unique.");

            var missingProject = Path.Combine(directory, "missing.proj");
            File.WriteAllText(missingProject,
                File.ReadAllText(project).Replace("<ClassName>SecondFactory</ClassName>",
                    "<ClassName></ClassName>", StringComparison.Ordinal));
            var missingMetadata = RunMsBuild(missingProject);
            Assert.AreEqual(0, missingMetadata.ExitCode, missingMetadata.Output);
            StringAssert.Contains(File.ReadAllText(secondOutput), "class secondStyles",
                "Missing ClassName now follows the supported file-name convention.");

            var xamlValidationProject = Path.Combine(directory, "xaml-validation.proj");
            File.WriteAllText(xamlValidationProject, $"""
                <Project>
                  <PropertyGroup><EnableDefaultMxuiItems>false</EnableDefaultMxuiItems></PropertyGroup>
                  <ItemGroup>
                    <MxuiXaml Include="missing.mxaml">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>{output}</OutputFile>
                      <Namespace>Generated</Namespace>
                    </MxuiXaml>
                  </ItemGroup>
                  <Import Project="{targets}" />
                </Project>
                """);
            var missingXamlMetadata = RunMsBuild(xamlValidationProject);
            Assert.AreNotEqual(0, missingXamlMetadata.ExitCode);
            StringAssert.Contains(missingXamlMetadata.Output, "MXUI1099");
            StringAssert.Contains(missingXamlMetadata.Output, "missing.mxaml");

            var crossTypeDuplicate = Path.Combine(directory, "cross-type-duplicate.proj");
            File.WriteAllText(crossTypeDuplicate, $"""
                <Project>
                  <PropertyGroup><EnableDefaultMxuiItems>false</EnableDefaultMxuiItems></PropertyGroup>
                  <ItemGroup>
                    <MxuiCss Include="style.mxcss">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>{output}</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>CssFactory</ClassName>
                    </MxuiCss>
                    <MxuiXaml Include="missing.mxaml">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>{output}</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>XamlFactory</ClassName>
                    </MxuiXaml>
                  </ItemGroup>
                  <Import Project="{targets}" />
                </Project>
                """);
            var duplicateAcrossTypes = RunMsBuild(crossTypeDuplicate);
            Assert.AreNotEqual(0, duplicateAcrossTypes.ExitCode);
            StringAssert.Contains(duplicateAcrossTypes.Output,
                "MXUI1099: Mxui source OutputFile values must be unique.");

            var main = Path.Combine(directory, "main.mxaml");
            var child = Path.Combine(directory, "child.mxaml");
            File.WriteAllText(main,
                "<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><x:Include Source=\"child.mxaml\" /></DrawingButton>");
            File.WriteAllText(child, "<broken");
            var includeProject = Path.Combine(directory, "include.proj");
            File.WriteAllText(includeProject, File.ReadAllText(project)
                .Replace("style.mxcss", "main.mxaml", StringComparison.Ordinal)
                .Replace(output, Path.Combine(directory, "include.g.cs"), StringComparison.Ordinal));
            var includeFailure = RunMsBuild(includeProject);
            Assert.AreNotEqual(0, includeFailure.ExitCode);
            StringAssert.Contains(includeFailure.Output,
                $"{child}(1,8): error {DrawingCompilerDiagnostics.Include}: ");
        }
        finally
        {
            var tempRoot = Path.GetFullPath(Path.GetTempPath());
            var testDirectory = Path.GetFullPath(directory);
            Assert.IsTrue(Path.GetRelativePath(tempRoot, testDirectory).StartsWith("mxui-targets-", StringComparison.Ordinal));
            if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void PackedBuildTransitiveTargetRunsWithoutRepositoryCompilerPaths()
    {
        var compilerProject = RepositoryFile("Source/Tools/Mxui.Drawing.Css.Compiler/Mxui.Drawing.Css.Compiler.csproj");
        var directory = Path.Combine(Path.GetTempPath(), "mxui-package-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var packageOutput = Path.Combine(directory, "packages");
            var pack = RunDotnet(["pack", compilerProject, "--no-restore", "-c", "Release",
                "-p:SourceLinkEnabled=false", "-o", packageOutput, "-v:q"]);
            Assert.AreEqual(0, pack.ExitCode, pack.Output);
            var package = Directory.GetFiles(packageOutput, "*.nupkg").Single();
            string packageVersion;
            using (var archive = ZipFile.OpenRead(package))
            {
                Assert.IsTrue(archive.Entries.Any(entry => entry.FullName ==
                    "buildTransitive/MicroSugar.Mxui.Drawing.Style.Compiler.targets"));
                Assert.IsTrue(archive.Entries.Any(entry => entry.FullName ==
                    "tools/net10.0/any/Mxui.Drawing.Css.Compiler.dll"));
                CollectionAssert.AreEqual(new[]
                {
                    "buildTransitive/MicroSugar.Mxui.Drawing.Style.Compiler.props",
                    "buildTransitive/MicroSugar.Mxui.Drawing.Style.Compiler.targets",
                    "buildTransitive/Mxui.Drawing.Style.DefaultItems.targets",
                    "buildTransitive/Mxui.Drawing.Style.props",
                    "buildTransitive/Mxui.Drawing.Style.targets",
                    "buildTransitive/ShaderEffects.targets",
                    "buildTransitive/Tasks/MxuiCompileShader.cs",
                    "buildTransitive/Tasks/MxuiReadMarkupClasses.cs"
                }, archive.Entries.Where(entry => entry.FullName.StartsWith("buildTransitive/", StringComparison.Ordinal))
                    .Select(entry => entry.FullName).OrderBy(name => name, StringComparer.Ordinal).ToArray());
                CollectionAssert.AreEqual(new[]
                {
                    "tools/net10.0/any/Microsoft.CodeAnalysis.CSharp.dll",
                    "tools/net10.0/any/Microsoft.CodeAnalysis.dll",
                    "tools/net10.0/any/Mxui.Drawing.Css.Compiler.deps.json",
                    "tools/net10.0/any/Mxui.Drawing.Css.Compiler.dll",
                    "tools/net10.0/any/Mxui.Drawing.Css.Compiler.runtimeconfig.json"
                }, archive.Entries.Where(entry => entry.FullName.StartsWith("tools/", StringComparison.Ordinal))
                    .Select(entry => entry.FullName).OrderBy(name => name, StringComparer.Ordinal).ToArray());
                Assert.IsFalse(archive.Entries.Any(entry => entry.FullName.StartsWith("lib/", StringComparison.Ordinal)),
                    "The build-time compiler must not enter the consumer runtime graph.");
                Assert.IsFalse(archive.Entries.Any(entry => entry.FullName.StartsWith("ref/", StringComparison.Ordinal)),
                    "The build-time compiler must not expose reference assemblies to consumers.");
                Assert.IsNotNull(archive.GetEntry("README.md"));
                using var nuspec = archive.Entries.Single(entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open();
                var metadata = XDocument.Load(nuspec);
                string Field(string name) => metadata.Descendants().Single(element => element.Name.LocalName == name).Value;
                Assert.AreEqual("MicroSugar.Mxui.Drawing.Style.Compiler", Field("id"));
                Assert.AreEqual("Mxui Drawing Style Compiler", Field("title"));
                Assert.AreEqual("MIT", Field("license"));
                Assert.AreEqual("README.md", Field("readme"));
                StringAssert.Contains(Field("description"), "Build-time CSS and XAML compiler");
                StringAssert.Contains(Field("tags"), "drawing");
                StringAssert.Contains(Field("releaseNotes"), "NativeAOT-compatible generated factories");
                Assert.AreEqual("https://github.com/MicroSugarDeveloperOrg/mxui",
                    metadata.Descendants().Single(element => element.Name.LocalName == "repository")
                        .Attribute("url")?.Value);
                Assert.IsFalse(metadata.Descendants().Any(element => element.Name.LocalName == "dependency"),
                    "The build-time package must not introduce runtime package dependencies.");
                packageVersion = Field("version");
            }
            var extracted = Path.Combine(directory, "extracted");
            ZipFile.ExtractToDirectory(package, extracted);
            // Zip entries carry local times without a zone, so an extraction west of the packing zone can date files in
            // the future, which makes every incremental check see a "newer" input. A restored package is older than the
            // first build; model that, then change the packaged compiler explicitly below.
            var restored = DateTime.UtcNow.AddMinutes(-5);
            foreach (var file in Directory.EnumerateFiles(extracted, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, restored);
            var targets = Path.Combine(extracted, "buildTransitive", "MicroSugar.Mxui.Drawing.Style.Compiler.targets");
            var source = Path.Combine(directory, "style.mxcss");
            var symbols = Path.Combine(directory, "symbols.json");
            var output = Path.Combine(directory, "generated.g.cs");
            var project = Path.Combine(directory, "consumer.proj");
            File.WriteAllText(source, "DrawingButton { width: 12; }");
            File.WriteAllText(symbols, """
                { "types": { "DrawingButton": "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
                  "properties": { "width": { "field": "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", "kind": "Double" } } }
                """);
            File.WriteAllText(project, $"""
                <Project>
                  <ItemGroup>
                    <MxuiCss Include="style.mxcss">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>{output}</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>Factory</ClassName>
                    </MxuiCss>
                  </ItemGroup>
                  <Import Project="{targets}" />
                </Project>
                """);
            var first = RunMsBuild(project);
            Assert.AreEqual(0, first.ExitCode, first.Output);
            StringAssert.Contains(File.ReadAllText(output), "class Factory");
            var writeTime = File.GetLastWriteTimeUtc(output);
            var unchanged = RunMsBuild(project);
            Assert.AreEqual(0, unchanged.ExitCode, unchanged.Output);
            Assert.AreEqual(writeTime, File.GetLastWriteTimeUtc(output), unchanged.Output);
            var packagedCompiler = Path.Combine(extracted, "tools", "net10.0", "any", "Mxui.Drawing.Css.Compiler.dll");
            File.SetLastWriteTimeUtc(packagedCompiler, writeTime.AddSeconds(2));
            var changedPackagedCompiler = RunMsBuild(project);
            Assert.AreEqual(0, changedPackagedCompiler.ExitCode, changedPackagedCompiler.Output);
            Assert.IsTrue(File.GetLastWriteTimeUtc(output) > writeTime,
                "Changing the packaged compiler must regenerate generated code.");

            var libraries = Path.Combine(directory, "runtime-libs");
            Directory.CreateDirectory(libraries);
            // Consume the same runtime contracts as this test, independently of
            // the repository's configurable Binary/library layout.
            foreach (var assembly in new[]
            {
                typeof(MicroSugar.Mxui.BindableObject).Assembly,
                typeof(MicroSugar.Mxui.Rendering.Hosting.DrawingContentView).Assembly,
                typeof(MicroSugar.Mxui.DrawControls.DrawingElement).Assembly
            })
                File.Copy(assembly.Location, Path.Combine(libraries, Path.GetFileName(assembly.Location)));
            // A real consumer's NuGet cache and unpacked inspection payload are
            // outside its source tree. Keep the SDK's ordinary Compile glob;
            // otherwise it also compiles both copies of the packaged build task.
            var consumerDirectory = Path.Combine(directory, "consumer");
            Directory.CreateDirectory(consumerDirectory);
            var consumer = Path.Combine(consumerDirectory, "consumer.csproj");
            File.WriteAllText(Path.Combine(consumerDirectory, "Tint.mxshader"), "float4 Main(float2 uv) { return Source(uv); }");
            File.Copy(source, Path.Combine(consumerDirectory, "style.mxcss"));
            File.WriteAllText(Path.Combine(consumerDirectory, "custom.mxaml"),
                "<c:AliasHost xmlns:c=\"urn:sample:drawing\"><c:FancyButton width=\"24\" /></c:AliasHost>");
            File.WriteAllText(Path.Combine(consumerDirectory, "custom-template.mxaml"), """
                <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:c="urn:sample:drawing"
                                 TargetType="DrawingContentControl">
                  <c:AliasHost><c:FancyButton width="24" /></c:AliasHost>
                </ControlTemplate>
                """);
            File.WriteAllText(symbols, """
                { "types": { "DrawingButton": "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
                  "properties": { "width": { "field": "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", "kind": "Double" } },
                  "objects": { "{urn:sample:drawing}FancyButton": {
                    "type": "global::MicroSugar.Mxui.DrawControls.DrawingButton",
                    "content": "None", "properties": ["width"] },
                    "DrawingContentControl": {
                    "type": "global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                    "content": "Content", "properties": [],
                    "contentProperty": "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty" },
                    "{urn:sample:drawing}AliasHost": {
                    "type": "global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                    "content": "Content", "properties": [],
                    "contentProperty": "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty",
                    "contentPropertyName": "Child" } } }
                """);
            var packageCache = Path.Combine(directory, "package-cache");
            File.WriteAllText(consumer, $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <NuGetAudit>false</NuGetAudit>
                    <RestorePackagesPath>{packageCache}</RestorePackagesPath>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="MicroSugar.Mxui.Drawing.Style.Compiler" Version="{packageVersion}" PrivateAssets="all" />
                    <Reference Include="Mxui.Core"><HintPath>{Path.Combine(libraries, "Mxui.Core.dll")}</HintPath></Reference>
                    <Reference Include="Mxui.Render"><HintPath>{Path.Combine(libraries, "Mxui.Render.dll")}</HintPath></Reference>
                    <Reference Include="Mxui.DrawControls"><HintPath>{Path.Combine(libraries, "Mxui.DrawControls.dll")}</HintPath></Reference>
                    <MxuiCss Include="style.mxcss">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>$(IntermediateOutputPath)PackageStyle.g.cs</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>PackageStyle</ClassName>
                    </MxuiCss>
                    <MxuiXaml Include="custom.mxaml">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>$(IntermediateOutputPath)PackageObject.g.cs</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>PackageObject</ClassName>
                    </MxuiXaml>
                    <MxuiXaml Include="custom-template.mxaml">
                      <Symbols>{symbols}</Symbols>
                      <OutputFile>$(IntermediateOutputPath)PackageTemplate.g.cs</OutputFile>
                      <Namespace>Generated</Namespace>
                      <ClassName>PackageTemplate</ClassName>
                    </MxuiXaml>
                  </ItemGroup>
                </Project>
                """);
            var nugetConfig = Path.Combine(directory, "NuGet.Config");
            File.WriteAllText(nugetConfig, $"""
                <configuration><packageSources><clear /><add key="local" value="{packageOutput}" /></packageSources></configuration>
                """);
            var isolatedAppData = Path.Combine(directory, "app-data");
            Directory.CreateDirectory(isolatedAppData);
            var restore = RunDotnet(["restore", consumer, "--configfile", nugetConfig,
                $"-p:RestoreConfigFile={nugetConfig}", "-v:q"], isolatedAppData);
            Assert.AreEqual(0, restore.ExitCode, restore.Output);
            var build = RunDotnet(["build", consumer, "--no-restore", "-v:q"], isolatedAppData);
            Assert.AreEqual(0, build.ExitCode, build.Output);
            Assert.IsTrue(File.Exists(Path.Combine(consumerDirectory, "obj", "Debug", "net10.0", "PackageStyle.g.cs")));
            Assert.IsTrue(File.Exists(Path.Combine(consumerDirectory, "obj", "Debug", "net10.0", "PackageObject.g.cs")));
            Assert.IsTrue(File.Exists(Path.Combine(consumerDirectory, "obj", "Debug", "net10.0", "PackageTemplate.g.cs")));
            var sdkOutput = Path.Combine(consumerDirectory, "obj", "Debug", "net10.0", "PackageStyle.g.cs");
            var shader = Path.Combine(consumerDirectory, "obj", "Debug", "net10.0", "shaders", "Tint.g.cs");
            Assert.IsTrue(File.Exists(shader));
            var shaderWriteTime = File.GetLastWriteTimeUtc(shader);
            var sdkWriteTime = File.GetLastWriteTimeUtc(sdkOutput);
            var unchangedBuild = RunDotnet(["build", consumer, "--no-restore", "-v:q"], isolatedAppData);
            Assert.AreEqual(0, unchangedBuild.ExitCode, unchangedBuild.Output);
            Assert.AreEqual(shaderWriteTime, File.GetLastWriteTimeUtc(shader));
            Assert.AreEqual(sdkWriteTime, File.GetLastWriteTimeUtc(sdkOutput),
                "The SDK consumer must skip unchanged generated sources.");
            File.SetLastWriteTimeUtc(symbols, sdkWriteTime.AddSeconds(2));
            var changedSdkSymbols = RunDotnet(["build", consumer, "--no-restore", "-v:q"], isolatedAppData);
            Assert.AreEqual(0, changedSdkSymbols.ExitCode, changedSdkSymbols.Output);
            Assert.IsTrue(File.GetLastWriteTimeUtc(sdkOutput) > sdkWriteTime,
                "The SDK consumer must regenerate when its symbols change.");
            Assert.IsFalse(File.Exists(Path.Combine(consumerDirectory, "bin", "Debug", "net10.0", "Mxui.Drawing.Css.Compiler.dll")),
                "The compiler must remain a build-only dependency.");
        }
        finally
        {
            var tempRoot = Path.GetFullPath(Path.GetTempPath());
            var testDirectory = Path.GetFullPath(directory);
            Assert.IsTrue(Path.GetRelativePath(tempRoot, testDirectory).StartsWith("mxui-package-", StringComparison.Ordinal));
            if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void CommandLineValidatesNullableSymbolMetadata()
    {
        var compiler = BuiltCompiler.Value;
        var directory = Path.Combine(Path.GetTempPath(), "mxui-nullability-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var input = Path.Combine(directory, "null.mxaml");
            var manifest = Path.Combine(directory, "symbols.json");
            var output = Path.Combine(directory, "output.g.cs");
            File.WriteAllText(input, "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{x:Null}\" />");
            const string symbols = """
                {
                  "types": {},
                  "properties": { "content": { "field": "global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", "kind": "String", "nullable": true } },
                  "objects": { "DrawingButton": { "type": "global::MicroSugar.Mxui.DrawControls.DrawingButton", "content": "None", "properties": ["content"] } }
                }
                """;
            File.WriteAllText(manifest, symbols);
            var valid = RunCompiler(compiler, input, manifest, output);
            Assert.AreEqual(0, valid.ExitCode, valid.Error);
            StringAssert.Contains(File.ReadAllText(output), "ContentProperty, null");

            File.Delete(output);
            File.WriteAllText(manifest, symbols.Replace("\"nullable\": true", "\"nullable\": false", StringComparison.Ordinal));
            var nonNullable = RunCompiler(compiler, input, manifest, output);
            Assert.AreEqual(1, nonNullable.ExitCode);
            StringAssert.Contains(nonNullable.Error, "nullable String");
            Assert.IsFalse(File.Exists(output));

            File.WriteAllText(manifest, symbols.Replace("\"nullable\": true", "\"nullable\": \"yes\"", StringComparison.Ordinal));
            var malformed = RunCompiler(compiler, input, manifest, output);
            Assert.AreEqual(1, malformed.ExitCode);
            StringAssert.Contains(malformed.Error, "must be a JSON Boolean");

            string WithKind(string kind) => symbols.Replace("\"kind\": \"String\"", $"\"kind\": \"{kind}\"", StringComparison.Ordinal);
            var transformSymbols = WithKind("Transform");
            File.WriteAllText(manifest, transformSymbols);
            var transform = RunCompiler(compiler, input, manifest, output);
            Assert.AreEqual(0, transform.ExitCode, transform.Error);
            StringAssert.Contains(File.ReadAllText(output), "ContentProperty, null");

            File.Delete(output);
            File.WriteAllText(manifest, transformSymbols.Replace("\"nullable\": true", "\"nullable\": false", StringComparison.Ordinal));
            var requiredTransform = RunCompiler(compiler, input, manifest, output);
            Assert.AreEqual(1, requiredTransform.ExitCode);
            StringAssert.Contains(requiredTransform.Error, "nullable Transform");
            Assert.IsFalse(File.Exists(output));

            File.WriteAllText(manifest, WithKind("Effects"));
            var wrongKind = RunCompiler(compiler, input, manifest, output);
            Assert.AreEqual(1, wrongKind.ExitCode);
            StringAssert.Contains(wrongKind.Error, "Property 'content' cannot declare nullable for kind 'Effects'.");
            Assert.IsFalse(File.Exists(output));
        }
        finally
        {
            var tempRoot = Path.GetFullPath(Path.GetTempPath());
            var testDirectory = Path.GetFullPath(directory);
            Assert.IsTrue(Path.GetRelativePath(tempRoot, testDirectory).StartsWith("mxui-nullability-", StringComparison.Ordinal));
            if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, recursive: true);
        }
    }

    private static string RepositoryFile(string relative, [System.Runtime.CompilerServices.CallerFilePath] string source = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../../..", relative));

    private static readonly Lazy<string> BuiltCompiler = new(() =>
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        var project = RepositoryFile("Source/Tools/Mxui.Drawing.Css.Compiler/Mxui.Drawing.Css.Compiler.csproj");
        var resolved = RunDotnet(["msbuild", project, "-nologo", "-getProperty:TargetPath", "-p:Configuration=" + configuration]);
        Assert.AreEqual(0, resolved.ExitCode, resolved.Output);
        var path = resolved.Output.Trim();
        Assert.IsTrue(File.Exists(path), $"Build the compiler before its command-line tests: {path}");
        return path;
    });

    private static (int ExitCode, string Output) RunDotnet(IReadOnlyList<string> arguments, string? appData = null)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        if (appData is not null && OperatingSystem.IsWindows()) start.Environment["APPDATA"] = appData;
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    private static (int ExitCode, string Output) RunMsBuild(string project)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        foreach (var argument in new[] { "msbuild", project, "-target:GenerateDrawingStyles", "-verbosity:normal", "-nologo", "-nodeReuse:false" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    private static (int ExitCode, string Error) RunCompiler(string compiler, string input, string manifest, string output)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        foreach (var argument in new[] { compiler, input, manifest, output, "Generated", "Factory" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        var outputText = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.AreEqual(string.Empty, outputText);
        return (process.ExitCode, error.TrimEnd());
    }
}
