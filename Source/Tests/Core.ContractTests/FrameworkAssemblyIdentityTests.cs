using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.Loader;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class FrameworkAssemblyIdentityTests
{
    [TestMethod]
    public void UnrelatedCoreAssemblyCanCompileAndLoadAlongsideFrameworkCore()
    {
        var references=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path=>MetadataReference.CreateFromFile(path)).ToArray();
        var vendor=CSharpCompilation.Create("Core",[CSharpSyntaxTree.ParseText("namespace Vendor { public class Marker { } }")],references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var vendorBytes=new MemoryStream(); Assert.IsTrue(vendor.Emit(vendorBytes).Success);
        var consumer=CSharpCompilation.Create("Consumer",[CSharpSyntaxTree.ParseText("public class Consumer { public Vendor.Marker? Vendor; public MicroSugar.Mxui.BindableObject? Framework; }")],
            references.Append(MetadataReference.CreateFromImage(vendorBytes.ToArray())),new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var consumerBytes=new MemoryStream();var result=consumer.Emit(consumerBytes);
        Assert.IsTrue(result.Success,string.Join(Environment.NewLine,result.Diagnostics));
        var context=new AssemblyLoadContext("Mxui-Core-coexistence",isCollectible:true);
        try
        {
            vendorBytes.Position=0;var thirdParty=context.LoadFromStream(vendorBytes);
            var framework=context.LoadFromAssemblyPath(typeof(BindableObject).Assembly.Location);
            Assert.AreEqual("Core",thirdParty.GetName().Name);Assert.AreEqual("Mxui.Core",framework.GetName().Name);
            Assert.IsNotNull(thirdParty.GetType("Vendor.Marker"));Assert.IsNotNull(framework.GetType("MicroSugar.Mxui.BindableObject"));
            consumerBytes.Position=0;var application=context.LoadFromStream(consumerBytes).GetType("Consumer")!;
            Assert.AreSame(thirdParty,application.GetField("Vendor")!.FieldType.Assembly);
            Assert.AreSame(framework,application.GetField("Framework")!.FieldType.Assembly);
        }
        finally {context.Unload();}
    }
}
