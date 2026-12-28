using System.Text.Json.Nodes;
using MicroSugar.Mxui.Tools.Preview;
namespace MicroSugar.Mxui.LanguageServer;
public sealed partial class LanguageServer
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,EmbeddedDesignerCoordinator> _designers=new();
    private readonly SemaphoreSlim _designerOpen=new(1,1);
    private bool TryEmbeddedDesignerRequest(string method,JsonObject parameters,JsonNode? id)
    {
        if(method is not ("mxui/designer/open" or "mxui/designer/input" or "mxui/designer/action" or "mxui/designer/frame" or "mxui/designer/close"))return false;
        if(id is null)return true;
        var requestId=id.DeepClone();var key=id.ToJsonString();var cancellation=CancellationTokenSource.CreateLinkedTokenSource(_previewLifetime.Token);_previewRequests[key]=cancellation;
        _=Reply();return true;
        async Task Reply()
        {
            JsonObject result;
            try
            {
                if(!_previewEnabled)throw new InvalidOperationException("Enable trusted IDE preview integration first.");
                if(method=="mxui/designer/open")
                {
                    await _designerOpen.WaitAsync(cancellation.Token);
                    try
                    {
                        if(_designers.Count>=4)throw new InvalidOperationException("Close an existing design area before opening another (maximum four).");
                        var uri=parameters["uri"]!.GetValue<string>();JsonObject specification;
                        lock(Workspace.SyncRoot)specification=DesignerContext.Create(Workspace,uri);
                        if(specification["kind"]?.GetValue<string>()=="layout")specification["snapshot"]=await DesignDocumentContext.SnapshotAsync(specification["root"]!.GetValue<string>(),specification["arguments"]![1]!.GetValue<string>(),token:cancellation.Token);
                        var session=new EmbeddedDesignerCoordinator(Workspace,uri);var sessionId=Guid.NewGuid().ToString("N");
                        try
                        {
                            result=await session.ExchangeAsync(new(){["method"]="open",["document"]=specification},cancellation.Token);
                            if(result["success"]?.GetValue<bool>()!=true){await session.DisposeAsync();}
                            else{cancellation.Token.ThrowIfCancellationRequested();_designers[sessionId]=session;result["session"]=sessionId;}
                        }
                        catch{await session.DisposeAsync();throw;}
                    }
                    finally{_designerOpen.Release();}
                }
                else
                {
                    var sessionId=parameters["session"]?.GetValue<string>()??"";
                    if(!_designers.TryGetValue(sessionId,out var session))throw new InvalidOperationException("This design area is closed; reopen it.");
                    var request=(JsonObject)parameters.DeepClone();request["method"]=method[(method.LastIndexOf('/')+1)..];
                    try { result=await session.ExchangeAsync(request,cancellation.Token); }
                    catch { if(_designers.TryRemove(sessionId,out _))await session.DisposeAsync(); throw; }
                    result["session"]=sessionId;
                    if(method=="mxui/designer/close"&&result["success"]?.GetValue<bool>()==true&&_designers.TryRemove(sessionId,out _))await session.DisposeAsync();
                }
            }
            catch(Exception error){result=PreviewCoordinator.Failure(error is OperationCanceledException?"Designer request cancelled.":error.Message);}
            try{if(_output is {} output)await WriteAsync(output,Json.Object("jsonrpc","2.0","id",requestId,"result",result));}
            catch(IOException){}
            finally{_previewRequests.TryRemove(key,out _);cancellation.Dispose();}
        }
    }
}
