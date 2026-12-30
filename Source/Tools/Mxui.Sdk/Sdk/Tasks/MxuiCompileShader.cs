using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
#if MXUI_SHADER_PARSER_ONLY
#nullable disable
#else
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class MxuiCompileShader : Task
{
    [Required] public string Input { get; set; }
    [Required] public string Output { get; set; }
    public string Namespace { get; set; }

    public override bool Execute()
    {
        string code;
        MxuiShaderCompiler.Diagnostic error;
        if (!MxuiShaderCompiler.TryCompile(File.ReadAllText(Input), Path.GetFileNameWithoutExtension(Input),
            Namespace, out code, out error))
        {
            Log.LogError(null, error.Code, null, Input, error.Line, error.Column, 0, 0, error.Message);
            return false;
        }
        Output = Output.Replace((char)92, Path.DirectorySeparatorChar);
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, code, new UTF8Encoding(false));
        return true;
    }
}
#endif

// The inline task and tooling compile this same file. No project, file or driver
// access below this point. Function calls can refer only to earlier definitions.
internal static class MxuiShaderCompiler
{
    internal sealed class Diagnostic
    {
        internal string Code => "MXSH001";
        internal readonly int Line, Column;
        internal readonly string Message;

        // One-based UTF-16 coordinates, matching MSBuild even with mixed line endings.
        internal Diagnostic(string source, int position, string message)
        {
            Line = 1 + source.Take(position).Count(c => c == '\n');
            Column = position - source.Substring(0, position).LastIndexOf('\n');
            Message = message;
        }
    }

    // name is the file stem. Only an untitled buffer passes null.
    internal static bool TryCompile(string text, string name, string ns, out string code, out Diagnostic error)
    {
        var source = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var generated = new StringBuilder();
        Parser parser = null;
        try
        {
            foreach (var language in new[] { "GLSL330", "GLSLES300", "SkSL", "HLSL", "MSL" })
            {
                parser = new Parser(source, language);
                var shader = parser.Parse();
                generated.Append("            [\"").Append(language).Append("\"] = @\"")
                    .Append(shader.Replace("\"", "\"\"")).Append("\",\n");
            }
            code = parser.Generate(name ?? "Untitled", ns, generated.ToString());
            error = null;
            return true;
        }
        catch (FormatException e)
        {
            code = null;
            error = new Diagnostic(source, parser.Start, e.Message);
            return false;
        }
    }

    private sealed class Parser
    {
        private readonly string source;
        private readonly bool gl, es, metal, dx, sk;
        private readonly Dictionary<string, string> constants = new Dictionary<string, string> { { "Size", "mxData[0].xy" }, { "Scale", "mxData[0].z" } };
        private readonly Dictionary<string, int> symbols = new Dictionary<string, int>();
        private readonly Dictionary<string, int[]> signatures = new Dictionary<string, int[]>();
        private readonly List<string> images = new List<string>();
        private readonly List<string> arguments = new List<string>(), values = new List<string>();
        private readonly StringBuilder body = new StringBuilder();
        private int pos, result;
        private string token;
        public int Start { get; private set; }

        public Parser(string text, string language)
        {
            source = text;
            gl = language.StartsWith("GLSL", StringComparison.Ordinal);
            es = language == "GLSLES300";
            metal = language == "MSL";
            dx = language == "HLSL";
            sk = language == "SkSL";
            symbols.Add("Size", 2);
            symbols.Add("Scale", 1);
            signatures.Add("Source", new[] { 4, 2 });
        }

        private static bool Letter(char c) => c == '_' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z';
        private static bool Digit(char c) => c >= '0' && c <= '9';
        private static bool Identifier(string s) => s.Length > 0 && Letter(s[0]) && s.All(c => Letter(c) || Digit(c));
        private char Current => pos < source.Length ? source[pos] : '\0';
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new FormatException(message);
        }

