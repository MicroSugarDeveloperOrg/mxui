using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;

namespace MicroSugar.Mxui.WinUI;

public sealed partial class ClipboardPlatform
{
    private static string NativeFormat(string mime) => mime switch { DataTransferPackage.Text => StandardDataFormats.Text, DataTransferPackage.Html => StandardDataFormats.Html, DataTransferPackage.Rtf => StandardDataFormats.Rtf, _ => mime };
    internal static async Task PopulateDataPackageAsync(DataPackage package, DataTransferPackage data, List<IRandomAccessStream> streams)
    {
        foreach (var format in data.Formats)
            if (format == DataTransferPackage.Text) package.SetText(data.GetText(format)!);
            else if (format == DataTransferPackage.Html) package.SetHtmlFormat(HtmlFormatHelper.CreateHtmlFormat(data.GetText(format)!));
            else if (format == DataTransferPackage.Rtf) package.SetRtf(data.GetText(format)!);
            else
            {
                // 必须是原生流：MemoryStream.AsRandomAccessStream() 不支持 GetInputStreamAt 和克隆，
                // 别的程序（以及没有持久化时的本程序）取数据时会失败，或者得到长度正确但全为 0 的内容。
                var stream = new InMemoryRandomAccessStream();
                streams.Add(stream);
                await stream.WriteAsync(data.GetBytes(format)!.AsBuffer());
                stream.Seek(0);
                package.SetData(format, stream);
            }
    }
    public async Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var streams = new List<IRandomAccessStream>(); var published = false;
        try
        {
            if (data.Formats.Count == 0) return false;
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            await PopulateDataPackageAsync(package, data, streams);
            cancellationToken.ThrowIfCancellationRequested();
            Publish(package, streams); published = true; return true;
        }
        catch (OperationCanceledException) { throw; }
        catch { return false; }
        finally { if (!published) foreach (var stream in streams) stream.Dispose(); }
    }
    internal static async Task<DataTransferPackage> ReadDataAsync(DataPackageView view, IReadOnlyList<string> formats, CancellationToken token = default)
    {
        var result = DataTransferPackage.Empty;
        foreach (var name in formats.Take(DataTransferPackage.MaximumFormats))
        {
            token.ThrowIfCancellationRequested(); var format = DataTransferPackage.NormalizeFormat(name);
            if (!view.Contains(NativeFormat(format))) continue;
            if (format == DataTransferPackage.Text) result = result.WithText(await view.GetTextAsync(), format);
            else if (format == DataTransferPackage.Html) result = result.WithText(HtmlFormatHelper.GetStaticFragment(await view.GetHtmlFormatAsync()), format);
            else if (format == DataTransferPackage.Rtf) result = result.WithText(await view.GetRtfAsync(), format);
            else
            {
                var value = await view.GetDataAsync(format);
                if (value is IBuffer buffer)
                {
                    if (buffer.Length > DataTransferPackage.MaximumBytes) throw new InvalidOperationException("Transfer budget exceeded.");
                    var bytes = new byte[buffer.Length]; using var reader = DataReader.FromBuffer(buffer); reader.ReadBytes(bytes); result = result.WithBytes(format, bytes);
                }
                else if (value is string text) result = result.WithText(text, format);
                else if (value is IRandomAccessStream stream)
                {
                    using (stream)
                    using (var input = stream.GetInputStreamAt(0))
                    using (var reader = new DataReader(input) { InputStreamOptions = InputStreamOptions.Partial })
                    using (var copy = new System.IO.MemoryStream())
                    {
                        uint count;
                        while ((count = await reader.LoadAsync(8192)) != 0)
                        {
                            token.ThrowIfCancellationRequested();
                            if (copy.Length + count > DataTransferPackage.MaximumBytes - result.ByteCount) throw new InvalidOperationException("Transfer budget exceeded.");
                            var bytes = new byte[count]; reader.ReadBytes(bytes); copy.Write(bytes, 0, bytes.Length);
                        }
                        result = result.WithBytes(format, copy.ToArray());
                    }
                }
            }
        }
        return result;
    }
    public async Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { return await ReadDataAsync(Clipboard.GetContent(), formats, cancellationToken); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
}
