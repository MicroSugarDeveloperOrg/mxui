using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;


public partial class DrawingImageViewTests
{
    private const string CheckerPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAWSURBVBhXY7AouPT/2Yf//xlABIgDAG5rDJukK7efAAAAAElFTkSuQmCC";

    private sealed class Loader(int width, int height) : IDrawingImageSourceLoader
    {
        public int Calls;
        public bool Fail = default;
        public DrawingImage Load(ImageSource source)
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("injected decode failure");
            return DrawingImage.FromRgba32(width, height, new byte[width * height * 4]);
        }
    }
}