        private void Next()
        {
            while (true)
            {
                while (char.IsWhiteSpace(Current)) ++pos;
                Start = pos;
                if (pos == source.Length) { token = ""; return; }
                var c = source[pos++];
                if (c == '/' && Current == '/')
                {
                    while (pos < source.Length && Current != '\n') ++pos;
                    continue;
                }
                if (c == '/' && Current == '*')
                {
                    var end = source.IndexOf("*/", pos, StringComparison.Ordinal);
                    Check(end >= 0, "Unterminated comment.");
                    pos = end + 2;
                    continue;
                }
                if (Letter(c)) while (Letter(Current) || Digit(Current)) ++pos;
                else if (Digit(c) || c == '.' && Digit(Current))
                {
                    while (Digit(Current)) ++pos;
                    if (c != '.' && Current == '.') { ++pos; while (Digit(Current)) ++pos; }
                    if (Current == 'e' || Current == 'E')
                    {
                        ++pos;
                        if (Current == '-' || Current == '+') ++pos;
                        Check(Digit(Current), "Expected exponent.");
                        while (Digit(Current)) ++pos;
                    }
                }
                else if ((Current == '=' && "+-*/=!<>".Contains(c)) || (Current == c && "+&|".Contains(c))) ++pos;
                token = source.Substring(Start, pos - Start);
                return;
            }
        }

        private bool Eat(string s) { if (token != s) return false; Next(); return true; }
        private void Need(string s) { Check(Eat(s), "Expected '" + s + "'."); }
        private static int Width(string s) => Array.IndexOf(new[] { "", "float", "float2", "float3", "float4" }, s);
        private string Type(int n) => n == 1 ? "float" : (gl ? "vec" : "float") + n;
        private int ReadType() { var n = Width(token); Check(n > 0, "Expected a float or vector type."); Next(); return n; }
        private string Name()
        {
            var s = token;
            Check(Identifier(s) && Width(s) < 0 && !symbols.ContainsKey(s) && !signatures.ContainsKey(s)
                && !Reserved.Contains(s) && !Builtins.ContainsKey(s), "Invalid or duplicate identifier '" + s + "'.");
            Next();
            return s;
        }
        private static readonly string[] Reserved = { "return", "for", "if", "else", "int", "discard", "while", "param", "image" };
        private string Number()
        {
            float f;
            Check(float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && !float.IsInfinity(f),
                "Expected a finite numeric literal.");
            var s = token;
            Next();
            return s.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0 ? s : s + ".0";
        }

        private void Parameter()
        {
            var n = ReadType();
            var name = Name();
            symbols.Add(name, n);
            Check(values.Count + n <= 64, "At most 64 numeric components are supported.");
            Need("=");
            var vector = Width(token) == n;
            if (vector) { Next(); Need("("); }
            var defaults = new List<string>();
            do { defaults.Add((Eat("-") ? "-" : "") + Number()); } while (vector && Eat(","));
            if (vector) Need(")");
            Check(defaults.Count == 1 || defaults.Count == n, "Invalid number of default components.");
            Need(";");
            var arg = "@" + char.ToLowerInvariant(name[0]) + name.Substring(1);
            var t = "global::System.Numerics.Vector" + n;
            var def = defaults.Select(x => x + "f").ToArray();
            arguments.Add(n == 1 ? "double " + arg + " = " + defaults[0] : t + "? " + arg + " = null");
            var parts = new List<string>();
            for (var i = 0; i < n; ++i)
            {
                var index = values.Count;
                parts.Add("mxData[" + (index / 4 + 7) + "]." + "xyzw"[index % 4]);
                values.Add(n == 1 ? "(float)" + arg : "(" + arg + "?." + "XYZW"[i] + " ?? " + def[i % def.Length] + ")");
            }
            constants.Add(name, "(" + (n == 1 ? parts[0] : Type(n) + "(" + string.Join(", ", parts) + ")") + ")");
        }

