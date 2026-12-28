using System.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;


public partial class DataTransferTests
{
    private static RichTextDocument Sample() => new(new[] {
        new RichTextRun("中文 😀 e\u0301\n", new(new("Arial", 20, FontWeight.Bold, FontStyle.Italic), new Color(180, 10, 30, 250))),
        new RichTextRun("שלום", new(Color: Colors.Red)) });
}
