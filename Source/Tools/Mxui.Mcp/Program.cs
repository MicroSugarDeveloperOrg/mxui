using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MicroSugar.Mxui.Mcp;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddMcpServer(options =>
    {
        options.ServerInstructions = "Use find_mxui_docs to discover Mxui reference documents and read_mxui_doc for bounded excerpts. Match the reference version against the application's SDK and NuGet packages.";
    })
    .WithStdioServerTransport()
    .WithTools<MxuiReference>()
    .WithResources<MxuiReference>();

await builder.Build().RunAsync();
