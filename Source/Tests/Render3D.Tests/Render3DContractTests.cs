using System.Numerics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed partial class Render3DContractTests
{
    [TestMethod]
    public void CameraCenterRayPicksCubeAndInvalidCamerasFailEarly()
    {
        var camera=new Camera3D(new Vector3(0,0,3),Vector3.Zero,Vector3.UnitY);
        var cube=new Cube3DContent();
        Assert.IsTrue(cube.TryPick(camera.GetRay(new Point(100,100),new Size(200,200)),out var point));
        Assert.IsTrue(Math.Abs(point.Z-.5f)<.001f);Assert.IsTrue(Math.Abs(point.X)<.001f);
        Assert.IsFalse(cube.TryPick(camera.GetRay(new Point(0,0),new Size(200,200)),out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Camera3D(Vector3.Zero,Vector3.Zero,Vector3.UnitY));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Camera3D(new(0,0,1),Vector3.Zero,Vector3.UnitZ));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>camera.GetRay(new Point(0,0),new Size(double.PositiveInfinity,200)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Cube3DContent(Matrix4x4.CreateScale(0)));
    }
    [TestMethod]
    public void PoolBudgetIncludesDepthAndRetainsAspectAndGeneration()
    {
        var fitted=new Render3DViewportOptions(512).Fit(new RenderSurfaceInfo(new Size(1000,500),2000,1000,2,8));
        Assert.AreEqual(512,fitted.PixelWidth);Assert.AreEqual(256,fitted.PixelHeight);Assert.AreEqual(8L,fitted.Generation);
        Assert.AreEqual(.512,fitted.ScaleX,.0001);
        var square = new RenderSurfaceInfo(new Size(200,200),200,200,1,1);
        Assert.AreEqual(8, new Render3DViewportOptions(maximumBytes:1024).Fit(square).PixelWidth);
        Assert.AreEqual(0, new Render3DViewportOptions(maximumBytes:15).Fit(square).PixelWidth);
        Assert.AreEqual(2048, new Render3DViewportOptions().Fit(new(new Size(3000,100),3000,100,1,1)).PixelWidth);
        Assert.AreEqual(0,new Render3DViewportOptions().Fit(new RenderSurfaceInfo(Size.Zero,0,0,1,1)).PixelWidth);
        Assert.AreEqual(1, new Render3DViewportOptions(outputSlots:1, maximumBytes:8).Fit(square).PixelWidth);
        foreach (int count in new[] { -1, 4 })
            Assert.AreEqual("outputSlots", Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Render3DViewportOptions(outputSlots:count)).ParamName);
        foreach (int edge in new[] { -1, 16385 })
            Assert.AreEqual("maximumPixelDimension", Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Render3DViewportOptions(edge)).ParamName);
        Assert.AreEqual("maximumBytes", Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Render3DViewportOptions(maximumBytes:0)).ParamName);
    }

    [TestMethod]
    public void ProductionCodeForbidsVector4FromVector3FloatConstructor()
    {
        // Self-check that the scanner catches new Vector4(Vector3, float) and new Vector4(Vector2, float, float) while allowing 4-scalar and 1-scalar forms.
        Assert.AreEqual(1, FindForbiddenVector4Constructors("var bad = new Vector4(v, blend ? 1f : 0f);").Count);
        Assert.AreEqual(1, FindForbiddenVector4Constructors("var bad2 = new Vector4(v2, 0f, 1f);").Count);
        Assert.AreEqual(0, FindForbiddenVector4Constructors("// new Vector4(v, 1f)\nvar ok = new Vector4(v.X, v.Y, v.Z, 1f); var s = new Vector4(1f);").Count);

        var sourceRoot = FindSourceRoot();
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceRoot, file).Replace('\\', '/');
            if (rel.StartsWith("Samples/", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith("Tests/", StringComparison.OrdinalIgnoreCase) ||
                rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
                continue;
            var text = File.ReadAllText(file);
            if (!text.Contains("Vector4(", StringComparison.Ordinal)) continue;
            foreach (var (line, snippet) in FindForbiddenVector4Constructors(text))
                violations.Add($"Source/{rel}:{line}: {snippet}");
        }
        Assert.AreEqual(0, violations.Count,
            "Production code must not call new Vector4(Vector3, float) (Android Release Mono AOT arm64 drops W; C466). Use explicit 4-scalar construction or Vector4Factory.Create:\n" +
            string.Join('\n', violations));
    }

    [TestMethod]
    public void EveryPlatformBridgeRender3DRegistrationProvidesCreateSession()
    {
        // Self-check that the scanner catches omitted or null createSession while accepting positional 5th arg and named createSession:.
        Assert.AreEqual(1, FindRegistrationsMissingCreateSession("new Render3DBackendRegistration(\"X\", _ => new A(), _ => new B())").Count);
        Assert.AreEqual(1, FindRegistrationsMissingCreateSession("new Render3DBackendRegistration(\"X\", _ => new A(), _ => new B(), createSession: null)").Count);
        Assert.AreEqual(1, FindRegistrationsMissingCreateSession("new Render3DBackendRegistration(\"X\", _ => new A(), _ => new B(), null, null)").Count);
        Assert.AreEqual(0, FindRegistrationsMissingCreateSession("new Render3DBackendRegistration(\"X\", _ => new A(), _ => new B(), createSession: _ => new TriangleSurfaceSession())").Count);
        Assert.AreEqual(0, FindRegistrationsMissingCreateSession("new Render3DBackendRegistration(\"X\", _ => new A(), _ => new B(), r => r, _ => new S())").Count);

        var bridgesRoot = Path.Combine(FindSourceRoot(), "Bridges");
        var totalRegistrations = 0;
        var bridgesSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(bridgesRoot, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(bridgesRoot, file).Replace('\\', '/');
            if (rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase) || rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
                continue;
            var text = File.ReadAllText(file);
            if (!text.Contains("Render3DBackendRegistration(", StringComparison.Ordinal)) continue;
            var found = FindAllRender3DRegistrations(text);
            totalRegistrations += found.Count;
            if (found.Count > 0) bridgesSeen.Add(rel.Split('/')[0]);
            foreach (var (line, snippet) in FindRegistrationsMissingCreateSession(text))
                violations.Add($"Source/Bridges/{rel}:{line}: {snippet}");
        }
        Assert.IsTrue(bridgesSeen.Count >= 8, $"Expected at least 8 platform Render3D bridges, found {bridgesSeen.Count}: {string.Join(", ", bridgesSeen)}");
        Assert.IsTrue(totalRegistrations >= 9, $"Expected at least 9 Render3DBackendRegistration calls, found {totalRegistrations}.");
        Assert.AreEqual(0, violations.Count,
            "Every platform bridge Render3DBackendRegistration must provide a non-null createSession so DrawingViewport3D works with UseRender3D() without manual SessionFactory (C467):\n" +
            string.Join('\n', violations));
    }

    private static List<(int Line, string Snippet)> FindAllRender3DRegistrations(string source)
    {
        var cleaned = StripCommentsAndStrings(source);
        var hits = new List<(int, string)>();
        const string needle = "new Render3DBackendRegistration(";
        var idx = 0;
        while ((idx = cleaned.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            var openParen = idx + needle.Length - 1;
            var args = SplitArguments(cleaned, openParen, out var closeParen);
            var line = 1;
            for (var k = 0; k < idx; k++) if (source[k] == '\n') line++;
            var end = Math.Min(source.Length, (closeParen > openParen ? closeParen + 1 : openParen + 80));
            hits.Add((line, source[idx..end].Replace('\r', ' ').Replace('\n', ' ').Trim()));
            idx = openParen + 1;
        }
        return hits;
    }

    private static List<(int Line, string Snippet)> FindRegistrationsMissingCreateSession(string source)
    {
        var cleaned = StripCommentsAndStrings(source);
        var hits = new List<(int, string)>();
        const string needle = "new Render3DBackendRegistration(";
        var idx = 0;
        while ((idx = cleaned.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            var openParen = idx + needle.Length - 1;
            var args = SplitArguments(cleaned, openParen, out var closeParen);
            var hasCreateSession = false;
            for (var a = 0; a < args.Count; a++)
            {
                var trimmed = args[a].Trim();
                if (trimmed.StartsWith("createSession:", StringComparison.Ordinal))
                {
                    var val = trimmed["createSession:".Length..].Trim();
                    hasCreateSession = val.Length > 0 && !string.Equals(val, "null", StringComparison.Ordinal);
                }
                else if (a == 4 && !trimmed.Contains(':', StringComparison.Ordinal))
                {
                    hasCreateSession = trimmed.Length > 0 && !string.Equals(trimmed, "null", StringComparison.Ordinal);
                }
            }
            if (!hasCreateSession)
            {
                var line = 1;
                for (var k = 0; k < idx; k++) if (source[k] == '\n') line++;
                var end = Math.Min(source.Length, (closeParen > openParen ? closeParen + 1 : openParen + 80));
                hits.Add((line, source[idx..end].Replace('\r', ' ').Replace('\n', ' ').Trim()));
            }
            idx = openParen + 1;
        }
        return hits;
    }

    private static List<string> SplitArguments(string text, int openParen, out int closeParen)
    {
        var args = new List<string>();
        var depth = 0;
        var start = openParen + 1;
        closeParen = -1;
        for (var i = openParen + 1; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch is '(' or '[' or '{') depth++;
            else if (ch is ')' or ']' or '}')
            {
                if (depth == 0)
                {
                    closeParen = i;
                    var last = text[start..i];
                    if (args.Count > 0 || !string.IsNullOrWhiteSpace(last)) args.Add(last);
                    return args;
                }
                depth--;
            }
            else if (ch == ',' && depth == 0)
            {
                args.Add(text[start..i]);
                start = i + 1;
            }
        }
        return args;
    }

    private static string FindSourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "Source");
            if (Directory.Exists(candidate) && Directory.Exists(Path.Combine(candidate, "Core")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository Source directory from " + AppContext.BaseDirectory);
    }

    private static List<(int Line, string Snippet)> FindForbiddenVector4Constructors(string source)
    {
        var cleaned = StripCommentsAndStrings(source);
        var hits = new List<(int, string)>();
        const string needle = "new Vector4(";
        var idx = 0;
        while ((idx = cleaned.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            var openParen = idx + needle.Length - 1;
            var argCount = CountArguments(cleaned, openParen, out var closeParen);
            if (argCount is 2 or 3)
            {
                var line = 1;
                for (var k = 0; k < idx; k++) if (source[k] == '\n') line++;
                var end = Math.Min(source.Length, (closeParen > openParen ? closeParen + 1 : openParen + 48));
                hits.Add((line, source[idx..end].Replace('\r', ' ').Replace('\n', ' ').Trim()));
            }
            idx = openParen + 1;
        }
        return hits;
    }

    private static int CountArguments(string text, int openParen, out int closeParen)
    {
        var depth = 0;
        var commas = 0;
        var hasToken = false;
        closeParen = -1;
        for (var i = openParen + 1; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch is '(' or '[' or '{') { depth++; hasToken = true; }
            else if (ch is ')' or ']' or '}')
            {
                if (depth == 0) { closeParen = i; return hasToken ? commas + 1 : 0; }
                depth--;
            }
            else if (ch == ',' && depth == 0) commas++;
            else if (!char.IsWhiteSpace(ch)) hasToken = true;
        }
        return -1;
    }

    private static string StripCommentsAndStrings(string text)
    {
        var chars = text.ToCharArray();
        var i = 0;
        while (i < chars.Length)
        {
            if (chars[i] == '/' && i + 1 < chars.Length && chars[i + 1] == '/')
            {
                while (i < chars.Length && chars[i] != '\n') chars[i++] = ' ';
            }
            else if (chars[i] == '/' && i + 1 < chars.Length && chars[i + 1] == '*')
            {
                chars[i++] = ' '; chars[i++] = ' ';
                while (i < chars.Length)
                {
                    if (chars[i] == '*' && i + 1 < chars.Length && chars[i + 1] == '/')
                    { chars[i++] = ' '; chars[i++] = ' '; break; }
                    if (chars[i] != '\n') chars[i] = ' ';
                    i++;
                }
            }
            else if (chars[i] == '"')
            {
                var verbatim = i > 0 && chars[i - 1] == '@';
                chars[i++] = ' ';
                while (i < chars.Length)
                {
                    if (verbatim && chars[i] == '"' && i + 1 < chars.Length && chars[i + 1] == '"')
                    { chars[i++] = ' '; chars[i++] = ' '; continue; }
                    if (!verbatim && chars[i] == '\\' && i + 1 < chars.Length)
                    { chars[i++] = ' '; if (chars[i] != '\n') chars[i] = ' '; i++; continue; }
                    var done = chars[i] == '"';
                    if (chars[i] != '\n') chars[i] = ' ';
                    i++;
                    if (done) break;
                }
            }
            else i++;
        }
        return new string(chars);
    }
}
