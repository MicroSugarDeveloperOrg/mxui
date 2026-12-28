using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Mxui.Headless")]
[assembly: InternalsVisibleTo("Core.ContractTests")]
[assembly: InternalsVisibleTo("NativeAot.Tests")]
[assembly: InternalsVisibleTo("Mxui.DrawControls")]
[assembly: InternalsVisibleTo("Mxui.Imaging")]
[assembly: InternalsVisibleTo("Mxui.Android.Render")]
[assembly: InternalsVisibleTo("Mxui.HarmonyOS.Render")]
[assembly: InternalsVisibleTo("Android.SoftwareDamage.Tests")]
[assembly: InternalsVisibleTo("Mxui.iOS.Render")]
[assembly: InternalsVisibleTo("Mxui.macOS.Render")]
[assembly: InternalsVisibleTo("Mxui.WinForms.Render")]
[assembly: InternalsVisibleTo("Mxui.Render.Gdi")]
[assembly: InternalsVisibleTo("Mxui.GTK.Render")]
[assembly: InternalsVisibleTo("Mxui.GTK4.Render")]
[assembly: InternalsVisibleTo("Mxui.WinUI.Render")]
[assembly: InternalsVisibleTo("Mxui.WinForms.Render.Direct2D")]
[assembly: InternalsVisibleTo("Mxui.WinForms.Render.Win2D")]
[assembly: InternalsVisibleTo("Mxui.Render.Win2D")]
[assembly: InternalsVisibleTo("Mxui.Render.Direct2D")]
[assembly: InternalsVisibleTo("Mxui.Render.OpenGL")]
[assembly: InternalsVisibleTo("Mxui.Render.OpenGLES")]
[assembly: InternalsVisibleTo("Mxui.Android.Render.OpenGLES")]
[assembly: InternalsVisibleTo("Mxui.HarmonyOS.Render.OpenGLES")]
[assembly: InternalsVisibleTo("Mxui.GTK.Render.OpenGL")]
[assembly: InternalsVisibleTo("Mxui.GTK4.Render.OpenGL")]

[assembly: InternalsVisibleTo("Mxui.iOS.Render.Metal")]
[assembly: InternalsVisibleTo("Mxui.macOS.Render.Metal")]

[assembly: InternalsVisibleTo("Mxui.Wasm.Render")]

[assembly: InternalsVisibleTo("Mxui.Wasm.Render.WebGL2")]
[assembly: InternalsVisibleTo("Mxui.Wasm.Render.Skia")]

[assembly: InternalsVisibleTo("Mxui.Wasm.Render.Dom")]
[assembly: InternalsVisibleTo("Mxui.Render.Composition.Gpu")]
[assembly: InternalsVisibleTo("Mxui.Render.Composition.Windows")]

[assembly: InternalsVisibleTo("GTK.Render.Tests")]
[assembly: InternalsVisibleTo("macOS.Render.Tests")]
[assembly: InternalsVisibleTo("iOS.Render.Tests")]
[assembly: InternalsVisibleTo("Graphics.Direct2D.Tests")]
// backend contracts compare against the shared reference color filters.
[assembly: InternalsVisibleTo("Graphics.Win2D.Tests")]
[assembly: InternalsVisibleTo("WinForms.Render.Tests")]

// contracts call the internal pixel layer on the platform drawing context.
[assembly: InternalsVisibleTo("GTK4.Render.Tests")]
[assembly: InternalsVisibleTo("Android.Render.Tests")]
[assembly: InternalsVisibleTo("Render.OpenGL.Tests")]
[assembly: InternalsVisibleTo("Render.OpenGLES.Tests")]
[assembly: InternalsVisibleTo("Wasm.NativeEditing.Tests")]
