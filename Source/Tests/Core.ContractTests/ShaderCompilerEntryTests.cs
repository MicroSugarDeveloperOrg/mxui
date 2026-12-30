namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ShaderCompilerEntryTests
{
    private const string Main = "float4 Main(float2 uv) { return Source(uv); }";

    [TestMethod]
    [DataRow("(")]
    [DataRow("- ")]
    [DataRow("sin(")]
    [DataRow("if (1 < 2) ")]
    public void DeepIncompleteInputReturnsADiagnostic(string prefix)
    {
        var body = prefix.StartsWith("if", StringComparison.Ordinal) ? "" : "return ";
        var text = "float4 Main(float2 uv) { " + body + string.Concat(Enumerable.Repeat(prefix, 20000));
        Assert.IsFalse(MxuiShaderCompiler.TryCompile(text, "Deep", null, out _, out var error));
        StringAssert.Contains(error.Message, "nesting");
        Assert.IsTrue(MxuiShaderCompiler.TryCompile(Main, "Valid", null, out _, out _));
    }

    [TestMethod]
    public void UntitledSourceProducesAllFiveProgramsWithoutMSBuild()
    {
        Assert.IsTrue(MxuiShaderCompiler.TryCompile(Main, null, null, out var code, out var error));
        Assert.IsNull(error);
        foreach (var language in new[] { "GLSL330", "GLSLES300", "SkSL", "HLSL", "MSL" })
            StringAssert.Contains(code, "[\"" + language + "\"] = @\"");
    }

    [TestMethod]
    [DataRow("\r\n")]
    [DataRow("\n")]
    [DataRow("\r")]
    public void FirstErrorUsesOneBasedUtf16Coordinates(string newline)
    {
        var prefix = "/*中\U0001F600*/ ";
        Assert.IsFalse(MxuiShaderCompiler.TryCompile("// comment" + newline + prefix + "invalid",
            "Sample", "Demo", out var code, out var error));
        Assert.IsNull(code);
        Assert.AreEqual("MXSH001", error.Code);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(prefix.Length + 1, error.Column);
        Assert.AreEqual("Expected a float or vector type.", error.Message);
    }

    [TestMethod]
    [DataRow("", "Bad-name", "Use an identifier as the shader file name.")]
    [DataRow("param float A = 1; param float a = 2;", "Valid", "Duplicate generated parameter.")]
    public void ChecksGeneratedNamesToo(string declarations, string name, string message)
    {
        Assert.IsFalse(MxuiShaderCompiler.TryCompile(declarations + Main, name, null, out var code, out var error));
        Assert.IsNull(code);
        Assert.AreEqual(message, error.Message);
    }
}
