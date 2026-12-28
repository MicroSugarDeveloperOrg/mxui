using System.Text.Json.Nodes;
using MicroSugar.Mxui.Tools.Shaders;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class ShaderPackageTests
{
    [TestMethod]
    public void MeshPackageVerifiesAllBackendsAndRejectsStaleTargets()
    {
        var package=Path.Combine(AppContext.BaseDirectory,"shaders","BasicMesh");
        Assert.IsFalse(ShaderPackageCompiler.Process(Path.Combine(package,"BasicMesh.mxshader.json")));
        var temp=Path.Combine(Path.GetTempPath(),"mxui-mesh-shader-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
        try{foreach(var f in Directory.GetFiles(package))File.Copy(f,Path.Combine(temp,Path.GetFileName(f)));File.AppendAllText(Path.Combine(temp,"Mesh.metal"),"// stale source");Assert.ThrowsExactly<InvalidDataException>(()=>ShaderPackageCompiler.Process(Path.Combine(temp,"BasicMesh.mxshader.json")));}
        finally{Directory.Delete(temp,true);}
    }
    [TestMethod]
    public void OfflinePackageIsCurrentAndDoesNotNeedCompilerToVerify()
    { Assert.IsFalse(ShaderPackageCompiler.Process(Path.Combine(AppContext.BaseDirectory, "shaders", "VertexColor.mxshader.json"))); }

    [TestMethod]
    public void StaleBytecodeAndUnsupportedAbiAreRejected()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-shader-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "shaders"))) File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
            var manifest = Path.Combine(directory, "VertexColor.mxshader.json");
            File.AppendAllText(Path.Combine(directory, "VertexColor.hlsl"), "// stale source\n");
            Assert.ThrowsExactly<InvalidDataException>(() => ShaderPackageCompiler.Process(manifest));
            var json = JsonNode.Parse(File.ReadAllText(manifest))!; json["vertexStride"] = 24;
            File.WriteAllText(manifest, json.ToJsonString()); Assert.ThrowsExactly<InvalidDataException>(() => ShaderPackageCompiler.Process(manifest));
        }
        finally { Directory.Delete(directory, true); }
    }
}
