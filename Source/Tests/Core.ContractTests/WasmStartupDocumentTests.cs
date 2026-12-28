using Microsoft.Build.Utilities;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WasmStartupDocumentTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GeneratedLoaderPrecedesModulesPreservesExplicitPolicyAndNeverChangesSource(bool explicitPolicy)
    {
        var folder=Path.Combine(Path.GetTempPath(),"mxui-startup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            var path=Path.Combine(folder,"index.html");
            var original="<!doctype html><head>"+(explicitPolicy?"<meta name='color-scheme' content='light'>":"")+"</head><body><script type='module' src='main.js'></script></body>";
            File.WriteAllText(path,original);var source=new TaskItem(path);source.SetMetadata("Link","wwwroot/index.html");
            var task=new MxuiPrepareWasmStartup { Sources=new[]{source},OutputDirectory=Path.Combine(folder,"generated"),ColorScheme="dark",LoadingText="<Loading & ready>" };
            Assert.IsTrue(task.Execute());Assert.AreEqual(1,task.Generated.Length);Assert.AreEqual(original,File.ReadAllText(path));
            var html=File.ReadAllText(task.Generated[0].ItemSpec);
            Assert.IsTrue(html.IndexOf("id=\"mxui-startup-screen\"",StringComparison.Ordinal)<html.IndexOf("src='main.js'",StringComparison.Ordinal));
            StringAssert.Contains(html,"&lt;Loading &amp; ready&gt;");
            StringAssert.Contains(html,explicitPolicy?"content='light'":"content=\"dark\"");
            if(explicitPolicy)Assert.IsFalse(html.Contains("content=\"dark\"",StringComparison.Ordinal));
            var repeat=new MxuiPrepareWasmStartup { Sources=task.Generated,OutputDirectory=Path.Combine(folder,"again") };
            Assert.IsTrue(repeat.Execute());Assert.AreEqual(0,repeat.Generated.Length,"Do not inject duplicate loaders or listeners.");
            task.EnableLoadingScreen=false;Assert.IsTrue(task.Execute());
            if(explicitPolicy)Assert.AreEqual(0,task.Generated.Length);
            else Assert.IsFalse(File.ReadAllText(task.Generated[0].ItemSpec).Contains("mxui-startup-screen",StringComparison.Ordinal));
        }
        finally { Directory.Delete(folder,true); }
    }

    [TestMethod]
    public void ExistingApplicationLoaderKeepsItsCustomMarkupAndReceivesOnlyReadinessBootstrap()
    {
        var folder=Path.Combine(Path.GetTempPath(),"mxui-startup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            var path=Path.Combine(folder,"index.html");File.WriteAllText(path,"<head></head><body><!-- <body> --><div id='mxui-startup-screen'>Brand loading</div></body>");
            var source=new TaskItem(path);source.SetMetadata("Link","wwwroot/index.html");
            var task=new MxuiPrepareWasmStartup { Sources=new[]{source},OutputDirectory=Path.Combine(folder,"generated") };
            Assert.IsTrue(task.Execute());var html=File.ReadAllText(task.Generated.Single().ItemSpec);
            StringAssert.Contains(html,"id='mxui-startup-screen'>Brand loading");StringAssert.Contains(html,"data-mxui-startup-bootstrap");
            Assert.IsFalse(html.Contains("mxui-loading-spinner",StringComparison.Ordinal));
        }
        finally { Directory.Delete(folder,true); }
    }
}
