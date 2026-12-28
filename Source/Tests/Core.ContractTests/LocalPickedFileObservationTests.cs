using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
namespace Core.ContractTests;
[TestClass]
public sealed class LocalPickedFileObservationTests
{
    [TestMethod]public async Task LocalFileGrantObservesChangesAndWatchDisposalDoesNotRevokeReading()
    {
        var root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"mxui-watch-"+Guid.NewGuid().ToString("N"));System.IO.Directory.CreateDirectory(root);var path=System.IO.Path.Combine(root,"one.md");await File.WriteAllTextAsync(path,"before");
        try
        {
            var file=PickedFileStorage.CreatePath(path,false,true);Assert.IsTrue(file.StorageAccess!.CanWatch);var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);using(var watch=file.StorageAccess.WatchChanges(()=>ready.TrySetResult())){await File.WriteAllTextAsync(path,"changed");await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));}
            using var input=await file.OpenReadAsync();using var reader=new StreamReader(input!);Assert.AreEqual("changed",await reader.ReadToEndAsync());
        }
        finally{File.Delete(path);System.IO.Directory.Delete(root);}
    }
    [TestMethod]public async Task AuthorizedDirectoryObservesNestedAdditionsAndAtomicFileReplacement()
    {
        var root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"mxui-watch-"+Guid.NewGuid().ToString("N"));System.IO.Directory.CreateDirectory(root);var child=System.IO.Path.Combine(root,"nested");System.IO.Directory.CreateDirectory(child);var path=System.IO.Path.Combine(child,"one.md");
        try
        {
            var folder=PickedFileStorage.CreatePath(root,true,false);var added=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);using(var addWatch=folder.StorageAccess!.WatchChanges(()=>added.TrySetResult())){await File.WriteAllTextAsync(path,"initial");await added.Task.WaitAsync(TimeSpan.FromSeconds(5));}
            var changed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);using(var watch=folder.StorageAccess!.WatchChanges(()=>changed.TrySetResult())){using var data=new MemoryStream(Encoding.UTF8.GetBytes("atomic replacement"));Assert.AreEqual(PickedFileSaveStatus.Saved,(await PickedFileStorage.CreatePath(path,false,true).SaveAtomicallyAsync(data)).Status);await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));}
            Assert.AreEqual("atomic replacement",await File.ReadAllTextAsync(path));
        }
        finally{File.Delete(path);System.IO.Directory.Delete(child);System.IO.Directory.Delete(root);}
    }
    [TestMethod]public void OptionalNotificationCapabilityIsNeverInferredFromAPath()
    {
        var file=new PickedFile("/a/display/path","file",null,null,()=>Task.FromResult<Stream?>(new MemoryStream()),null,new PickedFileStorageAccess());Assert.IsFalse(file.StorageAccess!.CanWatch);Assert.ThrowsExactly<NotSupportedException>(()=>file.StorageAccess.WatchChanges(()=>{}));
    }
}
