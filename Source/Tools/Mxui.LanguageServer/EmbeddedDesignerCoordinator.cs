using System.Diagnostics;
using System.Text.Json.Nodes;
using MicroSugar.Mxui.Tools.Preview;
namespace MicroSugar.Mxui.LanguageServer;
// One process per design area. No workspace assemblies or renderer dependencies enter the language server.
internal sealed class EmbeddedDesignerCoordinator(LanguageWorkspace workspace,string uri) : IAsyncDisposable
{
    private readonly SemaphoreSlim _serial=new(1,1);
    private Process? _worker;
    private PreviewCoordinator? _preview;
    private string _errors="";
    internal async Task<JsonObject> ExchangeAsync(JsonObject request,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(90));
        await _serial.WaitAsync(deadline.Token);
        try
        {
            if(_worker is null)
            {
                if(request["method"]?.GetValue<string>()!="open")throw new InvalidOperationException("Open the design area first.");
                var path=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../embedded/Mxui.Designer.Embedded.dll"));
                if(!File.Exists(path))throw new FileNotFoundException("The embedded designer payload is missing; update the IDE extension.",path);
                var info=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(path)!};
                info.ArgumentList.Add(path);info.ArgumentList.Add("--stdio");
                var process=new Process{StartInfo=info};process.ErrorDataReceived+=(_,args)=>{if(args.Data is {} line){var next=_errors+line+"\n";_errors=next.Length>4096?next[^4096..]:next;}};
                if(!process.Start()){process.Dispose();throw new IOException("Could not start embedded designer.");}_worker=process;process.BeginErrorReadLine();
            }
            await PreviewWire.WriteAsync(_worker.StandardInput.BaseStream,request,deadline.Token);
            var response=await PreviewWire.ReadAsync(_worker.StandardOutput.BaseStream,deadline.Token)??throw new IOException("Embedded designer exited. "+_errors);
            if(response["previewSnapshot"] is JsonObject snapshot)
            {
                response.Remove("previewSnapshot");_preview??=new(workspace);
                response["preview"]=await _preview.RenderAsync(new(){["uri"]=uri,["theme"]="light"},deadline.Token,snapshot);
            }
            return response;
        }
        catch {Stop();throw;}
        finally{_serial.Release();}
    }
    private void Stop(){var process=_worker;_worker=null;if(process is null)return;try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}finally{process.Dispose();}}
    public async ValueTask DisposeAsync(){await _serial.WaitAsync();try{Stop();if(_preview is not null)await _preview.DisposeAsync();}finally{_serial.Release();}}
}