        // Width 0 denotes a predicate. Integer induction variables have width -1.
        private sealed class Expr
        {
            public readonly int N;
            public readonly string Code;
            public Expr(int width, string code) { N = width; Code = code; }
        }

        private static readonly Dictionary<string, int> Builtins = new Dictionary<string, int>
        {
            { "atan", 1 }, { "asin", 1 }, { "acos", 1 }, { "mod", 2 }, { "sign", 1 }, { "round", 1 },
            { "radians", 1 }, { "saturate", 1 }, { "reflect", 2 }, { "cross", 2 }, { "lerp", 3 }, { "frac", 1 },
            { "sin", 1 }, { "cos", 1 }, { "tan", 1 }, { "abs", 1 }, { "sqrt", 1 }, { "floor", 1 },
            { "ceil", 1 }, { "fract", 1 }, { "exp", 1 }, { "log", 1 }, { "length", 1 }, { "normalize", 1 },
            { "pow", 2 }, { "min", 2 }, { "max", 2 }, { "dot", 2 }, { "step", 2 }, { "distance", 2 },
            { "mix", 3 }, { "clamp", 3 }, { "smoothstep", 3 }
        };

        private readonly SortedDictionary<string, string> helpers = new SortedDictionary<string, string>(StringComparer.Ordinal);

        private string Components(int width, bool writing)
        {
            var mask = token;
            Check(width > 1 && mask.Length > 0 && mask.Length <= 4 &&
                new[] { "rgba", "xyzw" }.Any(set => mask.All(c => set.Substring(0, width).Contains(c))), "Invalid vector component.");
            Check(!writing || mask.Distinct().Count() == mask.Length, "Cannot write a component more than once.");
            Next();
            return mask;
        }

        private Expr Call(string name)
        {
            var args = new List<Expr>();
            if (!Eat(")"))
            {
                do { args.Add(Expression()); } while (Eat(","));
                Need(")");
            }
            int n = Width(name);
            int[] sig;
            int count;
            if (n > 0)
            {
                Check(args.Count == 1 && (args[0].N == 1 || n == 1 && args[0].N == -1)
                    || args.All(x => x.N > 0) && args.Sum(x => x.N) == n, "Invalid constructor for " + name + ".");
                if (n > 1 && args.Count == 1 && dx) return new Expr(n, "(" + args[0].Code + ")." + new string('x', n));
                name = Type(n);
            }
            else if (Builtins.TryGetValue(name, out count))
            {
                if (name == "atan" && args.Count == 2) count = 2;
                Check(args.Count == count && args.All(x => x.N > 0), "Invalid arguments to " + name + ".");
                n = args.Max(x => x.N);
                Check(args.All(x => x.N == 1 || x.N == n), "Incompatible vector sizes.");
                if (name == "cross") Check(args.All(x => x.N == 3), "Expected two float3 vectors.");
                if (name == "reflect") Check(n > 1 && args.All(x => x.N == n), "Expected matching vectors.");
                if (name == "dot" || name == "distance" || name == "length" || name == "normalize")
                {
                    Check(n > 1 && args.All(x => x.N == n), "Expected matching vectors.");
                    if (name != "normalize") n = 1;
                }
                else if (n > 1)
                {
                    for (int i = 0; i < args.Count; ++i)
                        if (args[i].N == 1) args[i] = new Expr(n, dx ? "(" + args[i].Code + ")." + new string('x', n)
                            : Type(n) + "(" + args[i].Code + ")");
                }
                // Avoid evaluating the argument twice, including when it samples a texture.
                if (name == "mod" || name == "round")
                {
                    var mod = name == "mod";
                    name = "mx" + name + n;
                    var t = Type(n);
                    helpers[name] = t + " " + name + "(" + t + " x" + (mod ? ", " + t + " y" : "") +
                        ") { return " + (mod ? "x - y * floor(x / y)" : "sign(x) * floor(abs(x) + 0.5)") + "; }\n";
                }
                if (name == "saturate") return new Expr(n, "clamp(" + args[0].Code + ", 0.0, 1.0)");
                if (name == "radians") return new Expr(n, "(" + args[0].Code + " * 0.017453292519943295)");
                if (name == "atan" && count == 2 && (dx || metal)) name = "atan2";
                if (name == "lerp") name = "mix";
                if (name == "frac") name = "fract";
                if (dx && name == "mix") name = "lerp";
                if (dx && name == "fract") name = "frac";
            }
            else
            {
                Check(signatures.TryGetValue(name, out sig) && sig.Skip(1).SequenceEqual(args.Select(a => a.N)),
                    "Unknown function or invalid arguments to '" + name + "'.");
                n = sig[0];
                name = "u" + name;
            }
            return new Expr(n, name + "(" + string.Join(", ", args.Select(a => a.Code)) + ")");
        }

        private static int Precedence(string s)
        {
            switch (s)
            {
                case "||": return 1;
                case "&&": return 2;
                case "==": case "!=": return 3;
                case "<": case ">": case "<=": case ">=": return 4;
                case "+": case "-": return 5;
                case "*": case "/": return 6;
                default: return 0;
            }
        }

        // One parser is discarded on the first error. Bound every recursive path,
        // including calls, chains of unary operators and unbraced if statements.
        private int depth;
        private void Enter()
        {
            Check(depth < 128, "Shader nesting exceeds 128 levels.");
            ++depth;
        }

        private Expr Expression(int minimum = 1)
        {
            Enter();
            Expr a;
            string s = token;
            if (Eat("(")) { a = Expression(); Need(")"); }
            else if (Eat("-") || Eat("+") || Eat("!"))
            {
                a = Expression(7);
                Check(s == "!" ? a.N == 0 : a.N > 0, "Invalid unary operand.");
                a = new Expr(a.N, "(" + s + a.Code + ")");
            }
            else if (Identifier(s))
            {
                Next();
                if (Eat("(")) a = Call(s);
                else
                {
                    int n;
                    Check(symbols.TryGetValue(s, out n), "Unknown value '" + s + "'.");
                    a = new Expr(n, constants.ContainsKey(s) ? constants[s] : "u" + s);
                }
            }
            else a = new Expr(1, Number());

            while (Eat("."))
            {
                var mask = Components(a.N, false);
                a = new Expr(mask.Length, a.Code + "." + mask);
            }
            while (Precedence(token) >= minimum)
            {
                var op = token;
                var p = Precedence(op);
                Next();
                var b = Expression(p + 1);
                Check(p <= 2 ? a.N == 0 && b.N == 0 : p <= 4 ? a.N == 1 && b.N == 1 :
                    a.N > 0 && b.N > 0 && (a.N == b.N || a.N == 1 || b.N == 1), "Incompatible operands for " + op + ".");
                a = new Expr(p <= 4 ? 0 : Math.Max(a.N, b.N), "(" + a.Code + " " + op + " " + b.Code + ")");
            }
            --depth;
            return a;
        }

        private bool Block(bool single = false)
        {
            Enter();
            bool braces = Eat("{");
            Check(braces || single, "Expected function body.");
            var locals = new List<string>();
            bool returns = false;
            body.Append("{\n");
            while (!braces || !Eat("}"))
            {
                Check(!returns, "Unreachable statement.");
                if (Eat("return"))
                {
                    var value = Expression();
                    Check(value.N == result, "Return type mismatch.");
                    body.Append("return " + value.Code + ";\n");
                    Need(";");
                    returns = true;
                }
                else if (Eat("if"))
                {
                    Need("(");
                    var condition = Expression();
                    Check(condition.N == 0, "Expected a comparison.");
                    Need(")");
                    body.Append("if (" + condition.Code + ") ");
                    bool yes = Block(true);
                    if (Eat("else")) { body.Append("else "); returns = Block(true) && yes; }
                }
                else if (Eat("for"))
                {
                    Need("("); Need("int");
                    var i = Name();
                    Need("="); Need("0"); Need(";"); Need(i); Need("<");
                    int limit;
                    Check(int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out limit) && limit >= 1 && limit <= 256,
                        "Expected a fixed iteration count between 1 and 256.");
                    Next(); Need(";");
                    if (Eat("++")) Need(i); else { Need(i); Need("++"); }
                    Need(")");
                    symbols.Add(i, -1);
                    body.Append("for (int u" + i + " = 0; u" + i + " < " + limit + "; ++u" + i + ") ");
                    Block(true);
                    symbols.Remove(i);
                }
                else
                {
                    int n = Width(token);
                    string name, op;
                    bool declare = n > 0;
                    if (declare)
                    {
                        Next(); name = Name(); Need("="); op = "=";
                        body.Append(Type(n) + " ");
                    }
                    else
                    {
                        name = token;
                        Check(symbols.TryGetValue(name, out n) && n > 0 && !constants.ContainsKey(name), "Expected a local assignment.");
                        Next();
                        if (Eat("."))
                        {
                            var mask = Components(n, true);
                            name += "." + mask;
                            n = mask.Length;
                        }
                        op = token;
                        Check(new[] { "=", "+=", "-=", "*=", "/=" }.Contains(op), "Expected assignment.");
                        Next();
                    }
                    var rhs = Expression();
                    Check(rhs.N == n || op != "=" && rhs.N == 1, "Assignment type mismatch.");
                    body.Append("u" + name + " " + op + " " + rhs.Code + ";\n");
                    if (declare) { locals.Add(name); symbols.Add(name, n); }
                    Need(";");
                }
                if (!braces) break;
            }
            foreach (var local in locals) symbols.Remove(local);
            body.Append("}\n");
            --depth;
            return returns;
        }

        public string Parse()
        {
            Next();
            while (token == "param" || token == "image")
            {
                if (Eat("param")) { Parameter(); continue; }
                Need("image");
                Check(images.Count < 3, "At most three images are supported.");
                var image = Name();
                images.Add(image);
                signatures.Add(image, new[] { 4, 2 });
                Need(";");
            }
            while (token != "")
            {
                result = ReadType();
                var name = Name();
                Need("(");
                var names = new List<string>();
                var types = new List<int> { result };
                var parameters = new List<string>();
                if (!Eat(")"))
                {
                    do
                    {
                        var type = ReadType();
                        var arg = Name();
                        Check(arg != name, "Parameter hides its function.");
                        names.Add(arg);
                        types.Add(type);
                        symbols.Add(arg, type);
                        parameters.Add(Type(type) + " u" + arg);
                    } while (Eat(","));
                    Need(")");
                }
                body.Append(Type(result) + " u" + name + "(" + string.Join(", ", parameters) + ") ");
                Check(Block(), "Function '" + name + "' must return a value on every path.");
                foreach (var arg in names) symbols.Remove(arg);
                signatures.Add(name, types.ToArray());
            }
            int[] main;
            Check(signatures.TryGetValue("Main", out main) && main.SequenceEqual(new[] { 4, 2 }), "Expected float4 Main(float2 uv).");
            return Emit();
        }

        // DrawingShader.Sources defines the stable layout: size, basis, origin,
        // inverse basis, three image rectangles and then the packed parameters.
        private string Emit()
        {
            var s = new StringBuilder();
            var v = Type(4);
            var p = Type(2);
            var indices = Enumerable.Range(0, images.Count + 1).ToArray();
            var slots = 7 + (values.Count + 3) / 4;
            if (gl)
                s.Append(es ? "#version 300 es\nprecision highp float;\nprecision highp int;\n" : "#version 330 core\n")
                    .Append("out vec4 mxColor;\n");
            if (dx)
            {
                s.Append("#define D2D_INPUT_COUNT " + indices.Length + "\n");
                foreach (var i in indices) s.Append("#define D2D_INPUT" + i + "_COMPLEX\n");
                s.Append("#define D2D_REQUIRES_SCENE_POSITION\n#include \"d2d1effecthelpers.hlsli\"\n")
                    .Append("cbuffer Params : register(b0) { float4 mxData[" + slots + "]; };\n");
            }
            else if (metal)
                s.Append("#include <metal_stdlib>\nusing namespace metal;\nstruct MxEffect {\nconstant float4* mxData;\n");
            else s.Append("uniform " + v + " mxData[" + slots + "];\n");
            foreach (var i in indices)
            {
                var image = "mxImage" + i;
                var rect = "mxData[" + (i + 3) + "]";
                if (!dx) s.Append((gl ? "uniform sampler2D " : sk ? "uniform shader " : "texture2d<float> ") + image + ";\n");
                s.Append(v + " u" + (i == 0 ? "Source" : images[i - 1]) + "(" + p + " uv) {\n");
                if (i == 0)
                {
                    // A sample exactly on the edge is inside. Drivers round it to either side, so allow far less than a pixel.
                    s.Append("if (uv.x < -0.000001 || uv.y < -0.000001 || uv.x > 1.000001 || uv.y > 1.000001) return " + v + "(0.0,0.0,0.0,0.0);\n");
                    s.Append(p + " xy;\n");
                    // Retain the original pixel-space rounding for the axis-aligned case.
                    s.Append("if (mxData[1].y == 0.0 && mxData[1].z == 0.0 && mxData[1].x > 0.0 && mxData[1].w > 0.0) {\n");
                    s.Append("xy = mxData[2].xy + clamp(uv * mxData[1].xw, " + p + "(0.5,0.5), mxData[1].xw - 0.5);\n");
                    s.Append("} else {\n");
                    s.Append(p + " edge = 0.5 / max(" + p + "(length(mxData[1].xy), length(mxData[1].zw)), " + p + "(1.0,1.0));\n");
                    s.Append(p + " q = clamp(uv, edge, 1.0 - edge);\n");
                    s.Append("xy = q.x * mxData[1].xy + q.y * mxData[1].zw + mxData[2].xy;\n}\n");
                }
                else s.Append(p + " xy = " + rect + ".xy + clamp(uv * " + rect + ".zw, " + p + "(0.5,0.5), " + rect + ".zw - 0.5);\n");
                if (gl)
                {
                    // FBOs have bottom-left origins. Uploaded images use top-down rows.
                    if (i == 0) s.Append("if (mxData[0].w > 0.0) xy.y = mxData[0].w - xy.y;\n");
                    if (i == 0)
                    {
                        s.Append("#ifdef MX_LINEAR_TARGET\nvec4 src = texture(mxImage0, xy / vec2(textureSize(mxImage0, 0)));\n")
                         .Append("vec3 rgb = src.a > 0.0 ? clamp(src.rgb / src.a, 0.0, 1.0) : vec3(0.0);\n")
                         .Append("rgb = mix(12.92 * rgb, 1.055 * pow(rgb, vec3(1.0/2.4)) - 0.055, greaterThan(rgb, vec3(0.0031308)));\n")
                         .Append("return vec4(rgb * src.a, src.a);\n#endif\n");
                    }
                    s.Append("return texture(" + image + ", xy / vec2(textureSize(" + image + ", 0)));\n");
                }
                if (sk) s.Append("return float4(" + image + ".eval(xy));\n");
                if (dx) s.Append("return D2DSampleInputAtPosition(" + i + ", xy);\n");
                if (metal) s.Append("constexpr sampler smp(coord::pixel, address::clamp_to_edge, filter::linear);\nreturn " + image + ".sample(smp, xy);\n");
                s.Append("}\n");
            }
            foreach (var helper in helpers.Values) s.Append(helper);
            s.Append(body);
            if (metal)
            {
                s.Append("};\nfragment float4 Effect(float4 position [[position]], constant float4* mxData [[buffer(0)]]");
                foreach (var i in indices) s.Append(", texture2d<float> tex" + i + " [[texture(" + i + ")]]");
                s.Append(") {\nMxEffect effect { mxData, " + string.Join(", ", indices.Select(i => "tex" + i)) + " };\n");
            }
            else s.Append(gl ? "void main() {\n" : dx ? "D2D_PS_ENTRY(Effect) {\n" : "half4 main(float2 position) {\n");
            var pos = gl ? "vec2(gl_FragCoord.x, mxData[0].w > 0.0 ? mxData[0].w - gl_FragCoord.y : gl_FragCoord.y)" : dx ? "D2DGetScenePosition().xy" : "position.xy";
            s.Append(p + " d = " + pos + " - mxData[2].xy;\n");
            s.Append(p + " uv = d.x * mxData[3].xy + d.y * mxData[3].zw;\n");
            s.Append("if (mxData[1].y == 0.0 && mxData[1].z == 0.0) uv = d / mxData[1].xw;\n");
            s.Append(v + " c = " + (metal ? "effect." : "") + "uMain(uv);\n")
                .Append("c.a = clamp(c.a, 0.0, 1.0);\nc.rgb = clamp(c.rgb, " + Type(3) + "(0.0,0.0,0.0), c.aaa);\n")
                .Append(gl ? "#ifdef MX_LINEAR_TARGET\nif (c.a > 0.0) { vec3 rgb = c.rgb / c.a; c.rgb = mix(rgb / 12.92, pow((rgb + 0.055) / 1.055, vec3(2.4)), greaterThan(rgb, vec3(0.04045))) * c.a; }\n#endif\nmxColor = c;" : sk ? "return half4(c);" : "return c;");
            return s.Append("\n}\n").ToString();
        }

        public string Generate(string name, string ns, string programs)
        {
            Check(Identifier(name), "Use an identifier as the shader file name.");
            var effect = name + "Effect";
            var code = new StringBuilder("// <auto-generated/>\n#nullable enable\nusing MicroSugar.Mxui.Rendering;\n");
            if (!string.IsNullOrEmpty(ns)) code.Append("namespace " + ns + " {\n");
            code.Append("public sealed class " + effect + " : DrawingShaderEffect\n{\n")
                .Append("    private static readonly DrawingShader Program = new DrawingShader(\"" + name + "\", " + values.Count + ", " + images.Count + ",\n")
                .Append("        new global::System.Collections.Generic.Dictionary<string, string>\n        {\n")
                .Append(programs).Append("        });\n");
            var args = images.Select(x => "@" + char.ToLowerInvariant(x[0]) + x.Substring(1)).ToArray();
            foreach (var arg in args) arguments.Add("DrawingImage? " + arg + " = null");
            Check(arguments.Select(x => x.Split(' ')[1]).Distinct().Count() == arguments.Count, "Duplicate generated parameter.");
            code.Append("    private readonly DrawingImage?[] _inputs;\n")
                .Append("    public " + effect + "(" + string.Join(", ", arguments) + ")\n")
                .Append("        : this(new float[] { " + string.Join(", ", values) + " }, new DrawingImage?[] { " + string.Join(", ", args) + " }) { }\n")
                .Append("    private " + effect + "(global::System.ReadOnlySpan<float> values, DrawingImage?[] images)\n")
                .Append("        : base(Program, values, images) => _inputs = images;\n")
                .Append("    protected override DrawingShaderEffect WithValues(global::System.ReadOnlySpan<float> values)\n")
                .Append("        => new " + effect + "(values, _inputs) { Padding = Padding };\n}\n");
            if (!string.IsNullOrEmpty(ns)) code.Append("}\n");
            return code.ToString();
        }
    }
}
